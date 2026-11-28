using System.Globalization;
using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Care;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Numerics;
using MeowKey.Core.Roam;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Box = MeowKey.Core.Roam.Box;

namespace MeowKey.Rendering;

/// <summary>
/// A scripted tour of everything the cat does, rendered frame by frame (1920×1080, 30 fps) as raw
/// BGRA to standard output, with a list of sound cues (time, sound, play/start/stop) written to
/// cues.txt in the given folder. Encode with ffmpeg; the sounds are mixed in from the cue list.
/// </summary>
internal static class DemoVideo
{
    private const int W = 1920, H = 1080, Fps = 30;
    private const float Sub = 1f / 120;
    private const float FloorY = 1024f;

    private static GpuContext _gpu = null!;
    private static ID2D1DeviceContext _ctx = null!;
    private static ID2D1SolidColorBrush _brush = null!;
    private static IDWriteFactory _dw = null!;
    private static IDWriteTextFormat _title = null!, _subtitle = null!, _small = null!, _hero = null!;
    private static Stream _out = null!;
    private static readonly List<string> Cues = new();
    private static readonly HashSet<string> Looping = new();
    private static float _clock;

    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        _gpu = GpuContext.CreateOffscreen(W, H);
        _ctx = _gpu.Ctx;
        _brush = _ctx.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        _dw = DWrite.DWriteCreateFactory<IDWriteFactory>();
        _hero = Format(118f, FontWeight.Bold);
        _title = Format(58f, FontWeight.Bold);
        _subtitle = Format(32f, FontWeight.Normal);
        _small = Format(20f, FontWeight.SemiBold);
        _out = Console.OpenStandardOutput();

        using var scene = new SceneRenderer(_gpu, CatAppearance.Default, DeskTheme.Charcoal);
        using var cr = new CatRenderer(_gpu, CatAppearance.Default);
        using var art = new CareArt(_gpu);

        Intro(scene);
        Typing(scene);
        Pointer(scene);
        Petting(scene);
        Grooming(scene);
        Napping(scene);
        Moods(scene);
        Roaming(cr);
        Riding(cr);
        TailStroke(cr);
        Feeding(cr, art);
        Litter(cr, art);
        Asking(cr, art);
        Toys(cr, art);
        Looks();
        Senses(scene);
        Outro(scene);

