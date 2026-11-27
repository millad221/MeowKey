using System.Runtime.InteropServices;
using MeowKey.Core.Roam;
using static MeowKey.Platform.Win32;

namespace MeowKey.Platform;

/// <summary>
/// Finds the surfaces the roaming cat can stand on: the visible top edges of ordinary windows and
/// the top of the taskbar on every monitor. Reads only window positions, never their content.
/// </summary>
internal static unsafe class LedgeScanner
{
    private static readonly List<(Box box, nint owner)> Windows = new();
    private static readonly List<Box> Areas = new();
    private static nint _self;

    /// <param name="self">The cat's own window (ignored).</param>
    /// <param name="room">Headroom the cat needs above a ledge (pixels).</param>
    /// <param name="minWidth">Narrower pieces are dropped (pixels).</param>
    public static List<Ledge> Scan(nint self, float room, float minWidth)
    {
        _self = self;
        Windows.Clear();
        Areas.Clear();
        EnumDisplayMonitors(0, 0, &OnMonitor, 0);
        EnumWindows(&OnWindow, 0);
        return Ledges.Build(Windows, Areas, room, minWidth);
    }

    /// <summary>The window's visible frame (without the invisible resize border).</summary>
    public static bool TryBounds(nint hwnd, out Box box)
    {
        box = default;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
        RECT r;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)) != 0 && !GetWindowRect(hwnd, out r))
            return false;
        box = new Box(r.Left, r.Top, r.Right, r.Bottom);
        return true;
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, RECT* rect, nint data)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfo(monitor, &mi))
            Areas.Add(new Box(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom));
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hwnd, nint lParam)
    {
        if (hwnd == _self || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return 1;
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        // Click-through overlays and tool palettes are not furniture.
        if ((ex & WS_EX_TRANSPARENT) != 0 || (ex & WS_EX_TOOLWINDOW) != 0) return 1;
        int cloaked = 0;
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &cloaked, sizeof(int)) == 0 && cloaked != 0) return 1;

        char* name = stackalloc char[64];
        int n = GetClassName(hwnd, name, 64);
        var cls = new ReadOnlySpan<char>(name, Math.Max(0, n));
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return 1;

        if (TryBounds(hwnd, out var box) && box.Width > 0 && box.Height > 0) Windows.Add((box, hwnd));
        return 1;
    }
}
