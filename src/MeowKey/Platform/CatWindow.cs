using System.Runtime.InteropServices;
using MeowKey.Core.Desk;
using static MeowKey.Platform.Win32;

namespace MeowKey.Platform;

/// <summary>Callbacks from the cat window to the app.</summary>
internal interface ICatWindowHost
{
    /// <summary>What is under a screen point (head = pet, body = drag, none = click-through).</summary>
    HitPart HitTest(int screenX, int screenY);
    void PetChanged(bool held, bool rump);
    void DragChanged(bool dragging);
    void Moved();
    void ShowMenu(int screenX, int screenY);
    void Hotkey(int id);
    void TrayEvent(uint mouseMessage);
    void TaskbarRecreated();
    void OpenSettings();
}

/// <summary>
/// Borderless, always-on-top, non-activating, layered window composited by DirectComposition.
/// Never steals focus. Dragging is handled here (not by the system's modal move loop) so the
/// cat keeps animating while it's being carried.
/// </summary>
internal sealed unsafe class CatWindow
{
    private const uint WM_EXITSIZEMOVE = 0x0232;
    /// <summary>Posted by a second launch of the app: open the settings window.</summary>
    public const uint OpenSettingsMessage = WM_APP + 2;

    private static CatWindow? _current;

    private float _scale;
    private float _sceneW = SceneLayout.Width, _sceneH = SceneLayout.Height;
    private int _extraHeightDip;
    private bool _clickThrough;
    private bool _petting, _dragging;
    private POINT _grab;

    public nint Handle { get; private set; }
    public uint Dpi { get; private set; } = 96;
    /// <summary>Set when the window's pixel size changed; the loop resizes the swap chain.</summary>
    public bool SizeChanged { get; set; }
    public bool IsClosed { get; private set; }
    public bool IsVisible { get; private set; }
    public bool IsInteracting => _petting || _dragging;
    public bool IsDragging => _dragging;
    public ICatWindowHost? Host { get; set; }
    public IInputSink? Input { get; set; }

    public CatWindow(float scale, int extraHeightDip)
    {
        _scale = scale;
        _extraHeightDip = extraHeightDip;
    }

    /// <summary>Physical pixels per scene unit.</summary>
    public float PixelsPerUnit => _scale * Dpi / 96f;

    public int ExtraHeightPx => (int)MathF.Round(_extraHeightDip * Dpi / 96f);

    public (int w, int h) PixelSize()
    {
        int w = (int)MathF.Ceiling(_sceneW * PixelsPerUnit);
        int h = (int)MathF.Ceiling(_sceneH * PixelsPerUnit);
        return (w, h + ExtraHeightPx);
    }

    public void Create(int? x, int? y)
    {
        _current = this;
        var hInst = GetModuleHandleW(null);
        fixed (char* cls = "MeowKey.Window")
        fixed (char* title = "MeowKey")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = hInst,
                hCursor = LoadCursorW(0, IDC_ARROW),
                lpszClassName = cls,
            };
            RegisterClassExW(&wc);

            Dpi = GetDpiForSystem();
            var (w, h) = PixelSize();
            var (px, py) = InitialPosition(x, y, w, h);

