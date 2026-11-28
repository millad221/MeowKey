using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Imaging;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>
/// Renders scripted scenes to PNG files without a window — used to review the art and
/// for documentation screenshots.
/// </summary>
internal static class Snapshot
{
    private const float Scale = 2f;

    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        int w = (int)(SceneLayout.Width * Scale), h = (int)(SceneLayout.Height * Scale);
        using var gpu = GpuContext.CreateOffscreen(w, h);
        using var scene = new SceneRenderer(gpu, CatAppearance.Default, DeskTheme.Charcoal);

        void Shot(string name, Action<CatRig, DeskRig> script, float seconds, bool light = false,
                  SceneLayout? layout = null, Vector2? cursorScene = null)
        {
            var L = layout ?? new SceneLayout();
            var cat = new CatRig(7);
            var desk = new DeskRig(L, 7);
            script(cat, desk);
            int steps = (int)(seconds * 120);
            for (int i = 0; i < steps; i++)
            {
                desk.Update(1f / 120);
                var cursor = (cursorScene ?? L.HeadCenter + new Vector2(0, 400)) - L.HeadCenter;
                var dp = desk.Pose;
                cat.SetBodyInfluence(desk.BodyLeanHint, desk.BodyShiftHint);
                cat.Update(1f / 120, cursor, dp.Attention - L.HeadCenter, dp.AttentionWeight);
            }

            var ctx = gpu.Ctx;
            ctx.BeginDraw();
            ctx.Transform = Matrix3x2.Identity;
            ctx.Clear(light ? new Color4(0.93f, 0.94f, 0.96f, 1f) : new Color4(0, 0, 0, 0));
            scene.Draw(cat.Pose, desk, L, Matrix3x2.CreateScale(Scale), 1.3f);
            gpu.EndDrawAndPresent();
            var px = gpu.ReadPixels(out int stride);
            using var fs = File.Create(Path.Combine(dir, name + ".png"));
            PngWriter.Write(fs, w, h, px, stride);
        }

        Shot("10-idle", (_, _) => { }, 1.0f, light: true);
        Shot("11-typing-left", (_, d) => { d.OnKeyDown(0x10); }, 0.05f, light: true);   // Q, mid-press
        Shot("12-typing-both", (_, d) => { d.OnKeyDown(0x12); d.OnKeyDown(0x18); }, 0.12f, light: true); // E + O
        Shot("13-mouse", (_, d) => { d.OnMouseMove(120, -40); d.OnMouseButton(MouseButton.Left, true); }, 0.3f, light: true);
        Shot("14-look-away", (_, _) => { }, 1.0f, light: true, cursorScene: new Vector2(-400, -200));
        Shot("15-mouse-left-side", (_, d) => { d.OnMouseMove(-60, 30); }, 0.3f, light: true, layout: new SceneLayout(leftHanded: true));
        Shot("16-transparent", (_, d) => { d.OnKeyDown(0x24); }, 0.2f);

