using System.Diagnostics;
using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Roam;
using MeowKey.Core.Settings;
using MeowKey.Core.Stats;
using MeowKey.Localization;
using MeowKey.Platform;
using MeowKey.Rendering;
using Vortice.Mathematics;
using static MeowKey.Platform.Win32;

namespace MeowKey.App;

/// <summary>
/// The running app: owns the window, renderer, rigs, mood, tray, hotkeys and settings, and runs
/// the frame loop. Renders every vsync while something moves quickly and drops to a low idle
/// cadence otherwise; renders nothing while hidden.
/// </summary>
internal sealed unsafe partial class CatApp : IInputSink, ICatWindowHost, IDisposable
{
    private const double IdleFps = 30, SleepFps = 20;
    private const int PerfHeightDip = 40;
    private const int HkLock = 1, HkPrivacy = 2, HkToggle = 3;

    private readonly string _settingsPath = Path.Combine(SettingsStore.DefaultDirectory, "settings.json");
    private readonly AppSettings _s;
    private readonly CatLibrary _library = new(Path.Combine(SettingsStore.DefaultDirectory, "cats"));
    private readonly TypingStats _stats = new(Path.Combine(SettingsStore.DefaultDirectory, "stats.json"));
    private readonly CatWindow _window;
    private readonly GpuContext _gpu;
    private readonly SceneRenderer _scene;
    private readonly CatRig _cat;
    private readonly DeskRig _desk;
    private readonly ActivityMachine _mood;
    private readonly RoamRig _roam;
    private readonly SoundPlayer _sound = new();
    private readonly Updater _updater = new();
    private UpdateState _lastUpdateState;
    private PerfOverlay? _perf;
    private Tray? _tray;
    private nint _trayIcon;
    private SettingsWindow? _settingsWindow;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastUpdate, _lastRender = double.NegativeInfinity, _lastStatsSave;
    private POINT _lastCursor;
    private RECT _lastBounds;
    private bool _fullRate = true;
    private bool _inputThisFrame;
    private bool _petHeld, _petRump, _shyPaws;
    private PasswordWatch? _passwords;

    /// <summary>You are typing into a password box: the cat covers its eyes and the keys stop showing.</summary>
    private bool Shy => _passwords?.IsPassword == true;

    /// <summary>Where a paw goes to cover an eye, relative to the head (the cat's left paw is on the screen's right).</summary>
    private static Vector2 EyeCover(Hand hand) => new(hand == Hand.Left ? 19f : -19f, 14f);

    /// <summary>Eyes shut behind its paws, a little bashful.</summary>
    private static ActivityOutput Bashful(ActivityOutput o) => o with
    {
        LidFloor = 1f, LidDirect = false, Happy = 0.35f, EarBack = 0.15f, HeadDroop = 3f, Paw = null,
        KneadBlend = 0f, StretchBlend = 0f, SleepBlend = 0f, Gaze = Vector2.Zero,
    };
    private bool _tailPetHeard;

    private readonly bool _forcePerf;

    /// <param name="forcePerf">Show the resource meter for this session only (--perf).</param>
    public CatApp(bool forcePerf = false)
    {
        _forcePerf = forcePerf;
        bool firstRun = !File.Exists(_settingsPath);
        _s = SettingsStore.Load(_settingsPath);
        if (firstRun && Autostart.InstallerLanguage() is { } lang) _s.Language = lang;
        if (!Strings.Exists(_s.Language)) _s.Language = Strings.DefaultLanguage;
        // An old elevated sign-in task becomes an ordinary Run entry.
        if (Autostart.RemoveOldElevatedTask()) Autostart.Apply(true);
        _s.Autostart = Autostart.IsEnabled(); // the installer may have turned it on
        Strings.Language = _s.Language;
        var look = _library.Resolve(_s.CatId);

        Core.Audio.CatSounds.CustomFolder = SoundsFolder;
        _window = new CatWindow(_s.Scale, ShowPerf ? PerfHeightDip : 0) { Host = this, Input = this };
        _window.Create(_s.PosX, _s.PosY);
        var (w, h) = _window.PixelSize();
        _gpu = GpuContext.Create(_window.Handle, w, h);
        _scene = new SceneRenderer(_gpu, look, _s.CurrentDeskTheme());
        if (ShowPerf) _perf = new PerfOverlay(_gpu);

        uint seed = (uint)Environment.TickCount;
        _cat = new CatRig(seed);
        _desk = new DeskRig(new SceneLayout(_s.LeftHanded), seed);
        _desk.Struck += hand => _cat.TypingBob(hand == Hand.Left ? 1f : -1f); // the cat's left is the screen's right
        _mood = new ActivityMachine(seed);
        _roam = new RoamRig(seed);

        RawInput.Register(_window.Handle);
        ApplySettings();
        CreateTray(look);
        InitCare();
        _window.SetVisible(!_s.Hidden);
        foreach (var item in _items) item.SetVisible(!_s.Hidden);
        _lastBounds = _window.Bounds();
    }