            Handle = CreateWindowExW(
                WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED,
                cls, title, WS_POPUP, px, py, w, h, 0, 0, hInst, 0);
            if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
            SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA);

            // The window may land on a monitor whose DPI differs from the system DPI.
            uint actual = GetDpiForWindow(Handle);
            if (actual != 0 && actual != Dpi)
            {
                Dpi = actual;
                Resize();
            }
            KeepOnScreen();
        }
    }

    private (int x, int y) InitialPosition(int? x, int? y, int w, int h)
    {
        if (x is { } sx && y is { } sy)
        {
            // Only reuse the saved position if the cat would still be on a connected monitor.
            var centre = new POINT { X = sx + w / 2, Y = sy + h / 2 };
            if (MonitorFromPoint(centre, MONITOR_DEFAULTTONULL) != 0) return (sx, sy);
        }
        RECT work;
        SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
        int margin = (int)(16 * Dpi / 96f);
        return (work.Right - w - margin, work.Bottom - h + (int)(10 * Dpi / 96f));
    }

    public void SetVisible(bool visible)
    {
        IsVisible = visible;
        ShowWindow(Handle, visible ? SW_SHOWNOACTIVATE : SW_HIDE);
    }

    public void SetTopMost(bool topMost) =>
        SetWindowPos(Handle, topMost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>Whole-window opacity (applied by DWM, free for the renderer).</summary>
    public void SetOpacity(float opacity) =>
        SetLayeredWindowAttributes(Handle, 0, (byte)Math.Clamp((int)(opacity * 255), 20, 255), LWA_ALPHA);

    /// <summary>When on, every click passes through to the windows below.</summary>
    public void SetClickThrough(bool on)
    {
        if (on == _clickThrough || IsInteracting) return;
        _clickThrough = on;
        nint ex = GetWindowLongPtr(Handle, GWL_EXSTYLE);
        ex = on ? ex | (nint)WS_EX_TRANSPARENT : ex & ~(nint)WS_EX_TRANSPARENT;
        SetWindowLongPtr(Handle, GWL_EXSTYLE, ex);
    }

    /// <summary>Changes size, keeping the bottom-centre of the cat where it was.</summary>
    public void SetScale(float scale, int extraHeightDip)
    {
        _scale = scale;
        _extraHeightDip = extraHeightDip;
        Resize();
    }

    /// <summary>Switches to another scene size (scene units) and scale.</summary>
    public void SetScene(float scale, float width, float height, int extraHeightDip)
    {
        _sceneW = width;
        _sceneH = height;
        SetScale(scale, extraHeightDip);
    }

    public void MoveTo(int x, int y) =>
        SetWindowPos(Handle, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

    /// <summary>
    /// Pulls the window back inside its monitor's work area (it may dip a little into the taskbar,
    /// where the cat sits). A size change or a saved position from a bigger cat can otherwise
    /// leave it below the screen.
    /// </summary>
    public void KeepOnScreen()
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfo(MonitorFromWindow(Handle, MONITOR_DEFAULTTONEAREST), &mi)) return;
        GetWindowRect(Handle, out var r);
        var work = mi.rcWork;
        int dip = (int)(12 * Dpi / 96f);
        int x = Math.Clamp(r.Left, work.Left, Math.Max(work.Left, work.Right - r.Width));
        int y = Math.Clamp(r.Top, work.Top, Math.Max(work.Top, work.Bottom + dip - r.Height));
        if (x != r.Left || y != r.Top) MoveTo(x, y);
    }

    private void Resize()
    {
        GetWindowRect(Handle, out var r);
        var (w, h) = PixelSize();
        int cx = (r.Left + r.Right) / 2;
        SetWindowPos(Handle, 0, cx - w / 2, r.Bottom - h, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        SizeChanged = true;
    }

    public RECT Bounds()
    {
        GetWindowRect(Handle, out var r);
        return r;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        var self = _current;
        if (self is null || self.Handle == 0 && msg != WM_DPICHANGED) return DefWindowProcW(hwnd, msg, wParam, lParam);
        var host = self.Host;

        switch (msg)
        {
            case RawInput.WM_INPUT:
                if (self.Input is { } sink) RawInput.Handle(lParam, sink);
                return DefWindowProcW(hwnd, msg, wParam, lParam);

            case WM_NCHITTEST:
            {
                if (host is null) return HTCLIENT;
                var part = host.HitTest(LoWord(lParam), HiWord(lParam));
                return part == HitPart.None ? HTTRANSPARENT : HTCLIENT;
            }

            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;

            case WM_SETCURSOR when LoWord(lParam) == HTCLIENT:
            {
                GetCursorPos(out var p);
                bool head = host?.HitTest(p.X, p.Y) is HitPart.Head or HitPart.Rump;
                SetCursor(LoadCursorW(0, head || self._petting ? IDC_HAND : IDC_SIZEALL));
                return 1;
            }

            case WM_LBUTTONDOWN:
            {
                GetCursorPos(out var p);
                var part = host?.HitTest(p.X, p.Y) ?? HitPart.Body;
                SetCapture(hwnd);
                if (part is HitPart.Head or HitPart.Rump)
                {
                    self._petting = true;
                    host?.PetChanged(true, part == HitPart.Rump);
                }
                else
                {
                    self._dragging = true;
                    GetWindowRect(hwnd, out var r);
                    self._grab = new POINT { X = p.X - r.Left, Y = p.Y - r.Top };
                    host?.DragChanged(true);
                }
                return 0;
            }

            case WM_MOUSEMOVE when self._dragging:
            {
                GetCursorPos(out var p);
                SetWindowPos(hwnd, 0, p.X - self._grab.X, p.Y - self._grab.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                return 0;
            }

            case WM_LBUTTONUP:
                ReleaseCapture();
                return 0;

            case WM_CAPTURECHANGED:
                if (self._petting) { self._petting = false; host?.PetChanged(false, false); }
                if (self._dragging) { self._dragging = false; host?.DragChanged(false); host?.Moved(); }
                return 0;

            case WM_CONTEXTMENU:
            {
                GetCursorPos(out var p);
                host?.ShowMenu(p.X, p.Y);
                return 0;
            }

            case WM_HOTKEY:
                host?.Hotkey((int)wParam);
                return 0;

            case Tray.CallbackMessage:
                host?.TrayEvent((uint)LoWord(lParam));
                return 0;

            case OpenSettingsMessage:
                host?.OpenSettings();
                return 0;

            case WM_EXITSIZEMOVE:
                host?.Moved();
                return 0;

            case WM_DPICHANGED:
            {
                self.Dpi = (uint)HiWord(wParam);
                var r = (RECT*)lParam;
                var (w, h) = self.PixelSize();
                SetWindowPos(hwnd, 0, r->Left, r->Top, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
                self.SizeChanged = true;
                return 0;
            }

            case WM_DESTROY:
                self.IsClosed = true;
                PostQuitMessage(0);
                return 0;
        }

        if (msg == Tray.TaskbarCreated && msg != 0)
        {
            host?.TaskbarRecreated();
            return 0;
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Close() => DestroyWindow(Handle);
}
