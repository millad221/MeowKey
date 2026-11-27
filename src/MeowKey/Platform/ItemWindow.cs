using System.Runtime.InteropServices;
using MeowKey.Core.Care;
using static MeowKey.Platform.Win32;

namespace MeowKey.Platform;

/// <summary>Callbacks from a bowl / litter box window.</summary>
internal interface IItemHost
{
    void ItemClicked(ItemWindow w);
    void ItemDropped(ItemWindow w);
    void ItemMenu(ItemWindow w, int screenX, int screenY);
    void ItemHover(ItemWindow w, bool hover);
}

/// <summary>
/// A food bowl, water bowl or litter box standing on the screen: a tiny always-on-top window
/// with per-pixel alpha, repainted only when its picture changes (no GPU device of its own).
/// Drag to move it, click to refill or clean it, right-click for more.
/// </summary>
internal sealed unsafe class ItemWindow : IDisposable
{
    private static readonly Dictionary<nint, ItemWindow> Windows = new();
    private static bool _registered;

    private readonly IItemHost _host;
    private POINT _grab, _down;
    private bool _pressed, _hover;
    private int _w, _h;

    public CareItem Item { get; }
    public nint Handle { get; private set; }
    public bool Dragging { get; private set; }
    /// <summary>Window under the item's paws, if it stands on a window (followed when that window moves).</summary>
    public nint Owner { get; set; }
    public MeowKey.Core.Roam.Box OwnerBox { get; set; }
    /// <summary>Falling speed (pixels/s) after being dropped or losing its ledge.</summary>
    public float FallSpeed { get; set; }

    public ItemWindow(CareItem item, IItemHost host)
    {
        Item = item;
        _host = host;
        var hInst = GetModuleHandleW(null);
        fixed (char* cls = "MeowKey.Item")
        {
            if (!_registered)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = hInst,
                    hCursor = LoadCursorW(0, IDC_HAND),
                    lpszClassName = cls,
                };
                RegisterClassExW(&wc);
                _registered = true;
            }
            Handle = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED,
                cls, null, WS_POPUP, 0, 0, 1, 1, 0, 0, hInst, 0);
        }
        if (Handle != 0) Windows[Handle] = this;
    }

    /// <summary>Shows a premultiplied BGRA picture with its top-left at (x, y) in screen pixels.</summary>
    public void Show(byte[] bgra, int stride, int width, int height, int x, int y)
    {
        if (Handle == 0) return;
        _w = width;
        _h = height;
        nint screen = GetDC(0), mem = CreateCompatibleDC(screen);
        var info = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32,
        };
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
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
            UpdateLayeredWindow(Handle, screen, &dst, &size, mem, &src, 0, &blend, ULW_ALPHA);
            SelectObject(mem, old);
            DeleteObject(dib);
        }
        DeleteDC(mem);
        ReleaseDC(0, screen);
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
    }

    public void MoveTo(int x, int y) => SetWindowPos(Handle, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

    public RECT Bounds()
    {
        GetWindowRect(Handle, out var r);
        return r;
    }

    public void SetVisible(bool visible) => ShowWindow(Handle, visible ? SW_SHOWNOACTIVATE : SW_HIDE);

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (!Windows.TryGetValue(hwnd, out var self)) return DefWindowProcW(hwnd, msg, wParam, lParam);
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_LBUTTONDOWN:
            {
                GetCursorPos(out var p);
                GetWindowRect(hwnd, out var r);
                self._down = p;
                self._grab = new POINT { X = p.X - r.Left, Y = p.Y - r.Top };
                self._pressed = true;
                SetCapture(hwnd);
                return 0;
            }
            case WM_MOUSEMOVE:
            {
                if (!self._hover)
                {
                    self._hover = true;
                    self._host.ItemHover(self, true);
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = 2 /* TME_LEAVE */, hwndTrack = hwnd };
                    TrackMouseEvent(&tme);
                }
                if (!self._pressed) return 0;
                GetCursorPos(out var p);
                if (!self.Dragging && Math.Abs(p.X - self._down.X) + Math.Abs(p.Y - self._down.Y) > 4) self.Dragging = true;
                if (self.Dragging) self.MoveTo(p.X - self._grab.X, p.Y - self._grab.Y);
                return 0;
            }
            case 0x02A3: // WM_MOUSELEAVE
                self._hover = false;
                self._host.ItemHover(self, false);
                return 0;
            case WM_LBUTTONUP:
                ReleaseCapture();
                return 0;
            case WM_CAPTURECHANGED:
                if (self._pressed)
                {
                    self._pressed = false;
                    if (self.Dragging)
                    {
                        self.Dragging = false;
                        self._host.ItemDropped(self);
                    }
                    else
                    {
                        self._host.ItemClicked(self);
                    }
                }
                return 0;
            case WM_RBUTTONUP:
            {
                GetCursorPos(out var p);
                self._host.ItemMenu(self, p.X, p.Y);
                return 0;
            }
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        Windows.Remove(Handle);
        DestroyWindow(Handle);
        Handle = 0;
    }
}
