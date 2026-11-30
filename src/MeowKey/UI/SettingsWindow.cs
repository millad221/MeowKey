using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Imaging;
using MeowKey.Core.Numerics;
using MeowKey.Core.Settings;
using MeowKey.Localization;
using MeowKey.Platform;
using MeowKey.Rendering;
using MeowKey.UI;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using static MeowKey.Platform.Win32;

namespace MeowKey.App;

/// <summary>
/// Settings & customization window: GPU-drawn immediate-mode UI with a live, typing preview cat.
/// Exists only while open; all its GPU resources are released on close.
/// </summary>
internal sealed unsafe partial class SettingsWindow : IDisposable
{
    private const float W = 880, H = 650;
    private const float ContentX = 204, ContentW = W - ContentX - 16;
    private const uint WS_OVERLAPPED = 0x00000000, WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000;
    private const uint WS_EX_APPWINDOW = 0x00040000;
    private const uint WM_CHAR = 0x0102, WM_SYSKEYDOWN = 0x0104, WM_MOUSEWHEEL = 0x020A, WM_SETICON = 0x0080, WM_ACTIVATE = 0x0006;

    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustWindowRectExForDpi(RECT* rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle, uint dpi);

    private static SettingsWindow? _current;
    private static bool _classRegistered;

    private readonly CatApp _app;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Rng _rng = new((uint)Environment.TickCount);
    private nint _hwnd;
    private GpuContext? _gpu;
    private Ui? _ui;
    private SceneRenderer? _scene;
    private CatRig _cat = new(5);
    private DeskRig _desk = null!;
    private readonly SceneLayout _layout = new();
    private float _scale = 1f;
    private bool _dirty = true, _resized;
    private double _lastFrame, _lastSim, _nextKey;
    private ushort _heldKey;

    private string _tab = "cat", _catTab = "breed";
    private CatAppearance _edit = CatAppearance.Default;
    private string _editId = "domestic";
    private string? _editName;
    private bool _editDirty;
    private double _saveAt;
    private int _colorSlot;
    private Vector3 _hsv;
    private string _saveName = "";
    private double _savedFlash = -10, _photoFlash = -10;
    private string _photoNote = "";
    // The pet photo being turned into a cat: the user boxes the face and clicks an eye.
    private byte[]? _photoPx;
    private int _photoW, _photoH;
    private ID2D1Bitmap1? _photoBmp;
    private CatAppearance _photoBasis = CatAppearance.Default;
    private RectF? _faceBox;
    private Vector2? _eyePick, _dragFrom;
    private bool _dragMoved;
    private int _photoMarks;
    private ID2D1SolidColorBrush? _photoMarkerBrush;
    private float _scroll;

    private readonly Dictionary<string, ID2D1Bitmap1> _thumbs = new();
    private readonly List<(string key, CatAppearance look, int px)> _pendingThumbs = new();

    public SettingsWindow(CatApp app) => _app = app;

    public bool IsOpen => _hwnd != 0;

    // ======================================================================================
    // Window lifetime
    // ======================================================================================

    public void Open()
    {
        _current = this;
        var hInst = GetModuleHandleW(null);
        fixed (char* cls = "MeowKey.Settings")
        fixed (char* title = Strings.T("app") + " — " + Strings.T("settings").TrimEnd('…'))
        {
            if (!_classRegistered)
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
                _classRegistered = true;
            }

            uint dpi = GetDpiForSystem();
            _scale = dpi / 96f;
            uint style = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
            uint ex = WS_EX_NOREDIRECTIONBITMAP | WS_EX_APPWINDOW;
            var rc = new RECT { Right = (int)(W * _scale), Bottom = (int)(H * _scale) };
            AdjustWindowRectExForDpi(&rc, style, false, ex, dpi);
            RECT work;
            SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
            int x = work.Left + (work.Width - rc.Width) / 2, y = work.Top + (work.Height - rc.Height) / 2;
            _hwnd = CreateWindowExW(ex, cls, title, style, x, y, rc.Width, rc.Height, 0, 0, hInst, 0);
        }
        if (_hwnd == 0) return;
        if (_app.IconHandle != 0)
        {
            PostMessageW(_hwnd, WM_SETICON, 0, _app.IconHandle);
            PostMessageW(_hwnd, WM_SETICON, 1, _app.IconHandle);
        }

