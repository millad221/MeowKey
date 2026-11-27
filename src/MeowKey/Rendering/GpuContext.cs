using SharpGen.Runtime;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using AlphaMode = Vortice.DXGI.AlphaMode;
using D3DFeatureLevel = Vortice.Direct3D.FeatureLevel;

namespace MeowKey.Rendering;

/// <summary>
/// Owns the GPU pipeline: D3D11 device → DXGI composition swap chain (premultiplied alpha)
/// → DirectComposition visual on the window, with a Direct2D device context drawing into
/// the back buffer. Transparency is composited by DWM on the GPU; no CPU pixel copies.
/// </summary>
internal sealed class GpuContext : IDisposable
{
    private const int BufferCount = 2;
    private const SwapChainFlags ChainFlags = SwapChainFlags.FrameLatencyWaitableObject;

    private readonly nint _hwnd;
    private readonly bool _offscreen;
    private int _width, _height;

    private ID3D11Device? _d3d;
    private IDXGIDevice? _dxgiDevice;
    private IDXGISwapChain2? _swapChain;
    private IDCompositionDevice? _dcomp;
    private IDCompositionTarget? _dcompTarget;
    private IDCompositionVisual? _visual;
    private ID2D1Device? _d2dDevice;
    private ID2D1Bitmap1? _target;

    public ID2D1Factory1 Factory { get; }
    public ID2D1DeviceContext Ctx { get; private set; } = null!;
    public nint FrameWaitHandle { get; private set; }
    public bool IsSoftware { get; private set; }
    public int Width => _width;
    public int Height => _height;

    /// <summary>Raised after the device was lost and recreated; renderers must rebuild GPU resources.</summary>
    public event Action? DeviceRecreated;