        static ActivityOutput Mood(Func<ActivityOutput, ActivityOutput> f) => f(ActivityOutput.Calm);
        var L0 = new SceneLayout();
        Shot("30-yawn", (c, _) => c.Apply(Mood(o => o with { MouthOpen = 1f, LidFloor = 1f, LidDirect = true, HeadLift = 3.5f, EarBack = 0.4f })), 0.6f, light: true);
        Shot("31-groom-lick", (c, d) =>
        {
            c.Apply(Mood(o => o with { Tongue = 1f, MouthOpen = 0.3f, LidFloor = 0.6f, TiltBias = 0.1f }));
            d.SetPawAction(Hand.Left, L0.HeadCenter + new Vector2(4, 52), 1f, true);
        }, 0.8f, light: true);
        Shot("32-groom-wash", (c, d) =>
        {
            c.Apply(Mood(o => o with { LidFloor = 0.85f, TiltBias = 0.2f, EarBack = 0.3f }));
            d.SetPawAction(Hand.Left, L0.HeadCenter + new Vector2(36, 2), 1f, true);
        }, 0.8f, light: true);
        Shot("33-snore", (c, d) =>
        {
            c.Apply(Mood(o => o with { LidFloor = 1f, HeadDroop = 20f, SleepBlend = 1f, Snore = 1f, TailBase = 0.55f, TailCurl = 0.18f, BreathRate = 0.55f }));
            d.SleepBlend = 1f;
        }, 5.2f, light: true);
        Shot("34-annoyed", (c, _) => c.Apply(Mood(o => o with { EarBack = 1f, LidFloor = 0.35f, TailSway = 3f, TailSpeed = 5f })), 0.8f, light: true);
        Shot("35-knead", (c, d) => { c.Apply(Mood(o => o with { Happy = 1f, LidFloor = 1f, TiltBias = 0.12f })); d.KneadBlend = 1f; }, 1.15f, light: true);
        Shot("36-swat", (c, d) =>
        {
            c.Apply(Mood(o => o with { DilationBoost = 1f, EarPerk = 1f }));
            d.SetPawAction(Hand.Left, L0.HeadCenter + new Vector2(40, 10), 1.3f, true);
        }, 0.35f, light: true, cursorScene: L0.HeadCenter + new Vector2(45, 8));
        Shot("38-fear", (c, _) => c.Apply(Mood(o => o with { Fear = 1f, FearSide = 1f, EarBack = 1f, TailPuff = 1f, DilationBoost = 1f, MouthOpen = 0.5f, HeadDroop = 4f, TailBase = -0.6f, TailSway = 3f, TailSpeed = 4f })), 0.8f, light: true);
        Shot("39-called", (c, _) => c.Apply(Mood(o => o with { Called = true, Gaze = Vector2.Zero, EarPerk = 1f, Happy = 1f, LidFloor = 1f, TiltBias = 0.2f, TailBase = -0.5f, TailCurl = -0.3f })), 0.8f, light: true);
        Shot("40-wave", (c, d) =>
        {
            c.Apply(Mood(o => o with { Gaze = Vector2.Zero, EarPerk = 1f, Happy = 0.6f, TiltBias = 0.1f }));
            d.SetPawAction(Hand.Left, L0.HeadCenter + new Vector2(70, -22), 1.5f, true);
        }, 0.6f, light: true);
        Shot("37-startle", (c, _) => c.Apply(Mood(o => o with { EarBack = 1f, DilationBoost = 1f, HeadLift = 5f, TailPuff = 0.6f })), 0.4f, light: true);

