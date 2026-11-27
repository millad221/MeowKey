using System.Diagnostics;
using System.Numerics;
using MeowKey.Platform;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>--perf: shows fps, CPU time per frame, process CPU % and RAM, updated once per second.</summary>
internal sealed class PerfOverlay : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly IDWriteFactory _dwrite;
    private IDWriteTextFormat? _format;
    private float _formatDpi;
    private ID2D1SolidColorBrush? _text, _bg;

    private readonly Stopwatch _window = Stopwatch.StartNew();
    private int _frames;
    private double _workMsSum, _workMsMax;
    private ulong _lastCpu100ns;
    private string _line = "measuring…";

    public PerfOverlay(GpuContext gpu)
    {
        _gpu = gpu;
        _dwrite = DWrite.DWriteCreateFactory<IDWriteFactory>();
        _lastCpu100ns = ProcessCpu();
        _gpu.DeviceRecreated += ReleaseBrushes;
    }

    /// <summary>Record one rendered frame and the CPU milliseconds spent updating + drawing it.</summary>
    public void FrameDone(double workMs)
    {
        _frames++;
        _workMsSum += workMs;
        if (workMs > _workMsMax) _workMsMax = workMs;

        double elapsed = _window.Elapsed.TotalSeconds;
        if (elapsed < 1.0) return;

        ulong cpu = ProcessCpu();
        double cpuPct = (cpu - _lastCpu100ns) / 1e7 / elapsed / Environment.ProcessorCount * 100.0;
        _lastCpu100ns = cpu;
        long ws = Environment.WorkingSet / (1024 * 1024);
        _line = $"{_frames / elapsed:F0} fps  frame {_workMsSum / _frames:F2}/{_workMsMax:F2} ms\nCPU {cpuPct:F2}%  RAM {ws} MB{(_gpu.IsSoftware ? "  WARP" : "")}";
        _frames = 0; _workMsSum = 0; _workMsMax = 0;
        _window.Restart();
    }

    public void Draw(float dpiScale, float widthPx, float heightPx)
    {
        var ctx = _gpu.Ctx;
        if (_format is null || _formatDpi != dpiScale)
        {
            _format?.Dispose();
            _format = _dwrite.CreateTextFormat("Consolas", null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 11f * dpiScale, "en-us");
            _formatDpi = dpiScale;
        }
        _text ??= ctx.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
        _bg ??= ctx.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.6f));

        ctx.Transform = Matrix3x2.Identity;
        ctx.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(2, 2, widthPx - 4, heightPx - 4), 6 * dpiScale, 6 * dpiScale), _bg);
        ctx.DrawText(_line, _format, new Rect(8 * dpiScale, 6 * dpiScale, widthPx - 12 * dpiScale, heightPx), _text);
    }

    private static ulong ProcessCpu()
    {
        Win32.GetProcessTimes(Win32.GetCurrentProcess(), out _, out _, out var k, out var u);
        return k.Value + u.Value;
    }

    private void ReleaseBrushes()
    {
        _text?.Dispose(); _text = null;
        _bg?.Dispose(); _bg = null;
    }

    public void Dispose()
    {
        _gpu.DeviceRecreated -= ReleaseBrushes;
        ReleaseBrushes();
        _format?.Dispose();
        _dwrite.Dispose();
    }
}