        _gpu = GpuContext.Create(_hwnd, (int)(W * _scale), (int)(H * _scale));
        _ui = new Ui(_gpu.Ctx);
        LoadEditFromApp();
        _scene = new SceneRenderer(_gpu, _edit, _app.Settings.CurrentDeskTheme());
        _scene.Desk.KeyShape = _app.Settings.CurrentKeyShape();
        _desk = new DeskRig(_layout, 9);
        _desk.Struck += hand => _cat.TypingBob(hand == Hand.Left ? 1f : -1f);
        ShowWindow(_hwnd, SW_SHOW);
        SetForegroundWindow(_hwnd);
    }

    private void LoadEditFromApp()
    {
        _editId = _app.CurrentCatId;
        _edit = _app.Library.Resolve(_editId);
        _editName = _app.Library.List().FirstOrDefault(e => e.Id == _editId && !e.IsPreset)?.NameEn;
        _saveName = _editName ?? "";
        _hsv = Ui.ToHsv(SlotColor(_colorSlot));
    }

    public void Focus()
    {
        if (_hwnd == 0) return;
        ShowWindow(_hwnd, 9 /* SW_RESTORE */);
        SetForegroundWindow(_hwnd);
    }

    /// <summary>Settings changed elsewhere (tray menu): redraw, and reload the cat if it changed.</summary>
    public void ShowTab(string tab)
    {
        _tab = tab;
        _scroll = 0;
        _dirty = true;
    }

    public void Refresh()
    {
        if (_hwnd == 0) return;
        if (_app.CurrentCatId != _editId && !_editDirty)
        {
            LoadEditFromApp();
            _scene?.Cat.SetAppearance(_edit);
        }
        _scene?.Desk.SetTheme(_app.Settings.CurrentDeskTheme());
        _dirty = true;
    }

    public void Close()
    {
        if (_hwnd != 0) DestroyWindow(_hwnd);
    }

    private void OnDestroyed()
    {
        if (_editDirty) AutoSave();
        _hwnd = 0;
        Dispose();
    }

    public void Dispose()
    {
        _photoBmp?.Dispose();
        _photoBmp = null;
        _photoMarkerBrush?.Dispose();
        _photoMarkerBrush = null;
        foreach (var b in _thumbs.Values) b.Dispose();
        _thumbs.Clear();
        _scene?.Dispose(); _scene = null;
        _ui?.Dispose(); _ui = null;
        _gpu?.Dispose(); _gpu = null;
        if (_current == this) _current = null;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        var self = _current;
        var ui = self?._ui;
        if (self is null || ui is null || self._hwnd != hwnd) return DefWindowProcW(hwnd, msg, wParam, lParam);

        switch (msg)
        {
            case WM_MOUSEMOVE:
                ui.Mouse = new Vector2(LoWord(lParam), HiWord(lParam)) / self._scale;
                self._dirty = true;
                return 0;
            case WM_LBUTTONDOWN:
                SetCapture(hwnd);
                ui.Mouse = new Vector2(LoWord(lParam), HiWord(lParam)) / self._scale;
                ui.Down = true; ui.Pressed = true;
                self._dirty = true;
                return 0;
            case WM_LBUTTONUP:
                ReleaseCapture();
                ui.Mouse = new Vector2(LoWord(lParam), HiWord(lParam)) / self._scale;
                ui.Down = false; ui.Released = true;
                self._dirty = true;
                return 0;
            case WM_MOUSEWHEEL:
                ui.Wheel += HiWord(wParam) / 120f;
                self._dirty = true;
                return 0;
            case WM_CHAR:
                ui.Typed.Add((char)wParam);
                self._dirty = true;
                return 0;
            case WM_KEYDOWN:
            case WM_SYSKEYDOWN:
                ui.Keys.Add(((uint)wParam, GetKeyState(0x11) < 0, GetKeyState(0x12) < 0, GetKeyState(0x10) < 0));
                self._dirty = true;
                if (msg == WM_SYSKEYDOWN && ui.Focus is not null) return 0; // keep Alt combos for the hotkey field
                break;
            case WM_ACTIVATE:
                self._dirty = true;
                break;
            case WM_DPICHANGED:
            {
                self._scale = HiWord(wParam) / 96f;
                var r = (RECT*)lParam;
                SetWindowPos(hwnd, 0, r->Left, r->Top, r->Width, r->Height, SWP_NOZORDER | SWP_NOACTIVATE);
                self._resized = true;
                self._dirty = true;
                return 0;
            }
            case WM_CLOSE:
                DestroyWindow(hwnd);
                return 0;
            case WM_DESTROY:
                self.OnDestroyed();
                return 0;
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    // ======================================================================================
    // Frame
    // ======================================================================================

    /// <summary>Called from the app loop: animates the preview (~30 fps) and redraws on input.</summary>
    public void Tick()
    {
        if (_hwnd == 0 || _gpu is null || _ui is null) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (_editDirty && now >= _saveAt) AutoSave();
        if (!_dirty && now - _lastFrame < 1 / 30.0) return;
        _dirty = false;
        _lastFrame = now;

        if (_resized)
        {
            _gpu.Resize((int)(W * _scale), (int)(H * _scale));
            _resized = false;
        }
        Simulate(now);
        Render(now);
        RenderPendingThumbs();
    }

    /// <summary>The preview cat types and mouses around on its own.</summary>
    private void Simulate(double now)
    {
        float dt = (float)Math.Min(now - _lastSim, 0.1);
        _lastSim = now;
        if (now >= _nextKey)
        {
            if (_heldKey != 0) _desk.OnKeyUp(_heldKey);
            if (_rng.Chance(0.15f)) { _desk.OnMouseMove((int)_rng.Range(-80, 80), (int)_rng.Range(-40, 40)); _heldKey = 0; }
            else
            {
                var all = KeyboardLayout.All;
                _heldKey = all.ElementAt((int)(_rng.NextUInt() % (uint)all.Count)).Code;
                _desk.OnKeyDown(_heldKey);
            }
            _nextKey = now + _rng.Range(0.12f, 0.45f) + (_rng.Chance(0.1f) ? 1.2f : 0f);
        }
        _desk.Update(dt);
        var mouse = _ui!.Mouse;
        _cat.SetBodyInfluence(_desk.BodyLeanHint, _desk.BodyShiftHint);
        _cat.Update(dt, null, _desk.Pose.Attention - _layout.HeadCenter, _desk.Pose.AttentionWeight);
    }

    private void Render(double now)
    {
        var gpu = _gpu!;
        var ui = _ui!;
        var ctx = gpu.Ctx;
        ui.Rtl = Strings.Rtl;
        ui.RegionX = 0;
        ui.RegionW = W;
        ui.Offset = Vector2.Zero;
        if (_tab == "cat") _scene!.Prepare(_layout, Matrix3x2.CreateScale(1.05f * _scale));

        ctx.BeginDraw();
        ctx.Transform = Matrix3x2.CreateScale(_scale);
        ctx.Clear(new Color4(Ui.Bg.R, Ui.Bg.G, Ui.Bg.B, 1));

        DrawSidebar(ui);
        switch (_tab)
        {
            case "cat": DrawCatTab(ui, now); break;
            case "desk": DrawDeskTab(ui); break;
            case "display": DrawDisplayTab(ui); break;
            case "behavior": DrawBehaviorTab(ui); break;
            case "care": DrawCareTab(ui); break;
            case "interact": DrawInteractTab(ui); break;
            case "shortcuts": DrawShortcutsTab(ui); break;
            case "stats": DrawStatsTab(ui); break;
            default: DrawGeneralTab(ui); break;
        }

        gpu.EndDrawAndPresent(0);
        ui.EndFrame();
    }

    private void Changed()
    {
        _app.ApplySettings();
        _app.SaveSettings();
        _dirty = true;
    }

    private void DrawSidebar(Ui ui)
    {
        ui.Fill(ui.R(12, 12, 180, H - 24), Ui.Panel, 16);
        ui.Label(ui.R(28, 22, 150, 40), Strings.T("app"), 20, Ui.Accent, bold: true);
        string[] tabs = ["cat", "desk", "care", "interact", "display", "behavior", "shortcuts", "stats", "general"];
        for (int i = 0; i < tabs.Length; i++)
        {
            if (ui.Button("tab." + tabs[i], ui.R(24, 74 + i * 48, 156, 40), Strings.T(tabs[i]), _tab == tabs[i]))
            {
                _tab = tabs[i];
                _scroll = 0;
            }
        }
        ui.Label(ui.R(24, H - 52, 156, 28), $"v{Updater.Current}", 11, Ui.Muted, align: Vortice.DirectWrite.TextAlignment.Center);
    }

    private void Title(Ui ui, string key) => ui.Label(ui.R(ContentX, 16, ContentW, 40), Strings.T(key), 20, Ui.Text, bold: true);

    // ======================================================================================
    // Cat tab
    // ======================================================================================

    private void DrawCatTab(Ui ui, double now)
    {
        var ctx = _gpu!.Ctx;

        // Live preview.
        var box = ui.R(ContentX, 14, 330, 284);
        ui.Fill(box, Ui.Panel, 16);
        ui.Stroke(box, Ui.Border, 16);
        float k = 1.05f;
        var world = Matrix3x2.CreateScale(k) * Matrix3x2.CreateTranslation(box.X + (box.W - SceneLayout.Width * k) / 2, box.Y + 4)
                    * Matrix3x2.CreateScale(_scale);
        _scene!.Draw(_cat.Pose, _desk, _layout, world, (float)now, _cat.Particles);
        ctx.Transform = Matrix3x2.CreateScale(_scale);

        // Sub-tabs.
        string[] subs = ["breed", "coat", "colors", "shape", "accessories", "myCats"];
        float sx = ContentX + 346;
        for (int i = 0; i < subs.Length; i++)
        {
            float x = sx + i % 3 * 110, y = 14 + i / 3 * 46;
            if (ui.Button("sub." + subs[i], ui.R(x, y, 102, 38), Strings.T(subs[i]), _catTab == subs[i]))
            {
                _catTab = subs[i];
                _scroll = 0;
            }
        }
        if (ui.Button("random", ui.R(sx, 112, 157, 40), "🎲 " + Strings.T("random"), primary: true))
            Edit(CatRandomizer.Create(_rng));
        if (ui.Button("photo", ui.R(sx + 165, 112, 157, 40), "📷 " + Strings.T("fromPhoto"), primary: true))
            FromPhoto(now);

        ui.Label(ui.R(sx, 160, 322, 26), Strings.T("name"), 12, Ui.Muted);
        ui.TextField("name", ui.R(sx, 186, 212, 38), ref _saveName);
        if (ui.Button("saveAs", ui.R(sx + 220, 186, 102, 38), Strings.T("save"), primary: true) && _saveName.Trim().Length > 0)
        {
            var id = _app.Library.Save(_saveName.Trim(), _edit);
            _editId = id;
            _editName = _saveName.Trim();
            _editDirty = false;
            _app.SetCat(id);
            _savedFlash = now;
        }
        if (now - _savedFlash < 2) ui.Label(ui.R(sx, 230, 322, 26), "✓ " + Strings.T("saved"), 12, Ui.Accent, bold: true);
        else if (now - _photoFlash < 6) ui.Label(ui.R(sx, 228, 322, 64), Strings.T(_photoNote), 12, _photoNote == "photoFail" ? Ui.Muted : Ui.Accent, bold: true);

        // Sub-tab content (scrollable).
        var area = new RectF(ContentX, 312, ContentW, H - 312 - 14);
        ui.Fill(ui.R(area.X, area.Y, area.W, area.H), Ui.Panel, 16);
        var clip = ui.R(area.X + 4, area.Y + 4, area.W - 8, area.H - 8);
        ui.PushClip(clip);
        float contentH = _catTab switch { "shape" => 330, "myCats" => 40 + 44 * _app.Library.List().Count(e => !e.IsPreset), "colors" => 330, _ => 320 };
        if (ui.Hovered(clip)) _scroll = Math.Clamp(_scroll + ui.Wheel * 40, -(MathF.Max(0, contentH - area.H + 16)), 0);
        ui.Offset = new Vector2(0, _scroll);
        float x0 = area.X + 14, y0 = area.Y + 14, w0 = area.W - 28;
        switch (_catTab)
        {
            case "breed": DrawBreeds(ui, x0, y0); break;
            case "coat": DrawCoats(ui, x0, y0); break;
            case "colors": DrawColors(ui, x0, y0, w0); break;
            case "shape": DrawShape(ui, x0, y0, w0); break;
            case "accessories": DrawAccessories(ui, x0, y0, w0); break;
            case "photo": DrawPhoto(ui, x0, y0, w0); break;
            default: DrawMyCats(ui, x0, y0, w0); break;
        }
        ui.Offset = Vector2.Zero;
        ui.PopClip();
    }

    /// <summary>Builds the cat from a photo of the user's own pet (read locally, never kept).</summary>
    private void FromPhoto(double now)
    {
        var path = PhotoPicker.Pick(_hwnd, Strings.T("fromPhoto"), Strings.T("pictures"));
        if (path is null) return;
        _photoFlash = now;
        if (!PhotoPicker.TryLoad(path, 480, out var px, out int w, out int h))
        {
            _photoNote = "photoFail";
            return;
        }
        _photoPx = px;
        _photoW = w;
        _photoH = h;
        _photoBmp?.Dispose();
        unsafe
        {
            fixed (byte* p = px)
                _photoBmp = _gpu!.Ctx.CreateBitmap(new SizeI(w, h), (nint)p, (uint)(w * 4),
                    new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
        }
        _photoBasis = _edit with { PhotoMarks = null };
        // A first guess: cats are usually photographed face up, in the middle.
        _faceBox = new RectF(0.3f, 0.12f, 0.4f, 0.4f);
        _eyePick = null;
        string name = Path.GetFileNameWithoutExtension(path).Trim();
        if (name.Length > 24) name = name[..24];
        if (name.Length == 0) name = Strings.T("myCat");
        _catTab = "photo";
        _scroll = 0;
        Reanalyze();
        _editName = name;
        _saveName = name;
    }

    private void Reanalyze()
    {
        if (_photoPx is null) return;
        var result = PetPhoto.Analyze(_photoPx, _photoW, _photoH, _photoW * 4, _photoBasis, _faceBox, _eyePick);
        _photoMarks = result.Look.PhotoMarks?.Count ?? 0;
        _photoNote = result.EyesFound ? "photoDone" : "photoNoEyes";
        Edit(result.Look);
    }

    /// <summary>The photo with the face box: drag to box the face, click an eye to take its colour.</summary>
    private void DrawPhoto(Ui ui, float x0, float y0, float w0)
    {
        if (_photoBmp is null || _photoPx is null)
        {
            _catTab = "colors";
            return;
        }
        float k = MathF.Min(330f / _photoW, 270f / _photoH);
        float iw = _photoW * k, ih = _photoH * k;
        var img = ui.R(x0, y0, iw, ih);
        _gpu!.Ctx.DrawBitmap(_photoBmp, new Rect(img.X, img.Y, img.W, img.H), 1f, BitmapInterpolationMode.Linear, null);

        Vector2 Norm(Vector2 m) => new(Math.Clamp((m.X - img.X) / img.W, 0f, 1f), Math.Clamp((m.Y - img.Y) / img.H, 0f, 1f));
        if (ui.Pressed && img.Contains(ui.Mouse))
        {
            _dragFrom = Norm(ui.Mouse);
            _dragMoved = false;
        }
        if (_dragFrom is { } from)
        {
            var to = Norm(ui.Mouse);
            if (Vector2.Distance(from, to) > 0.03f) _dragMoved = true;
            if (_dragMoved && ui.Down)
                _faceBox = new RectF(MathF.Min(from.X, to.X), MathF.Min(from.Y, to.Y), MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y));
            if (ui.Released || !ui.Down)
            {
                if (!_dragMoved) _eyePick = from;
                _dragFrom = null;
                Reanalyze();
            }
        }

        // Dim everything outside the face box.
        if (_faceBox is { } f)
        {
            var b = new RectF(img.X + f.X * img.W, img.Y + f.Y * img.H, f.W * img.W, f.H * img.H);
            var shade = new RgbaColor(0, 0, 0);
            ui.Fill(new RectF(img.X, img.Y, img.W, b.Y - img.Y), shade, 0, 0.45f);
            ui.Fill(new RectF(img.X, b.Bottom, img.W, img.Bottom - b.Bottom), shade, 0, 0.45f);
            ui.Fill(new RectF(img.X, b.Y, b.X - img.X, b.H), shade, 0, 0.45f);
            ui.Fill(new RectF(b.Right, b.Y, img.Right - b.Right, b.H), shade, 0, 0.45f);
            ui.Stroke(b, Ui.Accent, 6, 2.2f);
        }
        if (_eyePick is { } e)
        {
            var c = new Vector2(img.X + e.X * img.W, img.Y + e.Y * img.H);
            _gpu.Ctx.DrawEllipse(new Ellipse(c, 7, 7), _photoMarkerBrush ??= _gpu.Ctx.CreateSolidColorBrush(new Color4(1, 1, 1, 1)), 2.4f);
        }

        float tx = x0 + 350, tw = w0 - 350;
        ui.Label(ui.R(tx, y0, tw, 44), Strings.T("photoStep1"), 13, Ui.Text);
        ui.Label(ui.R(tx, y0 + 50, tw, 44), Strings.T("photoStep2"), 13, Ui.Text);
        ui.Label(ui.R(tx, y0 + 104, tw, 26), string.Format(Strings.T("photoMarks"), _photoMarks), 12, Ui.Accent, bold: true);
        if (ui.Button("photoDone", ui.R(tx, y0 + 150, 140, 38), Strings.T("photoOk"), primary: true))
        {
            _catTab = "colors";
            _photoPx = null;
            _photoBmp?.Dispose();
            _photoBmp = null;
        }
        if (ui.Button("photoAgain", ui.R(tx + 150, y0 + 150, 150, 38), Strings.T("photoAnother"))) FromPhoto(_clock.Elapsed.TotalSeconds);
        _dirty = true;
    }

    private void Edit(CatAppearance next)
    {
        _edit = next;
        _scene!.Cat.SetAppearance(next);
        _app.PreviewCat(next);
        _editDirty = true;
        _saveAt = _clock.Elapsed.TotalSeconds + 0.8;
        foreach (var key in _thumbs.Keys.Where(k => k.StartsWith("coat:", StringComparison.Ordinal)).ToList())
        {
            _thumbs[key].Dispose();
            _thumbs.Remove(key);
        }
        _hsv = Ui.ToHsv(SlotColor(_colorSlot));
        _dirty = true;
    }

    /// <summary>Edits are kept automatically: under the cat's saved name, or as "My cat".</summary>
    private void AutoSave()
    {
        _editDirty = false;
        string name = _editName ?? Strings.T("myCat");
        var id = _app.Library.Save(name, _edit);
        _editId = id;
        _editName = name;
        if (_saveName.Length == 0) _saveName = name;
        _app.SetCat(id);
    }

    private void DrawThumb(RectF dest, string key, Func<CatAppearance> look)
    {
        int px = (int)(MathF.Min(dest.W, dest.H) * _scale);
        if (px < 8) return;
        key += ":" + px;
        if (_thumbs.TryGetValue(key, out var bmp))
        {
            float side = MathF.Min(dest.W, dest.H);
            var r = new Rect(dest.X + (dest.W - side) / 2, dest.Y + (dest.H - side) / 2, side, side);
            _gpu!.Ctx.DrawBitmap(bmp, r, 1f, BitmapInterpolationMode.Linear, null);
        }
        else if (!_pendingThumbs.Any(p => p.key == key))
        {
            _pendingThumbs.Add((key, look(), px));
        }
    }

    /// <summary>Thumbnails are rendered between frames (into cached bitmaps) to keep frames cheap.</summary>
    private void RenderPendingThumbs()
    {
        if (_pendingThumbs.Count == 0 || _gpu is null) return;
        var ctx = _gpu.Ctx;
        var oldTarget = ctx.Target;
        foreach (var (key, look, px) in _pendingThumbs)
        {
            var bmp = ctx.CreateBitmap(new SizeI(px, px), IntPtr.Zero, 0,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target));
            ctx.Target = bmp;
            ctx.BeginDraw();
            ctx.Clear(new Color4(0, 0, 0, 0));
            using (var r = new CatRenderer(_gpu, look))
            {
                var pose = new CatPose { Breath = 0.5f, PupilDilation = 0.5f, Tail = new TailChain() };
                r.DrawHead(pose, Matrix3x2.CreateTranslation(-36, -2) * Matrix3x2.CreateScale(px / 184f));
            }
            ctx.EndDraw();
            _thumbs[key] = bmp;
        }
        ctx.Target = oldTarget;
        oldTarget?.Dispose();
        _pendingThumbs.Clear();
        _dirty = true;
    }

    private void DrawBreeds(Ui ui, float x0, float y0)
    {
        var all = Breeds.All;
        for (int i = 0; i < all.Count; i++)
        {
            var b = all[i];
            var r = ui.R(x0 + i % 6 * 106, y0 + i / 6 * 140, 98, 132);
            if (ui.Card("breed." + b.Id, r, Strings.T("breed." + b.Id, b.NameEn), _edit.BreedId == b.Id && _editId == b.Id,
                        d => DrawThumb(d, "breed:" + b.Id, () => b.Look)))
            {
                _edit = b.Look;
                _editId = b.Id;
                _editName = null;
                _editDirty = false;
                _scene!.Cat.SetAppearance(_edit);
                _app.SetCat(b.Id);
                _hsv = Ui.ToHsv(SlotColor(_colorSlot));
            }
        }
    }

    private void DrawCoats(Ui ui, float x0, float y0)
    {
        var coats = Breeds.Coats;
        for (int i = 0; i < coats.Count; i++)
        {
            var (kind, fa, en) = coats[i];
            var r = ui.R(x0 + i % 8 * 79, y0 + i / 8 * 116, 73, 108);
            var look = _edit with { Coat = kind, Head = HeadAccessory.None, Face = FaceAccessory.None };
            if (ui.Card("coat." + kind, r, Strings.T("coat." + kind, en), _edit.Coat == kind,
                        d => DrawThumb(d, "coat:" + kind, () => look)))
                Edit(_edit with { Coat = kind });
        }
    }

    private static readonly string[] SlotKeys = ["fur", "pattern", "fur2", "white", "belly", "eyes", "eyes", "nose", "innerEar", "accColor"];

    private RgbaColor SlotColor(int i) => i switch
    {
        0 => _edit.Fur, 1 => _edit.PatternColor, 2 => _edit.Secondary, 3 => _edit.White, 4 => _edit.Belly,
        5 => _edit.Iris, 6 => _edit.IrisRightOrLeft, 7 => _edit.Nose, 8 => _edit.InnerEar, _ => _edit.AccessoryColor,
    };

    private CatAppearance WithSlot(int i, RgbaColor c) => i switch
    {
        0 => _edit with { Fur = c }, 1 => _edit with { PatternColor = c }, 2 => _edit with { Secondary = c },
        3 => _edit with { White = c }, 4 => _edit with { Belly = c }, 5 => _edit with { Iris = c },
        6 => _edit with { IrisRight = c }, 7 => _edit with { Nose = c }, 8 => _edit with { InnerEar = c },
        _ => _edit with { AccessoryColor = c },
    };

    private static readonly RgbaColor[] Palette =
    [
        RgbaColor.FromHex("#F4A95E"), RgbaColor.FromHex("#D27A36"), RgbaColor.FromHex("#2E2A2B"), RgbaColor.FromHex("#6B4636"),
        RgbaColor.FromHex("#8E9AAA"), RgbaColor.FromHex("#C9C6C0"), RgbaColor.FromHex("#FBF7F1"), RgbaColor.FromHex("#F3D9B1"),
        RgbaColor.FromHex("#B8A9B5"), RgbaColor.FromHex("#86C25F"), RgbaColor.FromHex("#E3B23C"), RgbaColor.FromHex("#6FA8DC"),
        RgbaColor.FromHex("#E8505B"), RgbaColor.FromHex("#FF7AA2"), RgbaColor.FromHex("#A55EEA"), RgbaColor.FromHex("#43B581"),
    ];

    private void DrawColors(Ui ui, float x0, float y0, float w0)
    {
        for (int i = 0; i < SlotKeys.Length; i++)
        {
            var row = ui.R(x0, y0 + i * 31, 250, 28);
            string label = Strings.T(SlotKeys[i]) + (i == 5 ? " ◐" : i == 6 ? " ◑" : "");
            if (ui.Button("slot." + i, row, "", _colorSlot == i))
            {
                _colorSlot = i;
                _hsv = Ui.ToHsv(SlotColor(i));
            }
            var sw = ui.R(x0 + 8, y0 + i * 31 + 5, 18, 18);
            ui.Swatch("slotsw." + i, sw, SlotColor(i), false);
            ui.Label(ui.R(x0 + 34, y0 + i * 31, 210, 28), label, 12);
        }

        var pick = ui.R(x0 + 270, y0, 220, 210);
        if (ui.ColorPicker("picker", pick, ref _hsv))
        {
            var c = DeskRenderer.Hsv(_hsv.X, _hsv.Y, _hsv.Z);
            Edit(WithSlot(_colorSlot, c));
        }
        for (int i = 0; i < Palette.Length; i++)
        {
            var r = ui.R(x0 + 270 + i % 8 * 28, y0 + 222 + i / 8 * 28, 22, 22);
            if (ui.Swatch("pal." + i, r, Palette[i], SlotColor(_colorSlot).ToHex() == Palette[i].ToHex()))
            {
                _hsv = Ui.ToHsv(Palette[i]);
                Edit(WithSlot(_colorSlot, Palette[i]));
            }
        }
    }

    private void DrawShape(Ui ui, float x0, float y0, float w0)
    {
        float cw = (w0 - 24) / 2;
        var e = _edit;
        bool changed = false;
        float v;
        string P(float f) => $"{f * 100:0}%";

        void S(string id, int col, int row, string key, float cur, float min, float max, Func<float, CatAppearance> with)
        {
            v = cur;
            if (ui.Slider(id, x0 + col * (cw + 24), y0 + row * 38, cw, Strings.T(key), ref v, min, max, P(v)))
            {
                e = with(v);
                changed = true;
            }
        }

        S("hw", 0, 0, "headWidth", e.HeadWidth, 0.85f, 1.2f, f => e with { HeadWidth = f });
        S("ch", 0, 1, "cheeks", e.CheekPuff, 0f, 2.2f, f => e with { CheekPuff = f });
        S("es", 0, 2, "earSize", e.EarSize, 0.65f, 1.45f, f => e with { EarSize = f });
        S("ey", 0, 3, "eyeSize", e.EyeSize, 0.85f, 1.25f, f => e with { EyeSize = f });
        S("mz", 0, 4, "muzzle", e.MuzzleSize, 0.75f, 1.25f, f => e with { MuzzleSize = f });
        S("bw", 0, 5, "bodyWidth", e.BodyWidth, 0.88f, 1.15f, f => e with { BodyWidth = f });
        S("fl", 1, 0, "fur.len", e.FurLength, 0f, 1f, f => e with { FurLength = f });
        S("tf", 1, 1, "fluff", e.TailFluff, 0.6f, 1.8f, f => e with { TailFluff = f });
        S("tl", 1, 2, "tailLength", e.TailLength, 0f, 1f, f => e with { TailLength = f });
        S("tu", 1, 3, "earTufts", e.EarTufts, 0f, 1f, f => e with { EarTufts = f });

        bool fold = e.EarFold > 0.5f, bald = e.Hairless;
        if (ui.Toggle("fold", x0 + cw + 24, y0 + 4 * 38, cw, Strings.T("earFold"), ref fold)) { e = e with { EarFold = fold ? 1 : 0 }; changed = true; }
        if (ui.Toggle("bald", x0 + cw + 24, y0 + 5 * 38, cw, Strings.T("hairless"), ref bald)) { e = e with { Hairless = bald }; changed = true; }
        if (changed) Edit(e);
    }

    private void DrawAccessories(Ui ui, float x0, float y0, float w0)
    {
        float y = y0;
        void Row<T>(string key, IReadOnlyList<(T id, string fa, string en)> items, T current, Func<T, CatAppearance> with) where T : struct, Enum
        {
            ui.Label(ui.R(x0, y, 90, 34), Strings.T(key), 13, Ui.Muted, bold: true);
            for (int i = 0; i < items.Count; i++)
            {
                var (id, fa, en) = items[i];
                var r = ui.R(x0 + 96 + i % 6 * 92, y + i / 6 * 40, 86, 34);
                if (ui.Button(key + "." + id, r, Strings.T(key + "." + id, en), EqualityComparer<T>.Default.Equals(id, current)))
                    Edit(with(id));
            }
            y += ((items.Count + 5) / 6) * 40 + 10;
        }
        Row("head", Breeds.HeadItems, _edit.Head, v => _edit with { Head = v });
        Row("neck", Breeds.NeckItems, _edit.Neck, v => _edit with { Neck = v });
        Row("face", Breeds.FaceItems, _edit.Face, v => _edit with { Face = v });

        ui.Label(ui.R(x0, y, 90, 30), Strings.T("accColor"), 13, Ui.Muted, bold: true);
        for (int i = 0; i < Palette.Length; i++)
        {
            var r = ui.R(x0 + 96 + i * 30, y + 4, 24, 24);
            if (ui.Swatch("acc." + i, r, Palette[i], _edit.AccessoryColor.ToHex() == Palette[i].ToHex()))
                Edit(_edit with { AccessoryColor = Palette[i] });
        }
    }

    private void DrawMyCats(Ui ui, float x0, float y0, float w0)
    {
        var saved = _app.Library.List().Where(e => !e.IsPreset).ToList();
        if (saved.Count == 0)
        {
            ui.Label(ui.R(x0, y0, w0, 40), Strings.T("noSaved"), 13, Ui.Muted);
            return;
        }
        for (int i = 0; i < saved.Count; i++)
        {
            var c = saved[i];
            float y = y0 + i * 44;
            bool current = c.Id == _editId;
            var row = ui.R(x0, y, w0, 38);
            ui.Fill(row, current ? Ui.AccentSoft : Ui.Bg, 10);
            ui.Label(ui.R(x0 + 14, y, w0 - 260, 38), c.NameEn, 13, Ui.Text, current);
            if (ui.Button("use." + c.Id, ui.R(x0 + w0 - 236, y + 3, 110, 32), Strings.T("use"), current))
            {
                _app.SetCat(c.Id);
                LoadEditFromApp();
                _scene!.Cat.SetAppearance(_edit);
            }
            if (ui.Button("del." + c.Id, ui.R(x0 + w0 - 118, y + 3, 110, 32), Strings.T("delete")))
            {
                _app.Library.Delete(c.Id);
                if (current) { _app.SetCat("domestic"); LoadEditFromApp(); _scene!.Cat.SetAppearance(_edit); }
            }
        }
    }

    // ======================================================================================
    // Other tabs
    // ======================================================================================

    private static readonly string[] KeyboardParts = ["kb.body", "kb.keys", "kb.letters", "kb.accent", "kb.glow", "kb.mouse"];
    private static readonly string[] KeyShapes = ["classic", "square", "round"];
    private int _kbPart;
    private Vector3 _kbHsv = new(0f, 0f, 0.2f);
    private bool _kbSynced;

    private static string PartColor(CustomKeyboard k, int part) => part switch
    {
        0 => k.Body, 1 => k.Keys, 2 => k.Letters, 3 => k.Accent, 4 => k.Glow, _ => k.Mouse,
    };

    private static void SetPartColor(CustomKeyboard k, int part, string hex)
    {
        switch (part)
        {
            case 0: k.Body = hex; break;
            case 1: k.Keys = hex; break;
            case 2: k.Letters = hex; break;
            case 3: k.Accent = hex; break;
            case 4: k.Glow = hex; break;
            default: k.Mouse = hex; break;
        }
    }

    private static RgbaColor Hex(string hex)
    {
        try { return RgbaColor.FromHex(hex); }
        catch (FormatException) { return new RgbaColor(0.5f, 0.5f, 0.5f); }
    }

    /// <summary>Shows the user's own keyboard on the cat's desk and in the preview, and keeps it.</summary>
    private void UseCustomKeyboard()
    {
        _app.SetDeskTheme("custom");
        _scene!.Desk.SetTheme(_app.Settings.CurrentDeskTheme());
        _dirty = true;
    }

    private void DrawDeskTab(Ui ui)
    {
        Title(ui, "desk");
        var s = _app.Settings;
        ui.Label(ui.R(ContentX, 62, ContentW, 28), Strings.T("theme"), 14, Ui.Muted, bold: true);
        var themes = DeskTheme.Presets.Append(DeskTheme.FromCustom(s.Keyboard)).ToList();
        for (int i = 0; i < themes.Count; i++)
        {
            var t = themes[i];
            var r = ui.R(ContentX + i % 4 * 162, 92 + i / 4 * 100, 152, 92);
            if (ui.Card("theme." + t.Id, r, Strings.T("theme." + t.Id), s.DeskTheme == t.Id, d =>
            {
                ui.Fill(new RectF(d.X + 10, d.Y + 44, d.W - 20, 8), new RgbaColor(0, 0, 0, 0.08f), 4);
                ui.Fill(new RectF(d.X + 18, d.Y + 16, d.W - 62, 30), t.KeyboardCase, 6);
                for (int k = 0; k < 4; k++)
                    ui.Fill(new RectF(d.X + 24 + k * ((d.W - 74) / 4f), d.Y + 22, (d.W - 74) / 4f - 4, 8), k == 1 ? t.KeyGlow : t.Key, 2);
                ui.Fill(new RectF(d.X + 24, d.Y + 34, d.W - 74, 8), t.Key, 2);
                ui.Fill(new RectF(d.Right - 36, d.Y + 18, 16, 24), t.MouseBody, 8);
            }))
            {
                _app.SetDeskTheme(t.Id);
                _scene!.Desk.SetTheme(s.CurrentDeskTheme());
                if (t.Id == "custom") _kbHsv = Ui.ToHsv(Hex(PartColor(s.Keyboard, _kbPart)));
                _dirty = true;
            }
        }

        float y = 300;
        ui.Label(ui.R(ContentX, y + 2, 150, 30), Strings.T("keyShape"), 13);
        for (int i = 0; i < KeyShapes.Length; i++)
        {
            if (ui.Button("shape." + KeyShapes[i], ui.R(ContentX + 150 + i * 122, y, 114, 32), Strings.T("keyShape." + KeyShapes[i]), s.KeyShape == KeyShapes[i]))
            {
                s.KeyShape = KeyShapes[i];
                _scene!.Desk.KeyShape = s.CurrentKeyShape();
                Changed();
            }
        }
        y += 44;
        bool left = s.LeftHanded, labels = s.KeyLabels, pops = s.KeyPops;
        if (ui.Toggle("mouseLeft", ContentX, y, 310, Strings.T("mouseLeft"), ref left)) { s.LeftHanded = left; Changed(); }
        if (ui.Toggle("keyLabels", ContentX + 330, y, 310, Strings.T("keyLabels"), ref labels))
        {
            s.KeyLabels = labels;
            _scene!.Desk.ShowLabels = labels;
            Changed();
        }
        y += 38;
        if (ui.Toggle("keyPops", ContentX, y, 310, Strings.T("keyPops"), ref pops)) { s.KeyPops = pops; Changed(); }
        y += 48;
        if (s.DeskTheme != "custom") return;

        // My keyboard: pick a part, then its colour.
        var kb = s.Keyboard;
        if (!_kbSynced)
        {
            _kbHsv = Ui.ToHsv(Hex(PartColor(kb, _kbPart)));
            _kbSynced = true;
        }
        for (int i = 0; i < KeyboardParts.Length; i++)
        {
            var row = ui.R(ContentX, y + i * 29, 250, 26);
            if (ui.Button("kbpart." + i, row, "", _kbPart == i))
            {
                _kbPart = i;
                _kbHsv = Ui.ToHsv(Hex(PartColor(kb, i)));
            }
            ui.Swatch("kbsw." + i, ui.R(ContentX + 8, y + i * 29 + 4, 18, 18), Hex(PartColor(kb, i)), false);
            ui.Label(ui.R(ContentX + 34, y + i * 29, 210, 26), Strings.T(KeyboardParts[i]), 12);
        }
        bool rainbow = kb.Rainbow;
        if (ui.Toggle("kbRainbow", ContentX, y + KeyboardParts.Length * 29 + 4, 250, Strings.T("kb.rainbow"), ref rainbow))
        {
            kb.Rainbow = rainbow;
            UseCustomKeyboard();
            _app.SaveSettings();
        }
        var pick = ui.R(ContentX + 270, y, 200, 150);
        if (ui.ColorPicker("kbpicker", pick, ref _kbHsv))
        {
            SetPartColor(kb, _kbPart, DeskRenderer.Hsv(_kbHsv.X, _kbHsv.Y, _kbHsv.Z).ToHex());
            UseCustomKeyboard();
            _app.SaveSettings();
        }
        for (int i = 0; i < Palette.Length; i++)
        {
            var r = ui.R(ContentX + 270 + i % 8 * 26, y + 158 + i / 8 * 26, 22, 22);
            if (ui.Swatch("kbpal." + i, r, Palette[i], PartColor(kb, _kbPart) == Palette[i].ToHex()))
            {
                _kbHsv = Ui.ToHsv(Palette[i]);
                SetPartColor(kb, _kbPart, Palette[i].ToHex());
                UseCustomKeyboard();
                _app.SaveSettings();
            }
        }
    }

    private void DrawDisplayTab(Ui ui)
    {
        Title(ui, "display");
        var s = _app.Settings;
        float y = 70, w = 520;
        float scale = s.Scale, op = s.Opacity;
        if (ui.Slider("scale", ContentX, y, w, Strings.T("scale"), ref scale, AppSettings.MinScale, AppSettings.MaxScale, $"{scale * 100:0}%"))
        { s.Scale = MathF.Round(scale * 20) / 20; Changed(); }
        y += 44;
        if (ui.Slider("opacity", ContentX, y, w, Strings.T("opacity"), ref op, AppSettings.MinOpacity, 1f, $"{op * 100:0}%"))
        { s.Opacity = op; Changed(); }
        y += 52;
        bool perf = s.ShowPerf, top = s.TopMost, green = s.GreenScreen;
        if (ui.Toggle("perf", ContentX, y, w, Strings.T("perf"), ref perf)) { s.ShowPerf = perf; Changed(); }
        y += 40;
        if (ui.Toggle("top", ContentX, y, w, Strings.T("topmost"), ref top)) { s.TopMost = top; Changed(); }
        y += 40;
        if (ui.Toggle("green", ContentX, y, w, Strings.T("green"), ref green)) { s.GreenScreen = green; Changed(); }
        y += 40;
        bool locked = s.Locked;
        if (ui.Toggle("lock", ContentX, y, w, Strings.T("lock"), ref locked)) { s.Locked = locked; Changed(); }
    }

    private void DrawBehaviorTab(Ui ui)
    {
        Title(ui, "behavior");
        var s = _app.Settings;
        float y = 70, w = 560;
        string Sec(float v) => v <= 0 ? Strings.T("never") : $"{v:0}";
        float sleepy = s.SleepyDelay, asleep = s.AsleepDelay, vol = s.Volume;
        if (ui.Slider("sleepy", ContentX, y, w, Strings.T("sleepy"), ref sleepy, 0, 300, Sec(sleepy)))
        { s.SleepyDelay = MathF.Round(sleepy / 5) * 5; Changed(); }
        y += 44;
        if (ui.Slider("asleep", ContentX, y, w, Strings.T("asleep"), ref asleep, 0, 1200, Sec(asleep)))
        { s.AsleepDelay = MathF.Round(asleep / 10) * 10; Changed(); }
        y += 52;
        bool snd = s.Sounds, priv = s.Privacy;
        if (ui.Toggle("sounds", ContentX, y, w, Strings.T("sounds"), ref snd)) { s.Sounds = snd; Changed(); }
        y += 40;
        if (ui.Slider("vol", ContentX, y, w, Strings.T("volume"), ref vol, 0, 1, $"{vol * 100:0}%")) { s.Volume = vol; Changed(); }
        y += 44;
        if (ui.Button("testMeow", ui.R(ContentX, y, 150, 34), "▶ " + Strings.T("testMeow"))) _app.TestMeow();
        if (ui.Button("soundsFolder", ui.R(ContentX + 160, y, 240, 34), Strings.T("soundsFolder"))) _app.OpenSoundsFolder();
        y += 48;
        if (ui.Toggle("privacy", ContentX, y, w, Strings.T("privacy"), ref priv)) { s.Privacy = priv; Changed(); }
        ui.Label(ui.R(ContentX, y + 34, w, 40), Strings.T("privacyHint"), 12, Ui.Muted);
        y += 70;
        bool shy = s.PasswordShy;
        if (ui.Toggle("passwordShy", ContentX, y, w, Strings.T("passwordShy"), ref shy)) { s.PasswordShy = shy; Changed(); }
        ui.Label(ui.R(ContentX, y + 34, w + 40, 44), Strings.T("passwordShyHint"), 12, Ui.Muted);
        y += 82;
        ui.Label(ui.R(ContentX, y, w + 40, 44), "🔒 " + Strings.T("notKeylogger"), 12, Ui.Accent, bold: true);
        y += 54;
        bool roam = s.Roam, follow = s.RoamFollow;
        if (ui.Toggle("roam", ContentX, y, w, Strings.T("roam"), ref roam)) { s.Roam = roam; Changed(); }
        y += 40;
        if (ui.Toggle("roamFollow", ContentX, y, w, Strings.T("roamFollow"), ref follow)) { s.RoamFollow = follow; Changed(); }
    }

    private void DrawCareTab(Ui ui)
    {
        Title(ui, "care");
        var s = _app.Settings;
        float y = 66, w = 600;
        bool needs = s.Needs;
        if (ui.Toggle("needs", ContentX, y, w, Strings.T("needsOn"), ref needs)) { s.Needs = needs; Changed(); }
        y += 42;
        float pace = s.NeedsPace;
        if (ui.Slider("pace", ContentX, y, w, Strings.T("needsPace"), ref pace, 0.25f, 8f, $"×{pace:0.##}"))
        { s.NeedsPace = MathF.Round(pace * 4) / 4; Changed(); }
        y += 50;

        // How the cat is doing.
        string[] needKeys = ["need.food", "need.water", "need.litter", "need.love"];
        for (int i = 0; i < 4; i++)
        {
            float v = _app.Needs[(Core.Care.Need)i];
            float x = ContentX + i % 2 * 316;
            float ry = y + i / 2 * 36;
            ui.Label(ui.R(x, ry, 110, 28), Strings.T(needKeys[i]), 13);
            var bar = ui.R(x + 112, ry + 11, 180, 8);
            ui.Fill(bar, Ui.Border, 4);
            var full = Ui.Accent.Mix(new Core.Cat.RgbaColor(0.91f, 0.31f, 0.36f), Math.Clamp((v - 0.4f) / 0.5f, 0f, 1f));
            ui.Fill(Strings.Rtl ? new RectF(bar.Right - bar.W * v, bar.Y, bar.W * v, bar.H) : new RectF(bar.X, bar.Y, bar.W * v, bar.H), full, 4);
        }
        y += 86;

        // The bowls and the litter box.
        string[] kinds = ["item.food", "item.water", "item.litter", "item.rope", "item.scratcher"];
        for (int i = 0; i < kinds.Length; i++)
        {
            var kind = (Core.Care.ItemKind)i;
            var item = _app.Items.FirstOrDefault(it => it.Item.Kind == kind)?.Item;
            var row = ui.R(ContentX, y, w + 60, 46);
            ui.Fill(row, Ui.Panel, 12);
            ui.Label(ui.R(ContentX + 14, y + 7, 200, 32), Strings.T(kinds[i]), 13, Ui.Text, bold: true);
            if (item is null)
            {
                if (ui.Button("place." + i, ui.R(ContentX + 400, y + 6, 250, 34), Strings.T("placeItem"), primary: true)) { _app.PlaceItem(kind); _dirty = true; }
            }
            else
            {
                if (!Core.Care.CareItem.IsToy(kind))
                {
                    ui.Label(ui.R(ContentX + 216, y + 7, 170, 32), $"{item.Level * 100:0}%", 12, Ui.Muted);
                    if (ui.Button("refill." + i, ui.R(ContentX + 400, y + 6, 124, 34), Strings.T(kind == Core.Care.ItemKind.Litter ? "cleanLitter" : "refill")))
                    { _app.RefillItem(kind); _dirty = true; }
                }
                if (ui.Button("remove." + i, ui.R(ContentX + 530, y + 6, 120, 34), Strings.T("removeItem"))) { _app.RemoveItem(kind); _dirty = true; }
            }
            y += 54;
        }
        ui.Label(ui.R(ContentX, y + 4, w + 60, 80), Strings.T("careHint"), 12, Ui.Muted);
        _dirty = true; // live bars
    }

    private void DrawInteractTab(Ui ui)
    {
        Title(ui, "interact");
        var s = _app.Settings;
        float y = 64, w = 620;
        string name = s.PetName.Length > 0 ? s.PetName : Strings.T("yourCat");

        ui.Label(ui.R(ContentX, y, 200, 38), Strings.T("petName"), 13);
        string typed = s.PetName;
        ui.TextField("petName", ui.R(ContentX + 210, y, 240, 38), ref typed);
        if (typed != s.PetName) { s.PetName = typed.Length > 24 ? typed[..24] : typed; _app.SaveSettings(); }
        y += 52;

        // Microphone: its name, and sudden bangs.
        bool mic = s.Microphone;
        if (ui.Toggle("mic", ContentX, y, w, Strings.T("micOn"), ref mic)) { s.Microphone = mic; Changed(); }
        y += 40;
        if (s.Microphone)
        {
            int teaching = _app.TeachingCount;
            string status = _app.MicrophoneFailed ? Strings.T("micFailed")
                : teaching >= 0 ? string.Format(Strings.T("sayName"), name, teaching + 1, CatApp.NameExamples)
                : _app.HeardNameRecently ? "✓ " + string.Format(Strings.T("heardName"), name)
                : _app.Voice?.IsTrained == true ? "✓ " + string.Format(Strings.T("nameLearned"), name)
                : string.Format(Strings.T("nameNotLearned"), name);
            if (ui.Button("teach", ui.R(ContentX, y, 220, 36), teaching >= 0 ? Strings.T("cancel") : string.Format(Strings.T("teachName"), name), primary: teaching < 0))
            {
                if (teaching >= 0) _app.ForgetName(); else _app.TeachName();
            }
            ui.Label(ui.R(ContentX + 232, y, w - 232, 36), status, 12, _app.MicrophoneFailed ? Ui.Muted : Ui.Accent, bold: true);
            y += 44;
        }

        // Camera: hand gestures.
        bool cam = s.Camera;
        if (ui.Toggle("cam", ContentX, y, w, Strings.T("camOn"), ref cam)) { s.Camera = cam; Changed(); }
        y += 40;
        if (s.Camera)
        {
            string status = _app.CameraFailed ? Strings.T("camFailed") : _app.CameraOn ? "● " + Strings.T("camLive") : Strings.T("checking");
            ui.Label(ui.R(ContentX, y, 300, 28), status, 12, _app.CameraFailed ? Ui.Muted : Ui.Accent, bold: true);
            var bar = ui.R(ContentX + 310, y + 10, 200, 8);
            ui.Fill(bar, Ui.Border, 4);
            float m = Math.Clamp(_app.CameraMotion * 4f, 0f, 1f);
            ui.Fill(Strings.Rtl ? new RectF(bar.Right - bar.W * m, bar.Y, bar.W * m, bar.H) : new RectF(bar.X, bar.Y, bar.W * m, bar.H), Ui.Accent, 4);
            y += 32;
            ui.Label(ui.R(ContentX, y, w + 40, 48), Strings.T("camHint"), 12, Ui.Muted);
            y += 52;
        }

        // Fright.
        bool fear = s.Fear;
        if (ui.Toggle("fear", ContentX, y, w, Strings.T("fearOn"), ref fear)) { s.Fear = fear; Changed(); }
        y += 40;
        if (ui.Button("showFright", ui.R(ContentX, y, 260, 34), Strings.T("showFright"))) _app.ShowFright();
        y += 40;
        ui.Label(ui.R(ContentX, y, w + 40, 66), Strings.T("fearHint"), 12, Ui.Muted);
        y += 70;
        if (s.Fear)
        {
            float t = s.Timidity;
            if (ui.Slider("timid", ContentX, y, w, Strings.T("timidity"), ref t, 0.2f, 2.5f, $"×{t:0.0}")) { s.Timidity = MathF.Round(t * 10) / 10; Changed(); }
            y += 44;
        }
        ui.Label(ui.R(ContentX, y, w + 40, 70), Strings.T("sensesPrivacy"), 12, Ui.Muted);
        _dirty = true;
    }

    private void DrawShortcutsTab(Ui ui)
    {
        Title(ui, "shortcuts");
        var s = _app.Settings;
        float y = 74;
        void Row(string key, string id, Func<string> get, Action<string> set)
        {
            ui.Label(ui.R(ContentX, y, 260, 40), Strings.T(key), 14);
            string v = get();
            if (ui.HotkeyField(id, ui.R(ContentX + 280, y, 240, 40), ref v, Strings.T("hk.press")))
            {
                set(v);
                Changed();
            }
            y += 54;
        }
        Row("hk.lock", "hkLock", () => s.HotkeyLock, v => s.HotkeyLock = v);
        Row("hk.privacy", "hkPrivacy", () => s.HotkeyPrivacy, v => s.HotkeyPrivacy = v);
        Row("hk.toggle", "hkToggle", () => s.HotkeyToggle, v => s.HotkeyToggle = v);
    }

    private void DrawStatsTab(Ui ui)
    {
        Title(ui, "stats");
        var st = _app.Stats;
        (string key, string value)[] cards =
        [
            ("keys", $"{st.TodayKeys:N0}"), ("clicks", $"{st.TodayClicks:N0}"), ("wpm", $"{st.CurrentWpm}"),
            ("wpmAvg", $"{st.TodayAverageWpm}"), ("keysTotal", $"{st.TotalKeys:N0}"), ("clicksTotal", $"{st.TotalClicks:N0}"),
        ];
        for (int i = 0; i < cards.Length; i++)
        {
            var r = ui.R(ContentX + i % 3 * 220, 74 + i / 3 * 140, 208, 128);
            ui.Fill(r, Ui.Panel, 16);
            ui.Stroke(r, Ui.Border, 16);
            ui.Label(new RectF(r.X + 14, r.Y + 10, r.W - 28, 30), Strings.T(cards[i].key), 13, Ui.Muted);
            ui.Label(new RectF(r.X + 14, r.Y + 44, r.W - 28, 64), cards[i].value, 34, Ui.Accent, bold: true);
        }
        if (ui.Button("resetStats", ui.R(ContentX, 370, 180, 40), Strings.T("reset"))) st.Reset();
        _dirty = true; // live numbers
    }

    private void DrawGeneralTab(Ui ui)
    {
        Title(ui, "general");
        var s = _app.Settings;
        ui.Label(ui.R(ContentX, 64, 150, 36), Strings.T("language"), 14);
        int li = 0;
        foreach (var lang in Strings.Available)
        {
            var r = ui.R(ContentX + 156 + li % 4 * 122, 62 + li / 4 * 40, 116, 34);
            if (ui.Button("lang." + lang.Code, r, lang.Name, s.Language == lang.Code)) { s.Language = lang.Code; Changed(); }
            li++;
        }
        float gy = 40 * ((li + 3) / 4) - 52;

        bool auto = s.Autostart;
        if (ui.Toggle("autostart", ContentX, 130 + gy, 470, Strings.T("autostart"), ref auto))
        {
            s.Autostart = auto;
            Autostart.Apply(auto);
            Changed();
        }
        bool admin = IsUserAnAdmin();
        if (!admin && ui.Button("admin", ui.R(ContentX, 180 + gy, 260, 40), Strings.T("admin")))
        {
            s.RunAsAdmin = true;
            _app.SaveSettings();
            if (Autostart.RelaunchAsAdmin()) _app.Exit();
        }
        else if (admin) ui.Label(ui.R(ContentX, 180 + gy, 470, 40), "✓ " + Strings.T("admin"), 13, Ui.Accent, bold: true);
        ui.Label(ui.R(ContentX, 236 + gy, ContentW, 60), Strings.T("adminHint"), 12, Ui.Muted);
        DrawUpdates(ui, 292 + gy);
        ui.Label(ui.R(ContentX, 426 + gy, ContentW, 30), Strings.T("dataFolder"), 12, Ui.Muted, bold: true);
        ui.Label(ui.R(ContentX, 450 + gy, ContentW, 30), SettingsStore.DefaultDirectory, 12, Ui.Text);
        ui.Label(ui.R(ContentX, 484 + gy, ContentW, 56), Strings.T("about"), 12, Ui.Muted);
    }

    private void DrawUpdates(Ui ui, float y)
    {
        var s = _app.Settings;
        var up = _app.Updater;
        ui.Label(ui.R(ContentX, y, 300, 30), Strings.T("updates"), 14, Ui.Text, bold: true);
        ui.Label(ui.R(ContentX + 300, y, ContentW - 300, 30), string.Format(Strings.T("versionNow"), Updater.Current), 12, Ui.Muted,
                 align: Vortice.DirectWrite.TextAlignment.Trailing);
        bool auto = s.CheckUpdates;
        if (ui.Toggle("autoUpdate", ContentX, y + 34, 470, Strings.T("checkUpdates"), ref auto)) { s.CheckUpdates = auto; Changed(); }

        var state = up.State;
        if (state == UpdateState.Available)
        {
            if (ui.Button("installUpdate", ui.R(ContentX, y + 80, 200, 40), Strings.T("updateNow"), primary: true)) up.Download();
        }
        else if (ui.Button("checkNow", ui.R(ContentX, y + 80, 200, 40), Strings.T("checkNow")) && !up.Busy)
        {
            s.LastUpdateCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _app.SaveSettings();
            up.Check();
        }
        string status = state switch
        {
            UpdateState.Checking => Strings.T("checking"),
            UpdateState.UpToDate => "✓ " + Strings.T("upToDate"),
            UpdateState.Available => string.Format(Strings.T("updateAvailable"), up.Latest),
            UpdateState.Downloading or UpdateState.Ready => Strings.T("downloading"),
            UpdateState.Failed => Strings.T(up.InstallFailed ? "installFailed" : "updateFailed"),
            _ => "",
        };
        ui.Label(ui.R(ContentX + 216, y + 80, ContentW - 216, 40), status, 12, state == UpdateState.Failed ? Ui.Muted : Ui.Accent, bold: true);
        if (state == UpdateState.Failed)
        {
            if (ui.Button("openReleases", ui.R(ContentX, y + 126, 260, 36), Strings.T("openReleases")))
                Process.Start(new ProcessStartInfo(Updater.ReleasesPage) { UseShellExecute = true });
            if (up.Error is { Length: > 0 } err)
                ui.Label(ui.R(ContentX + 272, y + 126, ContentW - 272, 36), err.Length > 90 ? err[..90] + "…" : err, 11, Ui.Muted);
        }
        if (up.Busy) _dirty = true;
    }
}