        Sheet(dir, "20-breeds", Breeds.All.Select(b => b.Look).ToList(), 4);
        Sheet(dir, "21-coats", Breeds.Coats.Select(c => CatAppearance.Default with { Coat = c.kind, Secondary = RgbaColor.FromHex("#2E2A2B"),
            White = RgbaColor.FromHex("#FFFDF8"), Fur = c.kind is CoatKind.Tuxedo or CoatKind.Smoke ? RgbaColor.FromHex("#2E2A2B") : CatAppearance.Default.Fur,
            PatternColor = c.kind == CoatKind.Smoke ? RgbaColor.FromHex("#D5D2CF") : c.kind == CoatKind.Point ? RgbaColor.FromHex("#5B4233") : CatAppearance.Default.PatternColor }).ToList(), 5);
        var acc = new List<CatAppearance>();
        foreach (var item in Enum.GetValues<HeadAccessory>().Skip(1))
            acc.Add(CatAppearance.Default with { Head = item, Neck = (NeckAccessory)(1 + (int)item % 4), Face = (FaceAccessory)((int)item % 4) });
        Sheet(dir, "22-accessories", acc, 4);
        var black = CatAppearance.Default with { Coat = CoatKind.Solid, Fur = RgbaColor.FromHex("#1F1F24"), Belly = RgbaColor.FromHex("#1F1F24"), Iris = RgbaColor.FromHex("#E8B53C"), Nose = RgbaColor.FromHex("#3C3C44"), InnerEar = RgbaColor.FromHex("#4A3F48"), Outline = RgbaColor.FromHex("#101014"), PawPad = RgbaColor.FromHex("#3C3C44") };
        Sheet(dir, "24-black", new List<CatAppearance> { black, Breeds.ById("british").Look, Breeds.ById("siamese").Look }, 3);
        var rng = new MeowKey.Core.Numerics.Rng(11);
        Sheet(dir, "23-random", Enumerable.Range(0, 12).Select(_ => CatRandomizer.Create(rng)).ToList(), 4);
        return 0;
    }

    /// <summary>Scripted typing session (two paws, mouse + one paw, rest) as a looping APNG.</summary>
    public static int Animate(string dir)
    {
        Directory.CreateDirectory(dir);
        const float scale = 1.5f, seconds = 7f, sub = 1f / 120;
        const int fps = 25;
        int w = (int)(SceneLayout.Width * scale), h = (int)(SceneLayout.Height * scale);
        using var gpu = GpuContext.CreateOffscreen(w, h);
        using var scene = new SceneRenderer(gpu, CatAppearance.Default, DeskTheme.Charcoal);
        var L = new SceneLayout();
        var cat = new CatRig(7);
        var desk = new DeskRig(L, 7);
        desk.Struck += hand => cat.TypingBob(hand == Hand.Left ? 1f : -1f);

        var codes = new Dictionary<char, ushort>();
        string top = "qwertyuiop", mid = "asdfghjkl", low = "zxcvbnm";
        for (int i = 0; i < top.Length; i++) codes[top[i]] = (ushort)(0x10 + i);
        for (int i = 0; i < mid.Length; i++) codes[mid[i]] = (ushort)(0x1E + i);
        for (int i = 0; i < low.Length; i++) codes[low[i]] = (ushort)(0x2C + i);
        codes[' '] = 0x39;

        var events = new List<(float t, Action a)>();
        void TypeText(float start, string text, float rate, int seed)
        {
            var rng = new MeowKey.Core.Numerics.Rng((uint)seed);
            float t = start;
            foreach (char ch in text)
            {
                ushort code = codes[ch];
                events.Add((t, () => desk.OnKeyDown(code)));
                events.Add((t + 0.07f, () => desk.OnKeyUp(code)));
                t += (0.6f + 0.8f * rng.NextFloat()) / rate;
            }
        }
        TypeText(0.3f, "the quick brown fox jumps", 9f, 1);
        bool mouseOn(float t) => t is > 3.0f and < 3.8f || t is > 4.6f and < 4.9f || t is > 5.5f and < 5.7f;
        events.Add((3.4f, () => desk.OnMouseButton(MouseButton.Left, true)));
        events.Add((3.5f, () => desk.OnMouseButton(MouseButton.Left, false)));
        TypeText(3.85f, "hello cat", 5f, 2);
        events.Sort((a, b) => a.t.CompareTo(b.t));

        var frames = new List<byte[]>();
        int stride = 0, next = 0;
        float time = 0, frameAt = 0;
        Vector2 pointer = new(0.3f, 0.2f);
        while (time < seconds)
        {
            while (next < events.Count && events[next].t <= time) events[next++].a();
            if (mouseOn(time))
            {
                var p = new Vector2(0.3f + 0.45f * MathF.Sin(time * 3.1f), 0.15f + 0.3f * MathF.Sin(time * 2.3f + 1f));
                var d = (p - pointer) * 900f;
                desk.OnMouseMove((int)d.X, (int)d.Y);
                pointer = p;
            }
            desk.Pointer = pointer;
            desk.Update(sub);
            cat.SetBodyInfluence(desk.BodyLeanHint, desk.BodyShiftHint);
            cat.Update(sub, new Vector2(0, 400), desk.Pose.Attention - L.HeadCenter, desk.Pose.AttentionWeight);
            time += sub;

            if (time >= frameAt)
            {
                frameAt += 1f / fps;
                var ctx = gpu.Ctx;
                ctx.BeginDraw();
                ctx.Transform = Matrix3x2.Identity;
                ctx.Clear(new Color4(0.93f, 0.94f, 0.96f, 1f));
                scene.Draw(cat.Pose, desk, L, Matrix3x2.CreateScale(scale), time);
                gpu.EndDrawAndPresent();
                frames.Add(gpu.ReadPixels(out stride));
            }
        }
        using var fs = File.Create(Path.Combine(dir, "typing.png"));
        ApngWriter.Write(fs, w, h, frames, stride, fps);
        return 0;
    }

    /// <summary>
    /// Scripted roaming on a fake screen (a floor and two window tops): sits, walks, chases the
    /// pointer up onto a window, runs, jumps down and falls asleep. Written as roam.png (APNG).
    /// </summary>
    public static int Roam(string dir)
    {
        Directory.CreateDirectory(dir);
        const int w = 900, h = 420, fps = 25;
        const float unit = 0.5f, sub = 1f / 120;
        using var gpu = GpuContext.CreateOffscreen(w, h);
        using var cr = new CatRenderer(gpu, CatAppearance.Default);
        using var line = gpu.Ctx.CreateSolidColorBrush(new Color4(0.55f, 0.58f, 0.64f, 1f));
        using var pane = gpu.Ctx.CreateSolidColorBrush(new Color4(0.86f, 0.88f, 0.92f, 1f));
        var floor = new MeowKey.Core.Roam.Ledge(0, w, 400, 0);
        var win1 = new MeowKey.Core.Roam.Box(480, 250, 760, 400);
        var win2 = new MeowKey.Core.Roam.Box(120, 150, 330, 400);
        var ledges = new List<MeowKey.Core.Roam.Ledge>
        {
            floor, new(win1.Left, win1.Right, win1.Top, 1), new(win2.Left, win2.Right, win2.Top, 2),
        };
        var rig = new MeowKey.Core.Roam.RoamRig(3);
        var cat = new CatRig(7);
        rig.SetLedges(ledges);
        rig.Place(new Vector2(420, 380), unit);

        Vector2? Cursor(float t) => t switch
        {
            < 2.5f => null,
            < 7.5f => new Vector2(640, 230),
            < 11.5f => new Vector2(200, 120),
            < 14.5f => new Vector2(60, 390),
            _ => null,
        };

        var frames = new List<byte[]>();
        int stride = 0;
        float time = 0, frameAt = 0;
        Vector2? last = null;
        while (time < 22f)
        {
            var c = Cursor(time);
            var senses = new MeowKey.Core.Roam.RoamSenses
            {
                Cursor = c, CursorMoved = c is { } v && (last is not { } l || v != l || time % 1f < sub), Follow = true,
                Asleep = time > 17f,
            };
            last = c;
            rig.Update(sub, unit, senses);
            var rp = rig.Pose;
            cat.TailLift = MeowKey.Core.Roam.RoamFigure.Tail(rp).lift;
            cat.TailCurlBias = MeowKey.Core.Roam.RoamFigure.Tail(rp).curl;
            if (time > 17f) cat.Apply(ActivityOutput.Calm with { LidFloor = 1f, HeadDroop = 6f, SleepBlend = 1f, BreathRate = 0.55f });
            var head = rig.Feet + MeowKey.Core.Roam.RoamFigure.HeadCenter(rp) * unit;
            var look = c ?? head + new Vector2(rig.Facing * 300, 0);
            bool walking = rp.Front < 0.5f;
            cat.Update(sub, (look - head) / unit, new Vector2(rig.Facing * 300f, 0f), walking ? 0.85f : 0f);
            time += sub;
            if (time < frameAt) continue;
            frameAt += 1f / fps;

            var ctx = gpu.Ctx;
            ctx.BeginDraw();
            ctx.Transform = Matrix3x2.Identity;
            ctx.Clear(new Color4(0.97f, 0.97f, 0.98f, 1f));
            foreach (var b in new[] { win2, win1 })
            {
                ctx.FillRectangle(new Rect(b.Left, b.Top, b.Width, b.Height), pane);
                ctx.DrawRectangle(new Rect(b.Left, b.Top, b.Width, b.Height), line, 1.5f);
            }
            ctx.DrawLine(new Vector2(0, 400), new Vector2(w, 400), line, 2f);
            if (c is { } cp) ctx.FillEllipse(new Ellipse(cp, 4, 4), line);
            cr.DrawRoam(cat.Pose, rp, Matrix3x2.CreateScale(unit) * Matrix3x2.CreateTranslation(rig.Feet), cat.Particles);
            gpu.EndDrawAndPresent();
            frames.Add(gpu.ReadPixels(out stride));
        }
        using (var fs = File.Create(Path.Combine(dir, "roam.png")))
            ApngWriter.Write(fs, w, h, frames, stride, fps);
        RoamPoses(dir);
        CarePoses(dir);
        return 0;
    }

    /// <summary>Bowls, the litter box, eating, drinking, sitting in the box and the wish bubbles.</summary>
    private static void CarePoses(string dir)
    {
        const int cw = 300, ch = 240, cols = 4, rows = 4;
        const float u = 0.9f;
        using var gpu = GpuContext.CreateOffscreen(cw * cols, ch * rows);
        using var cr = new CatRenderer(gpu, CatAppearance.Default);
        using var art = new CareArt(gpu);
        using var line = gpu.Ctx.CreateSolidColorBrush(new Color4(0.55f, 0.58f, 0.64f, 1f));
        var ctx = gpu.Ctx;
        ctx.BeginDraw();
        ctx.Transform = Matrix3x2.Identity;
        ctx.Clear(new Color4(0.97f, 0.97f, 0.98f, 1f));
        Vector2 Cell(int i) => new(i % cols * cw + cw / 2f, i / cols * ch + ch - 24f);
        Matrix3x2 W(int i, float dx = 0) => Matrix3x2.CreateScale(u) * Matrix3x2.CreateTranslation(Cell(i) + new Vector2(dx, 0));
        void Ground(int i)
        {
            ctx.Transform = Matrix3x2.Identity;
            ctx.DrawLine(Cell(i) + new Vector2(-cw / 2f + 8, 0), Cell(i) + new Vector2(cw / 2f - 8, 0), line, 1.5f);
        }
        (MeowKey.Core.Care.ItemKind k, float l)[] items =
            [(MeowKey.Core.Care.ItemKind.Food, 1f), (MeowKey.Core.Care.ItemKind.Food, 0.3f), (MeowKey.Core.Care.ItemKind.Water, 1f), (MeowKey.Core.Care.ItemKind.Litter, 0.3f)];
        for (int i = 0; i < 4; i++) { Ground(i); art.DrawItem(items[i].k, items[i].l, W(i)); }

        CatPose Settle(CatRig cat)
        {
            for (int k = 0; k < 240; k++) cat.Update(1f / 120, new Vector2(300, 0), new Vector2(300, 0), 1f);
            return cat.Pose;
        }
        // Eating and drinking: the cat stands beside the bowl, head down into it.
        for (int j = 0; j < 2; j++)
        {
            int i = 4 + j;
            Ground(i);
            var kind = j == 0 ? MeowKey.Core.Care.ItemKind.Food : MeowKey.Core.Care.ItemKind.Water;
            art.DrawItem(kind, 0.8f, W(i, 50f * u));
            var cat = new CatRig(3);
            cat.Apply(ActivityOutput.Calm with { LidFloor = 0.5f, Tongue = j == 1 ? 1f : 0f, MouthOpen = 0.2f });
            var rp = new MeowKey.Core.Roam.RoamPose { Face = 1f, Dip = 1f, Chew = 0.3f };
            cr.DrawRoam(Settle(cat), rp, W(i, 0f), null);
        }
        // In the litter box.
        {
            int i = 6;
            Ground(i);
            art.DrawItem(MeowKey.Core.Care.ItemKind.Litter, 1f, W(i));
            var cat = new CatRig(3);
            cat.Apply(ActivityOutput.Calm with { LidFloor = 0.3f });
            cr.DrawRoam(Settle(cat), new MeowKey.Core.Roam.RoamPose { Front = 1f, Face = 1f, Litter = 1f }, W(i), null);
            art.DrawLitterFront(W(i));
        }
        // Wishes.
        for (int j = 0; j < 4; j++)
        {
            int i = 7 + j;
            Ground(i);
            var cat = new CatRig(3);
            cr.DrawRoam(Settle(cat), new MeowKey.Core.Roam.RoamPose { Front = 1f, Face = 1f }, W(i), null);
            art.DrawWish((MeowKey.Core.Care.Need)j, MeowKey.Core.Roam.RoamFigure.HeadCenter(new MeowKey.Core.Roam.RoamPose { Front = 1f }) + new Vector2(62, -64), 1f, W(i));
        }
        // The toys: the rope still and being played with, the post, and a cat scratching it.
        Ground(11);
        art.DrawItem(MeowKey.Core.Care.ItemKind.Rope, 1f, W(11));
        Ground(12);
        art.DrawItem(MeowKey.Core.Care.ItemKind.Scratcher, 1f, W(12));
        for (int j = 0; j < 2; j++)
        {
            int i = 13 + j;
            Ground(i);
            art.DrawItem(MeowKey.Core.Care.ItemKind.Scratcher, 1f, W(i, 52f * u));
            var cat = new CatRig(3);
            cat.Apply(ActivityOutput.Calm with { LidFloor = 0.45f, Happy = 0.3f });
            cr.DrawRoam(Settle(cat), new MeowKey.Core.Roam.RoamPose { Face = 1f, Scratch = j == 0 ? 0.5f : 1f, Chew = 0.2f }, W(i), null);
        }
        {
            int i = 15;
            Ground(i);
            art.DrawItem(MeowKey.Core.Care.ItemKind.Rope, 1f, W(i, 85f * u), play: 0.3f);
            var cat = new CatRig(3);
            cat.Apply(ActivityOutput.Calm with { DilationBoost = 1f, EarPerk = 1f, Gaze = new Vector2(60f, 120f) });
            var paws = new MeowKey.Core.Roam.RoamPaws();
            var swat = new PawRequest(MeowKey.Core.Desk.Hand.Left, new Vector2(66f, 120f), 0.8f, InFront: true);
            for (int k = 0; k < 240; k++) paws.Update(1f / 120, swat, true);
            cr.DrawRoam(Settle(cat), new MeowKey.Core.Roam.RoamPose { Front = 1f, Face = 1f }, W(i), null, paws);
        }
        gpu.EndDrawAndPresent();
        var px = gpu.ReadPixels(out int stride);
        using var fs = File.Create(Path.Combine(dir, "care.png"));
        PngWriter.Write(fs, cw * cols, ch * rows, px, stride);
    }

    /// <summary>A sheet of roaming poses up close: walk and run cycles, a jump, landing, sleeping, carried.</summary>
    private static void RoamPoses(string dir)
    {
        const int cw = 260, ch = 230, cols = 6;
        const float u = 0.9f;
        var poses = new List<MeowKey.Core.Roam.RoamPose>();
        var side = new MeowKey.Core.Roam.RoamPose { Face = 1f };
        for (int i = 0; i < 6; i++) poses.Add(side with { Move = 1f, GaitPhase = i / 6f });
        for (int i = 0; i < 6; i++) poses.Add(side with { Move = 1.1f, Run = 1f, GaitPhase = i / 6f });
        poses.Add(side with { Crouch = 1f });
        poses.Add(side with { Air = 1f, Pitch = 0.3f });
        poses.Add(side with { Air = 1f, Falling = 1f, Pitch = -0.3f });
        poses.Add(side with { Squash = 0.8f, Crouch = 0.3f });
        poses.Add(side with { Lie = 1f });
        poses.Add(new MeowKey.Core.Roam.RoamPose { Front = 1f, Face = 1f, Held = 1f });
        poses.Add(side with { Arch = 1f });
        poses.Add(side with { Sit = 0.35f });
        poses.Add(side with { Sit = 0.7f });
        poses.Add(side with { Sit = 1f });
        foreach (float f in stackalloc[] { 1f, 0.6f, 0.25f, -0.25f, -0.6f, -1f })
            poses.Add(side with { Face = f, Front = 0.95f * (1f - MathF.Abs(f)), Sit = 1f });
        var sit = new MeowKey.Core.Roam.RoamPose { Front = 1f, Face = 1f, State = MeowKey.Core.Roam.RoamState.Sit };
        int groomFrom = poses.Count;
        poses.Add(sit);
        poses.Add(sit);
        poses.Add(sit);
        int rows = (poses.Count + cols - 1) / cols;
        using var gpu = GpuContext.CreateOffscreen(cw * cols, ch * rows);
        using var cr = new CatRenderer(gpu, Breeds.ById("british").Look with { Coat = CoatKind.Mackerel, PatternColor = RgbaColor.FromHex("#7A6E68") });
        using var line = gpu.Ctx.CreateSolidColorBrush(new Color4(0.55f, 0.58f, 0.64f, 1f));
        var ctx = gpu.Ctx;
        ctx.BeginDraw();
        ctx.Transform = Matrix3x2.Identity;
        ctx.Clear(new Color4(0.97f, 0.97f, 0.98f, 1f));
        for (int i = 0; i < poses.Count; i++)
        {
            var cat = new CatRig(5);
            var rp = poses[i];
            cat.TailLift = MeowKey.Core.Roam.RoamFigure.Tail(rp).lift;
            cat.TailCurlBias = MeowKey.Core.Roam.RoamFigure.Tail(rp).curl;
            if (rp.Lie > 0.5f) cat.Apply(ActivityOutput.Calm with { LidFloor = 1f, SleepBlend = 1f });
            if (rp.Arch > 0.5f) cat.Apply(ActivityOutput.Calm with { Fear = 1f, EarBack = 1f, TailPuff = 1f, DilationBoost = 1f, MouthOpen = 0.5f });
            MeowKey.Core.Roam.RoamPaws? paws = null;
            if (i >= groomFrom)
            {
                // Lick the paw, wash the face, swat at the pointer.
                var (target, mood) = (i - groomFrom) switch
                {
                    0 => (new Vector2(4, 52), ActivityOutput.Calm with { Tongue = 1f, MouthOpen = 0.3f, LidFloor = 0.6f, TiltBias = 0.1f }),
                    1 => (new Vector2(40, 6), ActivityOutput.Calm with { LidFloor = 0.85f, TiltBias = 0.2f, EarBack = 0.3f }),
                    _ => (new Vector2(46, 14), ActivityOutput.Calm with { DilationBoost = 1f, EarPerk = 1f }),
                };
                var req = new PawRequest(Hand.Left, target, i - groomFrom == 2 ? 1.3f : 1f, true);
                cat.Apply(mood with { Paw = req });
                paws = new MeowKey.Core.Roam.RoamPaws();
                for (int k = 0; k < 240; k++) paws.Update(1f / 120, req, true);
            }
            for (int k = 0; k < 240; k++) cat.Update(1f / 120, new Vector2(300, 0), new Vector2(300, 0), 1f);
            var feet = new Vector2(i % cols * cw + cw / 2f, i / cols * ch + ch - 22f);
            ctx.Transform = Matrix3x2.Identity;
            ctx.DrawLine(feet + new Vector2(-cw / 2f + 8, 0), feet + new Vector2(cw / 2f - 8, 0), line, 1.5f);
            cr.DrawRoam(cat.Pose, rp, Matrix3x2.CreateScale(u) * Matrix3x2.CreateTranslation(feet), null, paws);
        }
        gpu.EndDrawAndPresent();
        var px = gpu.ReadPixels(out int stride);
        using var fs = File.Create(Path.Combine(dir, "roam-poses.png"));
        PngWriter.Write(fs, cw * cols, ch * rows, px, stride);
    }

    /// <summary>Reads a pet photo and renders the cat made from it (photo-cat.png + a short report).</summary>
    public static int Photo(string image, string dir, MeowKey.Core.Desk.RectF? face = null)
    {
        if (!MeowKey.Platform.PhotoPicker.TryLoad(image, 320, out var px, out int w, out int h)) return 1;
        Directory.CreateDirectory(dir);
        var r = MeowKey.Core.Imaging.PetPhoto.Analyze(px, w, h, w * 4, CatAppearance.Default, face, null);
        Sheet(dir, "photo-cat", [r.Look], 1);
        var l = r.Look;
        var lines = new List<string>
        {
            $"coat {l.Coat}", $"fur {l.Fur.ToHex()}", $"pattern {l.PatternColor.ToHex()}", $"secondary {l.Secondary.ToHex()}",
            $"white {l.White.ToHex()}", $"eyes {(r.EyesFound ? l.Iris.ToHex() : "not found")}",
        };
        lines.AddRange(r.Colors.Select(c => $"  {c.Color.ToHex()} {c.Share:P0}"));
        File.WriteAllLines(Path.Combine(dir, "photo-cat.txt"), lines);
        return 0;
    }

    /// <summary>Grid of desk scenes, one per look, at 1× scale.</summary>
    private static void Sheet(string dir, string name, List<CatAppearance> looks, int cols)
    {
        int rows = (looks.Count + cols - 1) / cols;
        int cw = (int)SceneLayout.Width, ch = (int)SceneLayout.Height;
        int w = cw * cols, h = ch * rows;
        using var gpu = GpuContext.CreateOffscreen(w, h);
        using var scene = new SceneRenderer(gpu, looks[0], DeskTheme.Charcoal);
        var L = new SceneLayout();
        var ctx = gpu.Ctx;
        ctx.BeginDraw();
        ctx.Transform = Matrix3x2.Identity;
        ctx.Clear(new Color4(0.93f, 0.94f, 0.96f, 1f));
        for (int i = 0; i < looks.Count; i++)
        {
            var cat = new CatRig((uint)i + 1);
            var desk = new DeskRig(L, (uint)i);
            if (i % 3 == 1) desk.OnKeyDown(0x12);
            if (i % 3 == 2) desk.OnMouseMove(50, 0);
            for (int k = 0; k < 120; k++)
            {
                desk.Update(1f / 120);
                cat.SetBodyInfluence(desk.BodyLeanHint, desk.BodyShiftHint);
                cat.Update(1f / 120, new Vector2(0, 300), desk.Pose.Attention - L.HeadCenter, desk.Pose.AttentionWeight);
            }
            scene.Cat.SetAppearance(looks[i]);
            scene.Draw(cat.Pose, desk, L, Matrix3x2.CreateTranslation(i % cols * cw, i / cols * ch), 1f);
        }
        gpu.EndDrawAndPresent();
        var px = gpu.ReadPixels(out int stride);
        using var fs = File.Create(Path.Combine(dir, name + ".png"));
        PngWriter.Write(fs, w, h, px, stride);
    }
}
