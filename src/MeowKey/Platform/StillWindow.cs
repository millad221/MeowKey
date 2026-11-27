using System.Runtime.InteropServices;
using static MeowKey.Platform.Win32;

namespace MeowKey.Platform;

/// <summary>
/// A still picture on the screen that clicks pass through (the empty desk left behind while the
/// cat is away). Per-pixel alpha, no GPU device of its own; repainted only when shown.
/// </summary>
internal sealed unsafe class StillWindow : IDisposable
{
    private static bool _registered;

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam) =>
        msg == WM_MOUSEACTIVATE ? MA_NOACTIVATE : DefWindowProcW(hwnd, msg, wParam, lParam);

    public nint Handle { get; private set; }

    public StillWindow()
    {
        var hInst = GetModuleHandleW(null);
        fixed (char* cls = "MeowKey.Still")
        {
            if (!_registered)
            {
                var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &WndProc, hInstance = hInst, lpszClassName = cls };
                RegisterClassExW(&wc);
                _registered = true;
            }
            Handle = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT,
                cls, null, WS_POPUP, 0, 0, 1, 1, 0, 0, hInst, 0);
        }
    }

    /// <summary>Shows a premultiplied BGRA picture with its top-left at (x, y), above other topmost windows.</summary>
    public void Show(byte[] bgra, int stride, int width, int height, int x, int y)
    {
        if (Handle == 0) return;
        nint screen = GetDC(0), mem = CreateCompatibleDC(screen);
        var info = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint dib = CreateDIBSection(screen, &info, 0, &bits, 0, 0);
        if (dib != 0)
        {
            for (int row = 0; row < height; row++)
                Marshal.Copy(bgra, row * stride, (nint)((byte*)bits + row * width * 4), width * 4);
            nint old = SelectObject(mem, dib);
            var dst = new POINT { X = x, Y = y };
            var src = new POINT();
            var size = new SIZE { cx = width, cy = height };
            var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screen, &dst, &size, mem, &src, 0, &blend, ULW_ALPHA);
            SelectObject(mem, old);
            DeleteObject(dib);
        }
        DeleteDC(mem);
        ReleaseDC(0, screen);
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
    }

    public void Hide()
    {
        if (Handle != 0) ShowWindow(Handle, SW_HIDE);
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        DestroyWindow(Handle);
        Handle = 0;
    }
}