    public AppSettings Settings => _s;
    private bool ShowPerf => _s.ShowPerf || _forcePerf;
    public CatLibrary Library => _library;
    public Updater Updater => _updater;
    public TypingStats Stats => _stats;
    public string CurrentCatId => _s.CatId;
    public nint IconHandle => _trayIcon;

    // ======================================================================================
    // Settings
    // ======================================================================================

    /// <summary>Pushes every setting into the live objects. Cheap; safe to call often.</summary>
    public void ApplySettings()
    {
        Strings.Language = _s.Language;
        _mood.SleepyDelay = _s.SleepyDelay;
        _mood.AsleepDelay = _s.AsleepDelay;
        _desk.Privacy = _s.Privacy;
        _scene.Desk.KeyShape = _s.CurrentKeyShape();
        if (_s.PasswordShy) _passwords ??= new PasswordWatch();
        else if (_passwords is not null) { _passwords.Dispose(); _passwords = null; }
        _desk.ShowKeyPops = _s.KeyPops;
        if (_desk.Layout.LeftHanded != _s.LeftHanded) _desk.Layout = new SceneLayout(_s.LeftHanded);
        _sound.Enabled = _s.Sounds;
        _sound.SetVolume(_s.Volume);
        if (!_s.Sounds) _sound.Stop();
        _mood.MouseHand = _desk.Layout.MouseHand;
        _scene.Desk.ShowLabels = _s.KeyLabels;
        _window.SetTopMost(_s.TopMost);
        _window.SetOpacity(_s.Opacity);

        if (ShowPerf && _perf is null) _perf = new PerfOverlay(_gpu);
        if (!ShowPerf && _perf is not null) { _perf.Dispose(); _perf = null; }
        ApplyWindowScene();
        if (_careArt is not null && MathF.Abs(ItemPpu - _itemPpu) > 1e-3f)
        {
            _itemPpu = ItemPpu;
            RenderItems();
        }

        RegisterHotkeys();
        ApplySenses();
        _fullRate = true;
    }