    private GpuContext(nint hwnd, int width, int height, bool offscreen)
    {
        _hwnd = hwnd;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _offscreen = offscreen;
        Factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.SingleThreaded);
        CreateDeviceResources();
    }

    public static GpuContext Create(nint hwnd, int width, int height) => new(hwnd, width, height, false);

    public static GpuContext CreateOffscreen(int width, int height) => new(0, width, height, true);

    private void CreateDeviceResources()
    {
        var levels = new[] { D3DFeatureLevel.Level_11_1, D3DFeatureLevel.Level_11_0, D3DFeatureLevel.Level_10_1, D3DFeatureLevel.Level_10_0 };
        var flags = DeviceCreationFlags.BgraSupport;
        Result hr = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, flags, levels, out _d3d);
        IsSoftware = false;
        if (hr.Failure || _d3d is null)
        {
            // No usable GPU (driver issue, some RDP sessions): WARP renders on the CPU.
            D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, flags, levels, out _d3d).CheckError();
            IsSoftware = true;
        }

        _dxgiDevice = _d3d!.QueryInterface<IDXGIDevice>();
        _d2dDevice = Factory.CreateDevice(_dxgiDevice);
        Ctx = _d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        Ctx.AntialiasMode = AntialiasMode.PerPrimitive;
        Ctx.UnitMode = UnitMode.Pixels;

        if (_offscreen)
        {
            _target = Ctx.CreateBitmap(new Vortice.Mathematics.SizeI(_width, _height), IntPtr.Zero, 0,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                    96, 96, BitmapOptions.Target));
            Ctx.Target = _target;
            return;
        }

        using var adapter = _dxgiDevice.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var desc = new SwapChainDescription1
        {
            Width = (uint)_width,
            Height = (uint)_height,
            Format = Format.B8G8R8A8_UNorm,
            BufferCount = BufferCount,
            BufferUsage = Usage.RenderTargetOutput,
            SampleDescription = new SampleDescription(1, 0),
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = AlphaMode.Premultiplied,
            Scaling = Scaling.Stretch,
            Flags = ChainFlags,
        };
        using (var chain1 = factory.CreateSwapChainForComposition(_d3d, desc))
            _swapChain = chain1.QueryInterface<IDXGISwapChain2>();
        // One queued frame: lowest input-to-photon latency.
        _swapChain.MaximumFrameLatency = 1;
        FrameWaitHandle = _swapChain.FrameLatencyWaitableObject;

        DComp.DCompositionCreateDevice(_dxgiDevice, out _dcomp).CheckError();
        _dcomp!.CreateTargetForHwnd(_hwnd, true, out _dcompTarget).CheckError();
        _dcomp.CreateVisual(out _visual).CheckError();
        _visual!.SetContent(_swapChain).CheckError();
        _dcompTarget!.SetRoot(_visual).CheckError();
        _dcomp.Commit().CheckError();

        BindBackBuffer();
    }

    private void BindBackBuffer()
    {
        using var surface = _swapChain!.GetBuffer<IDXGISurface>(0);
        _target = Ctx.CreateBitmapFromDxgiSurface(surface,
            new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
        Ctx.Target = _target;
    }

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == _width && height == _height) return;
        _width = width;
        _height = height;
        if (_offscreen) return;

        Ctx.Target = null;
        _target?.Dispose();
        _target = null;
        _swapChain!.ResizeBuffers(BufferCount, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, ChainFlags).CheckError();
        BindBackBuffer();
    }

    /// <summary>Ends drawing and presents. Recreates everything if the GPU device was lost.</summary>
    /// <param name="syncInterval">1 = wait for vsync; 0 = present immediately (secondary windows).</param>
    public void EndDrawAndPresent(uint syncInterval = 1)
    {
        var hr = Ctx.EndDraw();
        if (hr.Success && !_offscreen)
            hr = _swapChain!.Present(syncInterval, PresentFlags.None);
        if (IsDeviceLost(hr)) Recreate();
        else hr.CheckError();
    }

    private static bool IsDeviceLost(Result hr) =>
        hr.Code is unchecked((int)0x887A0005) /* DXGI_ERROR_DEVICE_REMOVED */
                or unchecked((int)0x887A0007) /* DXGI_ERROR_DEVICE_RESET */
                or unchecked((int)0x8899000C) /* D2DERR_RECREATE_TARGET */;

    private void Recreate()
    {
        ReleaseDeviceResources();
        CreateDeviceResources();
        DeviceRecreated?.Invoke();
    }

    /// <summary>
    /// Draws into a temporary bitmap and returns its premultiplied BGRA pixels (for windows that
    /// show a still picture without a swap chain). Call outside BeginDraw/EndDraw.
    /// </summary>
    public byte[] RenderToPixels(int width, int height, Action<ID2D1DeviceContext> draw, out int stride)
    {
        var size = new Vortice.Mathematics.SizeI(Math.Max(1, width), Math.Max(1, height));
        var format = new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
        using var target = Ctx.CreateBitmap(size, IntPtr.Zero, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.Target));
        var previous = Ctx.Target;
        Ctx.Target = target;
        Ctx.BeginDraw();
        Ctx.Transform = System.Numerics.Matrix3x2.Identity;
        Ctx.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
        draw(Ctx);
        Ctx.EndDraw();
        Ctx.Target = previous;
        previous?.Dispose();

        using var cpu = Ctx.CreateBitmap(size, IntPtr.Zero, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
        cpu.CopyFromBitmap(target);
        var map = cpu.Map(MapOptions.Read);
        try
        {
            stride = (int)map.Pitch;
            var bytes = new byte[stride * size.Height];
            System.Runtime.InteropServices.Marshal.Copy(map.Bits, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            cpu.Unmap();
        }
    }

    /// <summary>Offscreen only: reads back the rendered BGRA (premultiplied) pixels.</summary>
    public byte[] ReadPixels(out int stride)
    {
        using var cpu = Ctx.CreateBitmap(new Vortice.Mathematics.SizeI(_width, _height), IntPtr.Zero, 0,
            new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
        cpu.CopyFromBitmap(_target!);
        var map = cpu.Map(MapOptions.Read);
        try
        {
            stride = (int)map.Pitch;
            var bytes = new byte[stride * _height];
            System.Runtime.InteropServices.Marshal.Copy(map.Bits, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            cpu.Unmap();
        }
    }

    private void ReleaseDeviceResources()
    {
        if (Ctx is not null) Ctx.Target = null;
        _target?.Dispose(); _target = null;
        Ctx?.Dispose();
        _d2dDevice?.Dispose(); _d2dDevice = null;
        _visual?.Dispose(); _visual = null;
        _dcompTarget?.Dispose(); _dcompTarget = null;
        _dcomp?.Dispose(); _dcomp = null;
        _swapChain?.Dispose(); _swapChain = null;
        _dxgiDevice?.Dispose(); _dxgiDevice = null;
        _d3d?.Dispose(); _d3d = null;
        FrameWaitHandle = 0;
    }

    public void Dispose()
    {
        ReleaseDeviceResources();
        Factory.Dispose();
    }
}