        foreach (var name in Looping.ToList()) Stop(name);
        File.WriteAllLines(Path.Combine(dir, "cues.txt"), Cues);
        _out.Flush();
        return 0;
    }

    // ==========================================================================================
    // Frames, captions and sound cues
    // ==========================================================================================

    private static IDWriteTextFormat Format(float size, FontWeight weight)
    {
        var f = _dw.CreateTextFormat("Segoe UI", null, weight, FontStyle.Normal, FontStretch.Normal, size, "en-us");
        f.TextAlignment = TextAlignment.Center;
        f.ParagraphAlignment = ParagraphAlignment.Center;
        return f;
    }

    private static RoundedRectangle RR(Rect r, float rx, float ry) =>
        new(new System.Drawing.RectangleF(r.Left, r.Top, r.Width, r.Height), rx, ry);

    private static ID2D1SolidColorBrush B(RgbaColor c, float a = 1f)
    {
        _brush.Color = new Color4(c.R, c.G, c.B, c.A * a);
        return _brush;
    }

    private static readonly RgbaColor Paper = RgbaColor.FromHex("#F3F1EC"), Ink = RgbaColor.FromHex("#2B2A33");
    private static readonly RgbaColor Accent = RgbaColor.FromHex("#F08A4B"), Muted = RgbaColor.FromHex("#6B6A75");

    private static void Play(string name) => Cues.Add(string.Create(CultureInfo.InvariantCulture, $"{_clock:0.000} {name} play"));

    private static void Loop(string name, bool on)
    {
        if (on && Looping.Add(name)) Cues.Add(string.Create(CultureInfo.InvariantCulture, $"{_clock:0.000} {name} start"));
        else if (!on && Looping.Remove(name)) Cues.Add(string.Create(CultureInfo.InvariantCulture, $"{_clock:0.000} {name} stop"));
    }

    private static void Stop(string name) => Loop(name, false);

    /// <summary>Runs a scene: the simulation in small steps, a frame every 1/30 s with a fade at either end.</summary>
    private static void Shoot(float seconds, Action<float, float> step, Action<float> draw, string title, string subtitle, bool top = true)
    {
        float t = 0f, nextFrame = 0f;
        while (t < seconds)
        {
            step(t, Sub);
            t += Sub;
            if (t < nextFrame) continue;
            nextFrame += 1f / Fps;
            _clock += 1f / Fps;
            _ctx.BeginDraw();
            _ctx.Transform = Matrix3x2.Identity;
            _ctx.Clear(new Color4(Paper.R, Paper.G, Paper.B, 1f));
            draw(t);
            _ctx.Transform = Matrix3x2.Identity;
            float captionIn = Math.Clamp((t - 0.25f) / 0.5f, 0f, 1f);
            if (title.Length > 0) Caption(title, subtitle, captionIn, top);
            float fade = MathF.Min(Math.Clamp(t / 0.35f, 0f, 1f), Math.Clamp((seconds - t) / 0.35f, 0f, 1f));
            if (fade < 1f) _ctx.FillRectangle(new Rect(0, 0, W, H), B(Paper, 1f - fade));
            _gpu.EndDrawAndPresent();
            var px = _gpu.ReadPixels(out int stride);
            for (int y = 0; y < H; y++) _out.Write(px, y * stride, W * 4);
        }
    }

    private static void Caption(string title, string subtitle, float a, bool top)
    {
        if (a <= 0f) return;
        float y = top ? 44f : H - 210f;
        float rise = (1f - a) * 16f;
        using var tl = _dw.CreateTextLayout(title, _title, 1700, 100);
        using var sl = _dw.CreateTextLayout(subtitle, _subtitle, 1700, 60);
        float w = MathF.Max(tl.Metrics.Width, sl.Metrics.Width) + 90f;
        var pill = new Rect((W - w) / 2f, y + rise, w, 150f);
        _ctx.FillRoundedRectangle(RR(new Rect(pill.Left + 3, pill.Top + 5, pill.Width, pill.Height), 28, 28), B(new RgbaColor(0, 0, 0), 0.06f * a));
        _ctx.FillRoundedRectangle(RR(pill, 28, 28), B(new RgbaColor(1, 1, 1), 0.94f * a));
        _ctx.FillRoundedRectangle(RR(new Rect(pill.Left + 26, pill.Top + 18, 8, 8), 4, 4), B(Accent, a));
        _ctx.DrawText(title, _title, new Rect(0, y + rise + 8, W, 80), B(Ink, a));
        _ctx.DrawText(subtitle, _subtitle, new Rect(0, y + rise + 88, W, 48), B(Muted, a));
    }

    private static void Arrow(Vector2 p, bool pressed = false)
    {
        _ctx.Transform = Matrix3x2.CreateScale(1.6f) * Matrix3x2.CreateTranslation(p);
        var path = new PathData().MoveTo(new(0, 0)).LineTo(new(0, 17)).LineTo(new(4.2f, 13.2f)).LineTo(new(7f, 19.5f))
            .LineTo(new(9.6f, 18.4f)).LineTo(new(6.9f, 12.3f)).LineTo(new(12.2f, 12.3f)).Close();
        using var g = D2DPath.ToGeometry(_gpu.Factory, path);
        if (pressed) _ctx.FillEllipse(new Ellipse(new Vector2(0, 0), 11, 11), B(Accent, 0.35f));
        _ctx.FillGeometry(g, B(new RgbaColor(1, 1, 1)));
        _ctx.DrawGeometry(g, B(new RgbaColor(0.1f, 0.1f, 0.12f)), 1.1f);
        _ctx.Transform = Matrix3x2.Identity;
    }

    // ==========================================================================================
    // At the desk
    // ==========================================================================================

    private const float DeskScale = 3.15f;
    private static readonly Vector2 DeskAt = new((W - SceneLayout.Width * DeskScale) / 2f, 215f);
    private static Matrix3x2 DeskWorld => Matrix3x2.CreateScale(DeskScale) * Matrix3x2.CreateTranslation(DeskAt);

    private sealed class DeskSim
    {
        public readonly SceneLayout L = new();
        public readonly CatRig Cat = new(7);
        public readonly DeskRig Desk;
        public readonly ActivityMachine Mood = new(11) { SleepyDelay = 1000f, AsleepDelay = 2000f };
        public Vector2? Cursor;
        public bool Pet;
        public int Keys, Clicks;
        private Hand? _action;
        private readonly Dictionary<char, ushort> _codes = new();
        private readonly List<(float t, Action a)> _events = new();
        private int _next;
        public float Time;

        public DeskSim()
        {
            Desk = new DeskRig(L, 7);
            Desk.Struck += h => Cat.TypingBob(h == Hand.Left ? 1f : -1f);
            Mood.MouseHand = L.MouseHand;
            string top = "qwertyuiop", mid = "asdfghjkl", low = "zxcvbnm";
            for (int i = 0; i < top.Length; i++) _codes[top[i]] = (ushort)(0x10 + i);
            for (int i = 0; i < mid.Length; i++) _codes[mid[i]] = (ushort)(0x1E + i);
            for (int i = 0; i < low.Length; i++) _codes[low[i]] = (ushort)(0x2C + i);
            _codes[' '] = 0x39;
        }

        public void Type(float start, string text, float rate, uint seed)
        {
            var rng = new Rng(seed);
            float t = start;
            foreach (char ch in text)
            {
                ushort code = _codes[ch];
                _events.Add((t, () => { Desk.OnKeyDown(code); Keys++; }));
                _events.Add((t + 0.07f, () => Desk.OnKeyUp(code)));
                t += (0.6f + 0.8f * rng.NextFloat()) / rate;
            }
            _events.Sort((a, b) => a.t.CompareTo(b.t));
        }

        public void At(float t, Action a)
        {
            _events.Add((t, a));
            _events.Sort((x, y) => x.t.CompareTo(y.t));
        }

        public void Step(float dt, CatRenderer cr)
        {
            Time += dt;
            while (_next < _events.Count && _events[_next].t <= Time) _events[_next++].a();
            Mood.Update(dt, new Senses
            {
                Input = Keys > 0 || Clicks > 0, PetHeld = Pet, KeysPressed = Keys, Clicks = Clicks,
                Cursor = Cursor is { } c ? c - L.HeadCenter : null,
            });
            Keys = Clicks = 0;
            var m = Mood.Output;
            Cat.Apply(m);
            Desk.SleepBlend = m.SleepBlend;
            Desk.KneadBlend = m.KneadBlend;
            Desk.StretchBlend = m.StretchBlend;
            if (m.Paw is { } paw && (paw.Hand == _action || Desk.IsPawFree(paw.Hand)))
            {
                if (_action is { } prev && prev != paw.Hand) Desk.ClearPawAction(prev);
                Desk.SetPawAction(paw.Hand, L.HeadCenter + paw.Target + (paw.InFront ? cr.MouthMotion(Cat.Pose) : Vector2.Zero), paw.Lift, paw.InFront);
                _action = paw.Hand;
            }
            else if (_action is { } h)
            {
                Desk.ClearPawAction(h);
                _action = null;
            }
            Desk.Update(dt);
            Cat.SetBodyInfluence(Desk.BodyLeanHint, Desk.BodyShiftHint);
            var look = (Cursor ?? L.HeadCenter + new Vector2(0, 420)) - L.HeadCenter;
            Cat.Update(dt, look, Desk.Pose.Attention - L.HeadCenter, Desk.Pose.AttentionWeight);
        }

        public void Draw(SceneRenderer scene)
        {
            _ctx.Transform = Matrix3x2.Identity;
            _ctx.FillEllipse(new Ellipse(DeskAt + new Vector2(SceneLayout.Width * DeskScale / 2f, 250f * DeskScale), 520, 60), B(new RgbaColor(0, 0, 0), 0.05f));
            scene.Draw(Cat.Pose, Desk, L, DeskWorld, Time, Cat.Particles);
        }

        public static Vector2 Screen(Vector2 scenePoint) => Vector2.Transform(scenePoint, DeskWorld);
    }

    private static DeskSim NewDesk(SceneRenderer scene, float warmup = 1f)
    {
        var d = new DeskSim();
        scene.Prepare(d.L, DeskWorld);
        for (float t = 0; t < warmup; t += Sub) d.Step(Sub, scene.Cat);
        d.Time = 0f;
        return d;
    }

    private static void Intro(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        Shoot(4.5f, (t, dt) =>
        {
            d.Cursor = d.L.HeadCenter + new Vector2(120f * MathF.Sin(t * 1.3f), 60f + 40f * MathF.Sin(t * 0.9f));
            d.Step(dt, scene.Cat);
        }, t =>
        {
            d.Draw(scene);
            float a = Math.Clamp((t - 0.3f) / 0.6f, 0f, 1f);
            _ctx.Transform = Matrix3x2.Identity;
            _ctx.DrawText("MeowKey", _hero, new Rect(0, 18, W, 130), B(Ink, a));
            _ctx.DrawText("A little cat that lives on your desktop", _subtitle, new Rect(0, 152, W, 46), B(Muted, a));
        }, "", "");
    }

    private static void Typing(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.Type(0.4f, "the quick brown fox jumps over", 8.5f, 1);
        d.Type(4.9f, "hello kitty", 6f, 2);
        Vector2 pointer = new(0.3f, 0.2f);
        Shoot(7.5f, (t, dt) =>
        {
            if (t is > 3.4f and < 4.7f)
            {
                var p = new Vector2(0.3f + 0.45f * MathF.Sin(t * 3.1f), 0.15f + 0.3f * MathF.Sin(t * 2.3f + 1f));
                var delta = (p - pointer) * 900f;
                d.Desk.OnMouseMove((int)delta.X, (int)delta.Y);
                pointer = p;
            }
            if (t is > 3.9f and < 3.92f) d.Desk.OnMouseButton(MouseButton.Left, true);
            if (t is > 4.05f and < 4.07f) d.Desk.OnMouseButton(MouseButton.Left, false);
            d.Desk.Pointer = pointer;
            d.Step(dt, scene.Cat);
        }, _ => d.Draw(scene), "Types along with you", "The right paw on the right key, and the other paw on your mouse");
    }

    private static void Pointer(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.Mood.CanBeScared = false;
        Vector2 Path(float t)
        {
            var head = d.L.HeadCenter;
            if (t < 3.2f) return head + new Vector2(150f * MathF.Cos(t * 1.9f), -20f + 110f * MathF.Sin(t * 1.9f));
            return head + new Vector2(44f + 22f * MathF.Sin(t * 19f), 26f + 10f * MathF.Cos(t * 15f));
        }
        Shoot(6.5f, (t, dt) =>
        {
            d.Cursor = Path(t);
            d.Step(dt, scene.Cat);
        }, t =>
        {
            d.Draw(scene);
            Arrow(DeskSim.Screen(Path(t)));
        }, "Watches your pointer", "…and swats at it when it wiggles too close");
    }

    private static void Petting(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        Vector2 Hand(float t) => d.L.HeadCenter + new Vector2(14f * MathF.Sin(t * 2.2f), -46f + 4f * MathF.Sin(t * 4.4f));
        Shoot(7f, (t, dt) =>
        {
            d.Cursor = Hand(t);
            d.Pet = t is > 0.6f and < 6.4f;
            d.Step(dt, scene.Cat);
            Loop("purr", d.Mood.IsPurring);
        }, t =>
        {
            d.Draw(scene);
            Arrow(DeskSim.Screen(Hand(t)), d.Pet);
        }, "Loves being petted", "Hold the mouse on its head: it purrs, kneads and closes its eyes");
        Stop("purr");
    }

    private static void Grooming(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.Mood.Groom();
        Shoot(8.8f, (_, dt) => d.Step(dt, scene.Cat), _ => d.Draw(scene),
            "Keeps itself clean", "Licks its paw, washes its face, grooms its fur");
    }

    private static void Napping(SceneRenderer scene)
    {
        var d = NewDesk(scene, 0.2f);
        d.Mood.SleepyDelay = 0.6f;
        d.Mood.AsleepDelay = 2.2f;
        d.At(10.4f, () => d.Keys++);
        float sim = 0f;
        Shoot(10.8f, (t, dt) =>
        {
            // The long wait for the first snore goes by three times faster.
            int n = sim is > 2.6f and < 8.0f ? 3 : 1;
            for (int i = 0; i < n; i++)
            {
                d.Step(dt, scene.Cat);
                sim += dt;
            }
            Loop("snore", d.Mood.IsSnoring);
        }, _ => d.Draw(scene), "Naps when you take a break", "Yawns, dozes off and snores, then stretches when it wakes up");
        Stop("snore");
    }

    private static void Moods(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.Mood.CanBeScared = true;
        d.Type(0.3f, "typing really fast now quick quick", 15f, 3);
        for (int i = 0; i < 9; i++) d.At(3.6f + i * 0.14f, () => d.Clicks++);
        d.At(6.2f, () => { d.Mood.Scare(1f, 0f, force: true); });
        Shoot(9.5f, (t, dt) =>
        {
            d.Step(dt, scene.Cat);
            if (d.Mood.TakeHiss()) Play("scared");
        }, _ => d.Draw(scene), "Has moods", "Excited when you type fast, cross at frantic clicking, startled by a sudden bang");
    }

    // ==========================================================================================
    // On the desktop
    // ==========================================================================================

    /// <summary>Pixels per cat unit on the desktop: wider for the roaming shots, closer for the care ones.</summary>
    private static float Unit = 1.4f;

    private sealed record Win(nint Id, string Title, RgbaColor Tint)
    {
        public Box Box;
    }

    private static readonly RgbaColor SkyTop = RgbaColor.FromHex("#C9D8F2"), SkyBottom = RgbaColor.FromHex("#F4E3EC");

    private static void Desktop(IEnumerable<Win> windows, string clock = "10:24")
    {
        _ctx.Transform = Matrix3x2.Identity;
        for (int i = 0; i < 54; i++)
        {
            float y0 = i * H / 54f;
            _ctx.FillRectangle(new Rect(0, y0, W, H / 54f + 1f), B(SkyTop.Mix(SkyBottom, i / 53f)));
        }
        _ctx.FillEllipse(new Ellipse(new Vector2(1500, 260), 420, 420), B(new RgbaColor(1, 1, 1), 0.16f));
        _ctx.FillEllipse(new Ellipse(new Vector2(330, 820), 520, 380), B(new RgbaColor(1, 1, 1), 0.12f));
        foreach (var w in windows)
        {
            var b = w.Box;
            var r = new Rect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top);
            _ctx.FillRoundedRectangle(RR(new Rect(r.Left + 4, r.Top + 10, r.Width, r.Height), 12, 12), B(new RgbaColor(0, 0, 0), 0.08f));
            _ctx.FillRoundedRectangle(RR(r, 12, 12), B(new RgbaColor(1, 1, 1)));
            _ctx.FillRoundedRectangle(RR(new Rect(r.Left, r.Top, r.Width, 44), 12, 12), B(w.Tint.Mix(new RgbaColor(1, 1, 1), 0.55f)));
            _ctx.FillRectangle(new Rect(r.Left, r.Top + 30, r.Width, 14), B(w.Tint.Mix(new RgbaColor(1, 1, 1), 0.55f)));
            _ctx.DrawText(w.Title, _small, new Rect(r.Left + 20, r.Top + 2, 300, 40), B(Ink, 0.85f));
            for (int k = 0; k < 3; k++)
                _ctx.FillEllipse(new Ellipse(new Vector2(r.Right - 26 - 24 * k, r.Top + 22), 6, 6), B(Ink, 0.25f));
            for (float ly = r.Top + 70; ly < r.Bottom - 24; ly += 30)
                _ctx.FillRoundedRectangle(RR(new Rect(r.Left + 28, ly, (r.Width - 56) * (0.45f + 0.5f * MathF.Abs(MathF.Sin(ly * 0.37f))), 10), 5, 5), B(Ink, 0.08f));
        }
        _ctx.FillRectangle(new Rect(0, FloorY, W, H - FloorY), B(RgbaColor.FromHex("#202431"), 0.92f));
        for (int k = -3; k <= 3; k++)
            _ctx.FillRoundedRectangle(RR(new Rect(W / 2f + k * 58 - 20, FloorY + 8, 40, 40), 9, 9), B(new RgbaColor(1, 1, 1), k == 0 ? 0.35f : 0.16f));
        _ctx.DrawText(clock, _small, new Rect(W - 140, FloorY, 120, H - FloorY), B(new RgbaColor(1, 1, 1), 0.85f));
    }

    private sealed class RoamSim
    {
        public readonly RoamRig Rig = new(3);
        public readonly CatRig Cat = new(7);
        public readonly RoamPaws Paws = new();
        public readonly ActivityMachine Mood = new(5) { SleepyDelay = 1000f, AsleepDelay = 2000f };
        public List<Ledge> Ledges = new();
        public Vector2? Cursor;
        public bool Pet;
        public RoamAct Act;
        public float Time;

        public void Begin(List<Ledge> ledges, Vector2 feet)
        {
            Ledges = ledges;
            Rig.PlaceSitting(feet, Unit, ledges);
        }

        public void Step(float dt, RoamSenses s, CatRenderer cr, Func<ActivityOutput, ActivityOutput>? face = null, bool usePaw = true)
        {
            Time += dt;
            var head = Rig.Feet + RoamFigure.HeadCenter(Rig.Pose) * Unit;
            Mood.Update(dt, new Senses { PetHeld = Pet, Cursor = Cursor is { } c ? (c - head) / Unit : null });
            var m = Mood.Output with { KneadBlend = 0f, StretchBlend = 0f };
            if (face is not null) m = face(m);
            s.FaceViewer |= m.Paw is not null && usePaw;
            s.Lick = m.LickBody > 0.5f;
            Cat.Apply(m);
            Rig.Update(dt, Unit, s);
            var rp = Rig.Pose;
            var paw = usePaw ? m.Paw : null;
            if (paw is { InFront: true } raised)
            {
                var drawn = Cat.Pose;
                drawn.BodyLean *= 0.4f;
                drawn.BodyShift = Vector2.Zero;
                paw = raised with { Target = raised.Target + cr.MouthMotion(drawn) };
            }
            Paws.Update(dt, paw, rp.State == RoamState.Sit && rp.Front > 0.9f);
            (Cat.TailLift, Cat.TailCurlBias) = RoamFigure.Tail(rp);
            Cat.SetBodyInfluence(0f, Vector2.Zero);
            var look = Cursor ?? head + new Vector2(Rig.Facing * 300f, 0f);
            Cat.Update(dt, (look - head) / Unit, new Vector2(Rig.Facing * 300f, 0f), rp.Front < 0.5f ? 0.85f : 0f);
        }

        public Matrix3x2 World => Matrix3x2.CreateScale(Unit) * Matrix3x2.CreateTranslation(Rig.Feet);

        public void Draw(CatRenderer cr) => cr.DrawRoam(Cat.Pose, Rig.Pose, World, Cat.Particles, Paws);
    }

    private static List<Ledge> LedgesFor(IEnumerable<Win> windows)
    {
        var list = new List<Ledge> { new(0, W, FloorY, 0) };
        foreach (var w in windows) list.Add(new Ledge(w.Box.Left + 10, w.Box.Right - 10, w.Box.Top, w.Id));
        return list;
    }

    private static void Roaming(CatRenderer cr)
    {
        Unit = 1.4f;
        var notes = new Win(1, "Notes", RgbaColor.FromHex("#F6C177")) { Box = new Box(120, 700, 620, FloorY - 30) };
        var music = new Win(2, "Music", RgbaColor.FromHex("#9CCFD8")) { Box = new Box(960, 790, 1460, FloorY - 20) };
        var photos = new Win(3, "Photos", RgbaColor.FromHex("#C4A7E7")) { Box = new Box(1240, 575, 1760, 770) };
        Win[] wins = [notes, music, photos];
        var sim = new RoamSim();
        sim.Begin(LedgesFor(wins), new Vector2(760, FloorY));
        Vector2? Cursor(float t) => t switch
        {
            < 0.8f => null,
            < 5.2f => new Vector2(1130, 750),
            < 9.6f => new Vector2(1560, 535),
            < 13.2f => new Vector2(420, 990),
            _ => null,
        };
        Shoot(14f, (t, dt) =>
        {
            var c = Cursor(t);
            sim.Cursor = c;
            sim.Step(dt, new RoamSenses { Cursor = c, CursorMoved = c is not null, Follow = true }, cr);
        }, t =>
        {
            Desktop(wins);
            sim.Draw(cr);
            if (Cursor(t) is { } c) Arrow(c);
        }, "Roams your desktop", "Walks along your windows and the taskbar, and jumps between them");
    }

    private static void Riding(CatRenderer cr)
    {
        Unit = 1.4f;
        var notes = new Win(1, "Notes", RgbaColor.FromHex("#F6C177")) { Box = new Box(260, 560, 900, FloorY - 60) };
        Win[] wins = [notes];
        var sim = new RoamSim();
        sim.Begin(LedgesFor(wins), new Vector2(560, notes.Box.Top));
        Vector2 grab = default;
        bool held = false;
        Shoot(9.5f, (t, dt) =>
        {
            if (t is > 1.0f and < 3.8f)
            {
                // Dragging the window by its title bar: the cat rides along on top.
                var to = new Vector2(260 + 520 * Smooth((t - 1f) / 2.8f), 560 - 210 * MathF.Sin(MathF.PI * Smooth((t - 1f) / 2.8f)));
                var delta = to - new Vector2(notes.Box.Left, notes.Box.Top);
                notes.Box = new Box(to.X, to.Y, to.X + 640, to.Y + (FloorY - 60 - 560));
                sim.Rig.Carry(notes.Id, delta);
                sim.Rig.SetLedges(LedgesFor(wins));
            }
            if (t is > 4.6f and < 6.6f)
            {
                // Picked up by the scruff and carried, then tossed.
                if (!held) { held = true; grab = sim.Rig.Feet; }
                float u = (t - 4.6f) / 2f;
                var p = grab + new Vector2(-380f * u, -260f * MathF.Sin(MathF.PI * Math.Min(1f, u * 1.4f)));
                sim.Rig.Hold(p, dt);
            }
            else if (held && t >= 6.6f)
            {
                held = false;
                sim.Rig.Release();
            }
            sim.Step(dt, new RoamSenses(), cr);
        }, t =>
        {
            Desktop(wins);
            sim.Draw(cr);
            if (t is > 1.0f and < 3.8f) Arrow(new Vector2(notes.Box.Left + 120, notes.Box.Top + 20), true);
            if (t is > 4.6f and < 6.6f) Arrow(sim.Rig.Feet + new Vector2(0, -250 * Unit), true);
        }, "Hitches a ride", "Drag a window and it rides along, or pick it up and toss it");
    }

    private static void TailStroke(CatRenderer cr)
    {
        Unit = 2.2f;
        var sim = new RoamSim();
        sim.Begin(LedgesFor([]), new Vector2(880, FloorY));
        // Walk a step so it stands side-on, then the hand strokes the base of its tail.
        bool played = false;
        Shoot(6.5f, (t, dt) =>
        {
            var s = new RoamSenses();
            if (t < 1.4f) s.Goal = new Vector2(1000, FloorY);
            sim.Pet = t > 1.9f;
            s.RumpPet = sim.Pet;
            s.Petted = sim.Pet;
            sim.Step(dt, s, cr, m => sim.Pet ? m with { TailBase = -0.95f, TailCurl = -0.1f, TailSway = 0.4f, Happy = 1f, LidFloor = 1f } : m);
            if (sim.Pet && !played) { played = true; Play("tailpet"); }
        }, t =>
        {
            Desktop([]);
            sim.Draw(cr);
            if (t > 1.6f)
            {
                var rump = sim.Rig.Feet + new Vector2(-sim.Rig.Facing * (58f + 10f * MathF.Sin(t * 3f)), -104f) * Unit;
                Arrow(rump, sim.Pet);
            }
        }, "Loves a scratch at the base of its tail", "Up go its rear and tail, just like a real cat");
    }

    // ==========================================================================================
    // Care
    // ==========================================================================================

    private sealed class Item
    {
        public ItemKind Kind;
        public Vector2 At;
        public float Level = 1f;
        public int Pee, Poop;
        public float Shake, Play;
        public bool Hidden;
    }

    private static void DrawItem(CareArt art, Item it)
    {
        if (it.Hidden) return;
        var rock = Matrix3x2.Identity;
        if (it.Shake > 0f)
        {
            float u = it.Shake * 1.7f % 1f;
            float hit = u > 0.85f ? MathF.Sin(MathF.PI * (u - 0.85f) / 0.15f) : 0f;
            rock = Matrix3x2.CreateRotation(-0.09f * hit) * Matrix3x2.CreateTranslation(2.5f * hit, 0f);
        }
        art.DrawItem(it.Kind, it.Level, rock * Matrix3x2.CreateScale(Unit) * Matrix3x2.CreateTranslation(it.At), false, it.Play, it.Pee, it.Poop);
    }

    /// <summary>Walks to a spot beside an item and does its thing there; returns whether it has arrived.</summary>
    private static bool Errand(RoamSim sim, Item it, float offset, RoamAct act, ref RoamSenses s)
    {
        float side = it.At.X >= sim.Rig.Feet.X ? 1f : -1f;
        var spot = new Vector2(it.At.X - side * offset * Unit, it.At.Y);
        bool there = sim.Act != RoamAct.None || sim.Rig.IsAt(spot, 10f);
        s.Goal = there && sim.Act != RoamAct.None ? null : spot;
        s.GoalNear = 5f;
        if (there)
        {
            sim.Act = act;
            s.Act = act;
            s.FaceX = it.At.X;
        }
        return there;
    }

    private static ActivityOutput EatFace(RoamSim sim, ActivityOutput o, float t, bool drink)
    {
        float down = Math.Clamp((sim.Rig.Pose.Dip - 0.7f) / 0.3f, 0f, 1f);
        return drink
            ? o with { Tongue = down * (0.35f + 0.65f * MathF.Max(0f, MathF.Sin(t * 22f))), MouthOpen = 0.18f * down, LidFloor = 0.6f, Paw = null }
            : o with { MouthOpen = down * (0.1f + 0.16f * MathF.Max(0f, MathF.Sin(t * 8f))), LidFloor = 0.5f, TiltBias = 0.06f * MathF.Sin(t * 2.6f), Paw = null };
    }

    private static void Feeding(CatRenderer cr, CareArt art)
    {
        Unit = 2.0f;
        var food = new Item { Kind = ItemKind.Food, At = new Vector2(980, FloorY) };
        var water = new Item { Kind = ItemKind.Water, At = new Vector2(1440, FloorY) };
        var sim = new RoamSim();
        sim.Begin(LedgesFor([]), new Vector2(520, FloorY));
        float actTime = 0f;
        int phase = 0;
        Shoot(17f, (t, dt) =>
        {
            var s = new RoamSenses();
            Func<ActivityOutput, ActivityOutput>? face = null;
            if (phase == 0 && t > 0.6f)
            {
                if (Errand(sim, food, 72f, RoamAct.Eat, ref s))
                {
                    actTime += dt;
                    face = o => EatFace(sim, o, sim.Time, false);
                    Loop("eat", sim.Rig.Pose.Dip > 0.7f);
                    if (actTime > 4.6f) { phase = 1; actTime = 0f; sim.Act = RoamAct.None; food.Level = 0.66f; Stop("eat"); }
                }
            }
            else if (phase == 1)
            {
                if (Errand(sim, water, 72f, RoamAct.Drink, ref s))
                {
                    actTime += dt;
                    face = o => EatFace(sim, o, sim.Time, true);
                    Loop("drink", sim.Rig.Pose.Dip > 0.7f);
                    if (actTime > 3.6f) { phase = 2; sim.Act = RoamAct.None; water.Level = 0.75f; Stop("drink"); }
                }
            }
            sim.Step(dt, s, cr, face, usePaw: false);
        }, _ =>
        {
            Desktop([]);
            DrawItem(art, food);
            DrawItem(art, water);
            sim.Draw(cr);
            if (sim.Act is RoamAct.Eat or RoamAct.Drink && sim.Rig.Pose.Dip > 0.02f)
            {
                var bowl = sim.Act == RoamAct.Eat ? food : water;
                art.DrawBowlFront(bowl.Kind, Matrix3x2.CreateScale(Unit) * Matrix3x2.CreateTranslation(bowl.At));
            }
        }, "Comes to eat and drink", "Put its bowls anywhere on the screen and it walks over when it's hungry");
        Stop("eat");
        Stop("drink");
    }

    private static void Litter(CatRenderer cr, CareArt art)
    {
        Unit = 2.0f;
        var box = new Item { Kind = ItemKind.Litter, At = new Vector2(1100, FloorY) };
        var sim = new RoamSim();
        sim.Begin(LedgesFor([]), new Vector2(720, FloorY));
        float actTime = 0f, stink = 0f;
        bool done = false;
        var grains = new List<(Vector2 at, Vector2 v, float age)>();
        var rng = new Rng(9);
        Shoot(11.5f, (t, dt) =>
        {
            var s = new RoamSenses();
            Func<ActivityOutput, ActivityOutput>? face = null;
            PawRequest? dig = null;
            if (!done && t > 0.5f && Errand(sim, box, 0f, RoamAct.Litter, ref s))
            {
                actTime += dt;
                bool digging = actTime > 5f;
                s.Strain = !digging;
                if (digging)
                {
                    stink = 1f;
                    bool left = actTime * 3.2f % 1f < 0.5f;
                    float u = actTime * 6.4f % 1f, sd = left ? 1f : -1f;
                    dig = new PawRequest(left ? Hand.Left : Hand.Right, new Vector2(sd * (12f + 12f * u), 112f + 26f * u), 0.6f, false);
                    if (rng.Chance(dt * 22f))
                    {
                        float side = rng.Chance(0.5f) ? -1f : 1f;
                        grains.Add((new Vector2(side * (14f + 14f * rng.NextFloat()), -30f), new Vector2(side * (40f + 60f * rng.NextFloat()), -120f - 90f * rng.NextFloat()), 0f));
                    }
                }
                var d = dig;
                face = o => digging
                    ? o with { Paw = d, LidFloor = 0.3f, EarBack = 0.1f, Gaze = new Vector2(0f, 120f), TailBase = 0.1f, TailSway = 1.6f }
                    : o with { LidFloor = 0.8f, EarBack = 0.45f, HeadDroop = 5f, TailBase = -0.95f, TailCurl = 0.05f, TailSway = 0.25f, Gaze = new Vector2(0f, 40f), Paw = null };
                if (actTime > 8f) { done = true; sim.Act = RoamAct.None; box.Poop = 1; box.Level = 0.6f; }
            }
            stink = MathF.Max(0f, stink - dt * 0.25f);
            for (int i = grains.Count - 1; i >= 0; i--)
            {
                var g = grains[i];
                g = (g.at + g.v * dt, g.v + new Vector2(0f, 420f * dt), g.age + dt);
                if (g.age > 0.9f || g.at.Y > 0f) grains.RemoveAt(i);
                else grains[i] = g;
            }
            sim.Step(dt, s, cr, face);
        }, t =>
        {
            Desktop([]);
            DrawItem(art, box);
            sim.Draw(cr);
            if (sim.Rig.Pose.Litter > 0.3f) art.DrawLitterFront(sim.World);
            if (grains.Count > 0) art.DrawGrains(grains.Select(g => (g.at, Math.Clamp(1f - g.age / 0.9f, 0f, 1f))), sim.World);
            if (stink > 0f) art.DrawStink(new Vector2(-70f, -40f), t, Math.Clamp(stink, 0f, 1f), sim.World);
        }, "Uses the litter box", "…and digs to cover it up afterwards");
    }

    private static void Asking(CatRenderer cr, CareArt art)
    {
        Unit = 2.0f;
        var food = new Item { Kind = ItemKind.Food, At = new Vector2(1160, FloorY), Level = 0f };
        var sim = new RoamSim();
        sim.Begin(LedgesFor([]), new Vector2(760, FloorY));
        float actTime = 0f;
        int cue = 0;
        Shoot(7f, (t, dt) =>
        {
            var s = new RoamSenses();
            Func<ActivityOutput, ActivityOutput>? face = null;
            if (Errand(sim, food, 70f, RoamAct.Demand, ref s))
            {
                actTime += dt;
                food.Shake = actTime + 0.01f;
                float at = actTime;
                face = o => o with { EarPerk = 0.8f, DilationBoost = 0.5f, Gaze = new Vector2(70f, 90f), MouthOpen = at is > 0.5f and < 1.3f or > 3.6f and < 4.4f ? 0.5f : 0f, Paw = null };
                if (cue == 0 && actTime > 0.5f || cue == 1 && actTime > 3.6f) { cue++; Play("meow"); }
            }
            sim.Step(dt, s, cr, face, usePaw: false);
        }, _ =>
        {
            Desktop([]);
            DrawItem(art, food);
            sim.Draw(cr);
            var rp = sim.Rig.Pose;
            art.DrawWish(Need.Food, RoamFigure.HeadCenter(rp) + new Vector2((rp.Face >= 0f ? 1f : -1f) * 62f, -64f), 1f, sim.World);
        }, "Tells you when a bowl is empty", "It paws at the bowl until it rattles, and meows for more");

        var box = new Item { Kind = ItemKind.Litter, At = new Vector2(1300, FloorY), Level = 0.1f, Pee = 2, Poop = 2 };
        var cross = new RoamSim();
        cross.Begin(LedgesFor([]), new Vector2(880, FloorY));
        actTime = 0f;
        cue = 0;
        Shoot(6f, (t, dt) =>
        {
            var s = new RoamSenses();
            Func<ActivityOutput, ActivityOutput>? face = null;
            if (t > 0.4f && Errand(cross, box, 95f, RoamAct.Angry, ref s))
            {
                actTime += dt;
                float at = actTime;
                face = o => o with
                {
                    EarBack = 1f, EarPerk = 0f, LidFloor = 0.4f, Happy = 0f, DilationBoost = 0.6f, TailSway = 3.2f, TailSpeed = 5f,
                    TailPuff = 0.3f, MouthOpen = at < 1.2f || at is > 3f and < 4f ? 0.35f : 0f, Gaze = new Vector2(70f, 80f), Paw = null,
                };
                if (cue == 0 && actTime > 0.05f || cue == 1 && actTime > 3f) { cue++; Play("angry"); }
            }
            cross.Step(dt, s, cr, face, usePaw: false);
        }, _ =>
        {
            Desktop([]);
            DrawItem(art, box);
            cross.Draw(cr);
            var rp = cross.Rig.Pose;
            art.DrawWish(Need.Litter, RoamFigure.HeadCenter(rp) + new Vector2((rp.Face >= 0f ? 1f : -1f) * 62f, -64f), 1f, cross.World);
        }, "…and when the litter box needs cleaning", "Ears back, tail lashing, and a grumble");
    }

    private static void Toys(CatRenderer cr, CareArt art)
    {
        Unit = 1.8f;
        var rope = new Item { Kind = ItemKind.Rope, At = new Vector2(860, FloorY) };
        var post = new Item { Kind = ItemKind.Scratcher, At = new Vector2(1320, FloorY) };
        var sim = new RoamSim();
        sim.Begin(LedgesFor([]), new Vector2(420, FloorY));
        float actTime = 0f;
        int phase = 0;
        bool chirped = false;
        Shoot(20f, (t, dt) =>
        {
            var s = new RoamSenses();
            Func<ActivityOutput, ActivityOutput>? face = null;
            bool usePaw = false;
            if (phase == 0 && t > 0.4f)
            {
                if (Errand(sim, rope, 85f, RoamAct.Play, ref s))
                {
                    actTime += dt;
                    bool lie = actTime > 3.2f && actTime < 8.2f;
                    s.PlayLie = lie;
                    if (lie && !rope.Hidden && sim.Rig.Pose.Roll > 0.35f) rope.Hidden = true;
                    if (!lie && rope.Hidden && sim.Rig.Pose.Roll < 0.45f) rope.Hidden = false;
                    if (!rope.Hidden) rope.Play = actTime + 0.01f;
                    float at = sim.Time;
                    if (sim.Rig.Pose.Roll > 0.3f)
                        face = o => o with { DilationBoost = 1f, EarPerk = 0.6f, EarBack = 0.3f, MouthOpen = 0.2f, TailSway = 2.6f, TailSpeed = 4f, Paw = null };
                    else
                    {
                        usePaw = true;
                        float side = 1f;
                        face = o =>
                        {
                            float swipe = MathF.Sin(at * 7f);
                            return o with
                            {
                                Paw = new PawRequest(Hand.Left, new Vector2(side * (62f + 8f * swipe), 146f - 46f * MathF.Max(0f, swipe)), 0.8f, true),
                                DilationBoost = 1f, EarPerk = 1f, TailSway = 2.5f, TailSpeed = 3.5f, Gaze = new Vector2(side * 60f, 120f),
                            };
                        };
                    }
                    if (actTime > 9f) { phase = 1; actTime = 0f; sim.Act = RoamAct.None; rope.Play = 0f; rope.Hidden = false; }
                }
            }
            else if (phase == 1)
            {
                if (Errand(sim, post, 52f, RoamAct.Scratch, ref s))
                {
                    actTime += dt;
                    face = o => o with { LidFloor = 0.45f, Happy = 0.3f, TailSway = 1.4f, Paw = null };
                    Loop("scratch", sim.Rig.Pose.Scratch > 0.6f);
                }
            }
            sim.Step(dt, s, cr, face, usePaw);
            if (!chirped && sim.Act == RoamAct.Play) chirped = true;
        }, t =>
        {
            Desktop([]);
            DrawItem(art, rope);
            DrawItem(art, post);
            sim.Draw(cr);
            if (rope.Hidden)
            {
                var f = RoamFigure.Side(sim.Rig.Pose, 1f);
                float sx = (sim.Rig.Pose.Face >= 0f ? 1f : -1f) * RoamFigure.SideScale, sy = RoamFigure.SideScale;
                art.DrawRopeHeld(new Vector2(f.FrontNear.Paw.X * sx, f.FrontNear.Paw.Y * sy), new Vector2(f.HindNear.Paw.X * sx, f.HindNear.Paw.Y * sy), t, sim.World);
            }
        }, "Plays and scratches", "Wrestles the hemp rope on its back, then sharpens its claws on the post");
        Stop("scratch");
    }

    // ==========================================================================================
    // Looks, senses, the end
    // ==========================================================================================

    private static void Looks()
    {
        var looks = new List<CatAppearance>();
        foreach (var id in new[] { "british", "siamese", "bengal", "persian", "mainecoon", "sphynx" })
            looks.Add(Breeds.ById(id).Look);
        var rng = new Rng(21);
        looks.Add(CatRandomizer.Create(rng));
        looks.Add(CatRandomizer.Create(rng));
        var renderers = looks.Select(l => new CatRenderer(_gpu, l)).ToList();
        var rigs = looks.Select((_, i) => new CatRig((uint)(30 + i))).ToList();
        try
        {
            Shoot(6.5f, (t, dt) =>
            {
                for (int i = 0; i < rigs.Count; i++)
                {
                    var head = new Vector2(240 + (i % 4) * 480, 560 + (i / 4) * 390);
                    var look = new Vector2(960 + 500 * MathF.Sin(t * 0.9f), 650) - head;
                    rigs[i].Update(dt, look / 0.8f, Vector2.Zero, 0f);
                }
            }, _ =>
            {
                for (int i = 0; i < rigs.Count; i++)
                {
                    var feet = new Vector2(240 + (i % 4) * 480, 620 + (i / 4) * 390);
                    _ctx.Transform = Matrix3x2.Identity;
                    _ctx.FillEllipse(new Ellipse(feet + new Vector2(0, 4), 90, 12), B(new RgbaColor(0, 0, 0), 0.06f));
                    renderers[i].DrawRoam(rigs[i].Pose, new RoamPose { Front = 1f, Face = 1f }, Matrix3x2.CreateScale(1.2f) * Matrix3x2.CreateTranslation(feet), null);
                }
            }, "Make it yours", "Breeds, coats, colours and accessories, or made from a photo of your own pet");
        }
        finally
        {
            foreach (var r in renderers) r.Dispose();
        }
    }

    private static void Senses(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.At(0.6f, () => d.Mood.HearName());
        d.At(3.9f, () => d.Mood.SeeWave());
        Shoot(6.5f, (_, dt) =>
        {
            d.Step(dt, scene.Cat);
            if (d.Mood.TakeMeow()) Play("meow");
        }, _ => d.Draw(scene), "Knows its name", "Optional microphone and webcam: it answers to its name and waves back");
    }

    private static void Outro(SceneRenderer scene)
    {
        var d = NewDesk(scene);
        d.At(1.0f, () => d.Mood.HearName());
        Shoot(6f, (t, dt) =>
        {
            d.Cursor = d.L.HeadCenter + new Vector2(80f * MathF.Sin(t * 1.1f), 80f);
            d.Step(dt, scene.Cat);
            if (d.Mood.TakeMeow()) Play("meow");
        }, t =>
        {
            d.Draw(scene);
            float a = Math.Clamp((t - 0.3f) / 0.6f, 0f, 1f);
            _ctx.Transform = Matrix3x2.Identity;
            _ctx.DrawText("MeowKey", _hero, new Rect(0, 8, W, 130), B(Ink, a));
            _ctx.DrawText("Free and open source  ·  Windows 10 & 11", _subtitle, new Rect(0, 136, W, 44), B(Muted, a));
            _ctx.DrawText("github.com/millad221/MeowKey", _title, new Rect(0, 184, W, 72), B(Accent, a));
        }, "", "");
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