    public void SaveSettings()
    {
        try { SettingsStore.Save(_settingsPath, _s); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void SetCat(string id)
    {
        _s.CatId = id;
        var look = _library.Resolve(id);
        _scene.Cat.SetAppearance(look);
        UpdateTrayIcon(look);
        SaveSettings();
        _fullRate = true;
    }

    /// <summary>Live preview while editing (not saved).</summary>
    public void PreviewCat(CatAppearance look)
    {
        _scene.Cat.SetAppearance(look);
        _fullRate = true;
    }

    public void SetDeskTheme(string id)
    {
        _s.DeskTheme = id;
        _scene.Desk.SetTheme(_s.CurrentDeskTheme());
        SaveSettings();
        _fullRate = true;
    }

    private void RegisterHotkeys()
    {
        UnregisterHotKey(_window.Handle, HkLock);
        UnregisterHotKey(_window.Handle, HkPrivacy);
        UnregisterHotKey(_window.Handle, HkToggle);
        Register(HkLock, _s.HotkeyLock);
        Register(HkPrivacy, _s.HotkeyPrivacy);
        Register(HkToggle, _s.HotkeyToggle);

        void Register(int id, string text)
        {
            if (Core.Settings.Hotkey.TryParse(text, out var hk))
                RegisterHotKey(_window.Handle, id, hk.Modifiers | MOD_NOREPEAT, hk.VirtualKey);
        }
    }

    private void CreateTray(CatAppearance look)
    {
        _trayIcon = IconFactory.CreateHIcon(look, GetSystemMetrics(49 /* SM_CXSMICON */) is > 0 and var s ? Math.Max(16, s * 2) : 32);
        _tray = new Tray(_window.Handle, _trayIcon, Strings.T("app"));
    }

    private void UpdateTrayIcon(CatAppearance look)
    {
        var old = _trayIcon;
        _trayIcon = IconFactory.CreateHIcon(look, 32);
        _tray?.Update(_trayIcon, Strings.T("app"));
        if (old != 0) DestroyIcon(old);
    }

    // ======================================================================================
    // Input (Raw Input)
    // ======================================================================================

    public void KeyDown(ushort scancode)
    {
        // Typing a password (or into a box not yet known not to be one): the cat doesn't press or
        // show the key, and nothing is counted.
        bool hide = _passwords?.HideKeys == true;
        _passwords?.Poke();
        _inputThisFrame = true;
        if (hide) { _fullRate = true; return; }
        if (_desk.OnKeyDown(scancode)) { _stats.CountKey(); _keysThisFrame++; _fullRate = true; }
    }

    private int _keysThisFrame, _clicksThisFrame;
    private Hand? _pawActionHand;

    public void KeyUp(ushort scancode) { _desk.OnKeyUp(scancode); _fullRate = true; }

    public void MouseMove(int dx, int dy)
    {
        _inputThisFrame = true;
        if (_window.IsInteracting) return; // carrying or petting the cat isn't "using the mouse"
        _desk.OnMouseMove(dx, dy);
        _fullRate = true;
    }

    public void MouseButton(Core.Desk.MouseButton button, bool down)
    {
        _inputThisFrame = true;
        if (_window.IsInteracting) return;
        if (down) _passwords?.Poke();
        if (down) { _stats.CountClick(); _clicksThisFrame++; }
        _desk.OnMouseButton(button, down);
        _fullRate = true;
    }

    public void Wheel(int delta) { _inputThisFrame = true; _desk.OnWheel(delta); _fullRate = true; }

    // ======================================================================================
    // Window host
    // ======================================================================================

    public HitPart HitTest(int screenX, int screenY)
    {
        if (_s.Locked) return HitPart.None;
        if (_roaming) return RoamHitTest(screenX, screenY);
        var b = _window.Bounds();
        float ppu = _window.PixelsPerUnit;
        var p = new Vector2(screenX - b.Left, screenY - b.Top - _window.ExtraHeightPx) / ppu;
        return _desk.Layout.HitTest(p);
    }

    public void PetChanged(bool held, bool rump)
    {
        _petHeld = held;
        _petRump = held && rump;
        _tailPetHeard = false;
        _fullRate = true;
    }

    /// <summary>
    /// Sounds that go with what the cat is doing: a yowl when badly frightened; stroked at the base
    /// of the tail, its own happy sound once per stroke and nothing else; otherwise the loop.
    /// </summary>
    private void UpdateSounds(double now, LoopSound loop)
    {
        if (_mood.TakeHiss()) _sound.Play("scared");
        if (_petRump && Petted)
        {
            if (!_tailPetHeard) _tailPetHeard = _sound.Play("tailpet") || !_sound.Enabled;
            loop = LoopSound.None;
        }
        _sound.Loop(loop);
    }

    public void DragChanged(bool dragging)
    {
        if (_roaming && !dragging) _roam.Release();
        _fullRate = true;
    }

    public void Moved()
    {
        if (_roaming) return;
        var b = _window.Bounds();
        _s.PosX = b.Left;
        _s.PosY = b.Top;
        SaveSettings();
    }

    public void Hotkey(int id)
    {
        switch (id)
        {
            case HkLock: _s.Locked = !_s.Locked; break;
            case HkPrivacy: _s.Privacy = !_s.Privacy; break;
            case HkToggle: ToggleVisible(); return;
        }
        ApplySettings();
        SaveSettings();
    }

    public void TrayEvent(uint mouseMessage)
    {
        if (mouseMessage is WM_RBUTTONUP or WM_CONTEXTMENU)
        {
            GetCursorPos(out var p);
            ShowMenu(p.X, p.Y);
        }
        else if (mouseMessage is WM_LBUTTONUP or 0x0203 /* WM_LBUTTONDBLCLK */)
        {
            // Clicking the tray icon brings the cat back and opens settings; it never hides the cat
            // (that's in the menu and on Ctrl+Alt+H), so a click meant for settings can't lose it.
            if (_s.Hidden) ToggleVisible();
            OpenSettings();
        }
        else if (mouseMessage == Tray.BalloonClicked && _updater.State == UpdateState.Available)
        {
            OpenSettings("general");
        }
    }

    public void TaskbarRecreated() => _tray?.Add();

    public void ToggleVisible()
    {
        _s.Hidden = !_s.Hidden;
        _window.SetVisible(!_s.Hidden);
        foreach (var w in _items) w.SetVisible(!_s.Hidden);
        SaveSettings();
        ApplySenses();
        _fullRate = true;
    }

    public void OpenSettings() => OpenSettings(null);

    private static string SoundsFolder => Path.Combine(SettingsStore.DefaultDirectory, "sounds");

    /// <summary>Plays a meow even if sounds are off, so the user can hear it.</summary>
    public void TestMeow()
    {
        _sound.Reload();
        bool was = _sound.Enabled;
        _sound.Enabled = true;
        _sound.Meow();
        _sound.Enabled = was;
    }

    /// <summary>
    /// Opens the user's sounds folder, with copies of the sounds in use to listen to. Putting a
    /// meow.wav, purr.wav or snore.wav there replaces that sound.
    /// </summary>
    public void OpenSoundsFolder()
    {
        try
        {
            Directory.CreateDirectory(SoundsFolder);
            string originals = Path.Combine(SoundsFolder, "built-in");
            Directory.CreateDirectory(originals);
            foreach (var name in Core.Audio.CatSounds.Names)
            {
                string path = Path.Combine(originals, name + ".wav");
                if (Core.Audio.CatSounds.BuiltIn(name) is { } wav) File.WriteAllBytes(path, wav);
                else File.Delete(path);
            }
            File.WriteAllLines(Path.Combine(SoundsFolder, "README.txt"),
            [
                "The \"built-in\" folder holds the sounds MeowKey comes with.",
                "To use your own, put a WAV file with one of these names in THIS folder (any rate, mono or stereo):",
                "  meow.wav     - meowing (when it wakes, asks for something, or hears its name)",
                "  purr.wav     - purring while petted (plays in a loop)",
                "  snore.wav    - snoring while asleep (plays in a loop)",
                "  scratch.wav  - claws on the scratching post (plays in a loop)",
                "  eat.wav      - eating from the bowl (plays in a loop)",
                "  drink.wav    - lapping water (plays in a loop)",
                "  play.wav     - happy chirps while playing with the rope",
                "  tailpet.wav  - stroked at the base of the tail",
                "  angry.wav    - cross about a dirty litter box",
                "  scared.wav   - frightened",
                "Every sound is brought to the same loudness, yours too.",
                "Delete your file to go back to the built-in sound. Changes apply when you open settings again.",
            ]);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SoundsFolder) { UseShellExecute = true });
            _sound.Reload();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }

    public void OpenSettings(string? tab)
    {
        _sound.Reload();
        if (_settingsWindow is { IsOpen: true })
        {
            if (tab is not null) _settingsWindow.ShowTab(tab);
            _settingsWindow.Focus();
            return;
        }
        _settingsWindow = new SettingsWindow(this);
        if (tab is not null) _settingsWindow.ShowTab(tab);
        _settingsWindow.Open();
    }

    public void Exit()
    {
        _settingsWindow?.Close();
        _window.Close();
    }

    // ======================================================================================
    // Frame loop
    // ======================================================================================

    public void Run()
    {
        while (!_window.IsClosed)
        {
            if (!PumpMessages()) return;
            _settingsWindow?.Tick();
            PollUpdates();

            if (!_window.IsVisible)
            {
                // Hidden: no rendering at all; sleep until a message arrives (keep stats ticking).
                _stats.Tick(_clock.Elapsed.TotalSeconds);
                MsgWaitForMultipleObjectsEx(0, null, _settingsWindow is { IsOpen: true } ? 16u : 1000u, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
                continue;
            }

            double now = _clock.Elapsed.TotalSeconds;
            double cadence = _mood.IsAsleep ? SleepFps : IdleFps;
            bool due = _fullRate || now - _lastRender >= 1.0 / cadence;
            if (!due)
            {
                uint ms = (uint)Math.Max(1, Math.Ceiling((1.0 / cadence - (now - _lastRender)) * 1000));
                if (_settingsWindow is { IsOpen: true }) ms = Math.Min(ms, 16u);
                MsgWaitForMultipleObjectsEx(0, null, ms, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
                continue;
            }

            nint wait = _gpu.FrameWaitHandle;
            if (wait != 0)
            {
                uint r = MsgWaitForMultipleObjectsEx(1, &wait, 100, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
                if (r == 1) continue;
            }

            RenderFrame();
        }
    }

    /// <summary>A daily look for a new version, a notification when one is found, and the hand-over to the installer.</summary>
    private void PollUpdates()
    {
        long unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (_s.CheckUpdates && _clock.Elapsed.TotalSeconds > 20 && unix - _s.LastUpdateCheck > 24 * 3600 && !_updater.Busy)
        {
            _s.LastUpdateCheck = unix;
            SaveSettings();
            _updater.Check();
        }
        var state = _updater.State;
        if (state == _lastUpdateState) return;
        _lastUpdateState = state;
        _settingsWindow?.Refresh();
        if (state == UpdateState.Available && _updater.Latest is { } v)
            _tray?.Notify(Strings.T("app"), string.Format(Strings.T("updateAvailable"), v));
        else if (state == UpdateState.Ready)
        {
            SaveSettings();
            _stats.Save();
            if (_updater.Install()) Exit();
        }
    }

    private static bool PumpMessages()
    {
        MSG msg;
        while (PeekMessageW(&msg, 0, 0, 0, PM_REMOVE))
        {
            if (msg.message == WM_QUIT) return false;
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
        return true;
    }

    private void RenderFrame()
    {
        long t0 = Stopwatch.GetTimestamp();

        if (_window.SizeChanged)
        {
            var (w, h) = _window.PixelSize();
            _gpu.Resize(w, h);
            _window.SizeChanged = false;
        }

        double now = _clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(now - _lastUpdate, 0.25);
        _lastUpdate = now;

        var layout = _desk.Layout;
        float ppu = _window.PixelsPerUnit;
        GetCursorPos(out var cursor);
        bool cursorMoved = cursor.X != _lastCursor.X || cursor.Y != _lastCursor.Y;
        _lastCursor = cursor;
        UpdateCare(dt, now);
        UpdateSenses(now);
        if (_roaming)
        {
            RenderRoamFrame(t0, now, dt, cursor, cursorMoved);
            return;
        }
        var bounds = _window.Bounds();
        var origin = new Vector2(bounds.Left, bounds.Top + _window.ExtraHeightPx);
        var cursorScene = (new Vector2(cursor.X, cursor.Y) - origin) / ppu;

        // Click-through wherever there is no cat/desk under the pointer (or always when locked).
        _window.SetClickThrough(_s.Locked || layout.HitTest(cursorScene) == HitPart.None);

        // Being carried: the head lags behind the window's motion.
        var moved = new Vector2(bounds.Left - _lastBounds.Left, bounds.Top - _lastBounds.Top);
        bool windowMoved = moved != Vector2.Zero && bounds.Width == _lastBounds.Width;
        if (windowMoved && dt > 0) _cat.Nudge(moved / ppu / dt);
        _lastBounds = bounds;

        // The mini mouse mirrors where the real pointer is on the (virtual) screen.
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        if (vw > 0 && vh > 0)
            _desk.Pointer = new Vector2((cursor.X - vx) / (float)vw * 2f - 1f, (cursor.Y - vy) / (float)vh * 2f - 1f);

        // Mood: what the cat perceives this frame.
        _mood.MouseHand = layout.MouseHand;
        _mood.Update(dt, new Senses
        {
            Input = _inputThisFrame,
            PetHeld = Petted,
            KeysPressed = _keysThisFrame,
            Clicks = _clicksThisFrame,
            Cursor = cursorScene - layout.HeadCenter,
        });
        _inputThisFrame = false;
        _keysThisFrame = _clicksThisFrame = 0;
        if (_mood.TakeMeow()) _sound.Meow();
        UpdateSounds(now, _mood.IsPurring ? LoopSound.Purr : _mood.IsSnoring ? LoopSound.Snore : LoopSound.None);
        var mood = Shy ? Bashful(_mood.Output) : _mood.Output;
        _cat.Apply(mood);
        _desk.SleepBlend = mood.SleepBlend;
        _desk.KneadBlend = mood.KneadBlend;
        _desk.StretchBlend = mood.StretchBlend;

        // A password is being typed: both paws over its eyes.
        if (Shy)
        {
            var face = _scene.Cat.MouthMotion(_cat.Pose);
            _desk.SetPawAction(Hand.Left, layout.HeadCenter + EyeCover(Hand.Left) + face, 1f, true);
            _desk.SetPawAction(Hand.Right, layout.HeadCenter + EyeCover(Hand.Right) + face, 1f, true);
            _pawActionHand = null;
            _shyPaws = true;
        }
        else if (_shyPaws)
        {
            _desk.ClearPawAction(Hand.Left);
            _desk.ClearPawAction(Hand.Right);
            _shyPaws = false;
        }
        // Behaviours borrow a free paw (grooming, swatting); typing or the mouse take it back.
        else if (mood.Paw is { } paw && (paw.Hand == _pawActionHand || _desk.IsPawFree(paw.Hand)))
        {
            if (_pawActionHand is { } prev && prev != paw.Hand) _desk.ClearPawAction(prev);
            // Aimed where the face is now, so a paw raised to be licked meets the tongue.
            var target = layout.HeadCenter + paw.Target + (paw.InFront ? _scene.Cat.MouthMotion(_cat.Pose) : Vector2.Zero);
            _desk.SetPawAction(paw.Hand, target, paw.Lift, paw.InFront);
            _pawActionHand = paw.Hand;
        }
        else if (_pawActionHand is { } h)
        {
            _desk.ClearPawAction(h);
            _pawActionHand = null;
        }

        _desk.Update(dt);
        var dp = _desk.Pose;
        // Hiding its eyes it sits up straight rather than leaning after its paws.
        if (Shy) _cat.SetBodyInfluence(0f, Vector2.Zero);
        else _cat.SetBodyInfluence(_desk.BodyLeanHint, _desk.BodyShiftHint);
        _cat.Update(dt, cursorScene - layout.HeadCenter, dp.Attention - layout.HeadCenter, dp.AttentionWeight);
        _stats.Tick(now);

        _fullRate = cursorMoved || windowMoved || _cat.NeedsFullRate || _desk.IsAnimating || _window.IsInteracting
                    || _scene.Desk.IsAnimated;

        var ctx = _gpu.Ctx;
        var world = Matrix3x2.CreateScale(ppu) * Matrix3x2.CreateTranslation(0, _window.ExtraHeightPx);
        _scene.Prepare(layout, world);
        ctx.BeginDraw();
        ClearTarget();
        _scene.Draw(_cat.Pose, _desk, layout, world, (float)now, _cat.Particles);
        DrawWish(layout.HeadCenter, 1f, world);
        _perf?.Draw(_window.Dpi / 96f, _gpu.Width, _window.ExtraHeightPx);

        double workMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        _gpu.EndDrawAndPresent();
        _lastRender = _clock.Elapsed.TotalSeconds;
        _perf?.FrameDone(workMs);

        if (now - _lastStatsSave > 30) { _stats.Save(); _lastStatsSave = now; }
    }

    private void ClearTarget()
    {
        var ctx = _gpu.Ctx;
        ctx.Transform = Matrix3x2.Identity;
        if (_s.GreenScreen)
        {
            var g = RgbaColor.FromHex(_s.GreenColor);
            ctx.Clear(new Color4(g.R, g.G, g.B, 1f));
        }
        else
        {
            ctx.Clear(new Color4(0, 0, 0, 0));
        }
    }

    public void Dispose()
    {
        _stats.Save();
        _settingsWindow?.Close();
        _sound.Dispose();
        _passwords?.Dispose();
        _tray?.Dispose();
        if (_trayIcon != 0) DestroyIcon(_trayIcon);
        _perf?.Dispose();
        DisposeCare();
        DisposeSenses();
        _scene.Dispose();
        _gpu.Dispose();
    }
}
