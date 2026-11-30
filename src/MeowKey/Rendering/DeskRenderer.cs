using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>
/// Draws a low, flat keyboard that faces the cat and a small mouse, with soft contact shadows
/// instead of a desk. The idle keyboard is cached in a bitmap; per frame only pressed/glowing
/// keys and the mouse are drawn.
/// </summary>
internal sealed class DeskRenderer : IDisposable
{
    private const float KeyHeight = 1.4f;    // how far key caps stand above the plate
    private const float PressDepth = 1.1f;
    private static readonly ushort[] AccentKeys = [0x01, 0x1C];

    private readonly GpuContext _gpu;
    private DeskTheme _theme;
    private readonly List<IDisposable> _res = new();
    private readonly IDWriteFactory _dw;
    private IDWriteTextFormat _letterFormat = null!, _wordFormat = null!, _popLetter = null!, _popWord = null!;
    private ID2D1SolidColorBrush _brush = null!;
    private ID2D1StrokeStyle1 _round = null!;
    private ID2D1Bitmap1? _cache;
    private float _cacheScale;
    private SceneLayout? _cacheLayout;
    private bool _labels;

    public DeskRenderer(GpuContext gpu, DeskTheme theme)
    {
        _gpu = gpu;
        _theme = theme;
        _dw = DWrite.DWriteCreateFactory<IDWriteFactory>();
        Create();
        _gpu.DeviceRecreated += Recreate;
    }

    /// <summary>RGB lighting animates continuously.</summary>
    public bool IsAnimated => _theme.Rgb;
    public DeskTheme Theme => _theme;

    /// <summary>Print letters on the keys (they face the cat, so they read upside-down).</summary>
    public bool ShowLabels
    {
        get => _labels;
        set { if (_labels != value) { _labels = value; DropCache(); } }
    }

    /// <summary>Rounded, square or round key caps.</summary>
    public KeyShape KeyShape
    {
        get => _shape;
        set { if (_shape != value) { _shape = value; DropCache(); } }
    }

    private KeyShape _shape;

    private float CapRadius => _shape switch { KeyShape.Square => 0.3f, KeyShape.Round => 3.6f, _ => 1.3f };

    public void SetTheme(DeskTheme theme)
    {
        _theme = theme;
        Recreate();
    }

    private void Recreate()
    {
        DropCache();
        foreach (var r in _res) r.Dispose();
        _res.Clear();
        Create();
    }

    private void Create()
    {
        _brush = _gpu.Ctx.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        _res.Add(_brush);
        _round = _gpu.Factory.CreateStrokeStyle(new StrokeStyleProperties1
        {
            StartCap = CapStyle.Round, EndCap = CapStyle.Round, DashCap = CapStyle.Round, LineJoin = LineJoin.Round, MiterLimit = 10f,
        }, Array.Empty<float>());
        _res.Add(_round);
        _letterFormat = Format(3.8f);
        _wordFormat = Format(2.5f);
        _popLetter = Format(8.5f);
        _popWord = Format(5.5f);
    }

    private IDWriteTextFormat Format(float size)
    {
        var f = _dw.CreateTextFormat("Segoe UI", null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, size, "en-us");
        f.TextAlignment = TextAlignment.Center;
        f.ParagraphAlignment = ParagraphAlignment.Center;
        f.WordWrapping = WordWrapping.NoWrap;
        _res.Add(f);
        return f;
    }

    private ID2D1SolidColorBrush B(RgbaColor c, float alpha = 1f)
    {
        _brush.Color = new Color4(c.R, c.G, c.B, c.A * alpha);
        return _brush;
    }

    private ID2D1PathGeometry1 QuadGeo(Quad q, float radius) =>
        D2DPath.ToGeometry(_gpu.Factory, CatShapes.RoundedPolygon(new[] { q.A, q.B, q.C, q.D }, new[] { radius, radius, radius, radius }, 0f));

    private void FillQuad(Quad q, RgbaColor c, float radius, float alpha = 1f)
    {
        using var g = QuadGeo(q, radius);
        _gpu.Ctx.FillGeometry(g, B(c, alpha));
    }

    /// <param name="time">Seconds, for animated RGB lighting.</param>
    public void Draw(SceneLayout L, DeskRig rig, Matrix3x2 world, float time)
    {
        var ctx = _gpu.Ctx;
        float s = world.M11;
        bool cached = _cache is not null && _cacheLayout == L && MathF.Abs(_cacheScale - s) < 1e-4f;

        if (cached)
        {
            // Static keyboard comes from one bitmap, pixel-aligned.
            ctx.Transform = Matrix3x2.CreateScale(1f / s) * world;
            var size = _cache!.PixelSize;
            ctx.DrawBitmap(_cache, new Rect(0, 0, size.Width, size.Height), 1f, BitmapInterpolationMode.NearestNeighbor, null);
            ctx.Transform = world;
            foreach (var (code, _) in rig.Glows)
            {
                var k = KeyboardLayout.Find(code);
                if (k is not null) DrawKey(L, k.Value, rig, time, world, erase: true);
            }
        }
        else
        {
            ctx.Transform = world;
            DrawStatic(L);
            foreach (var k in KeyboardLayout.All) DrawKey(L, k, rig, time, world, erase: false);
        }

        DrawMouse(L, rig.Pose);
    }

    /// <summary>Soft contact shadow and the keyboard body (no keys).</summary>
    private void DrawStatic(SceneLayout L)
    {
        var ctx = _gpu.Ctx;
        var t = _theme;
        var top = L.KeyboardTop;
        var down = new Vector2(0, SceneLayout.KbThickness);
        var kb = L.Keyboard;

        // Contact shadow: a few soft, widening ellipses under the front edge.
        var sc = new Vector2(kb.Center.X, kb.Bottom - 1f);
        for (int i = 0; i < 3; i++)
            ctx.FillEllipse(new Ellipse(sc, kb.W * (0.52f + 0.04f * i), 4f + 2.5f * i), B(new RgbaColor(0, 0, 0), 0.07f));

        var front = new Quad(top.D, top.C, top.C + down, top.D + down);
        FillQuad(new Quad(top.A + down, top.B + down, top.C + down, top.D + down), t.KeyboardCase.Darker(0.25f), 5f);
        FillQuad(front, t.KeyboardCase.Darker(0.2f), 3f);
        FillQuad(top, t.KeyboardCase, 5f);
    }

    /// <param name="erase">Paint over the cached idle key first.</param>
    private void DrawKey(SceneLayout L, KeyDef k, DeskRig rig, float time, Matrix3x2 world, bool erase)
    {
        var ctx = _gpu.Ctx;
        var cell = L.KeyQuad(k);
        var cap = cell.Inset(_shape == KeyShape.Round ? 1.1f : 0.65f);
        bool down = rig.IsKeyDown(k.Code);
        float glow = rig.KeyGlow(k.Code);
        var raise = new Vector2(0, -(down ? KeyHeight - PressDepth : KeyHeight));

        if (erase)
        {
            FillQuad(cell, _theme.KeyboardCase, 0.5f);
            FillQuad(cell.Offset(new Vector2(0, -KeyHeight - 0.3f)), _theme.KeyboardCase, 0.5f);
        }

        bool accent = Array.IndexOf(AccentKeys, k.Code) >= 0;
        RgbaColor color = accent ? _theme.Accent : _theme.Key;
        FillQuad(cap, accent ? color.Darker(0.2f) : _theme.KeySide, CapRadius);
        if (_theme.Rgb)
        {
            float hue = (time * 0.15f + k.Col / KeyboardLayout.RowUnits * 0.6f + k.Row * 0.08f) % 1f;
            color = color.Mix(Hsv(hue, 0.65f, 1f), 0.35f);
        }
        if (glow > 0f) color = color.Mix(_theme.KeyGlow, glow);
        var capTop = cap.Offset(raise);
        FillQuad(capTop, color, CapRadius);

        if (!_labels || k.Label.Length == 0) return;
        // Legends face the cat, so they appear rotated 180° to the viewer.
        var c = capTop.Center;
        var fmt = k.Label.Length > 1 && !char.IsSymbol(k.Label[0]) ? _wordFormat : _letterFormat;
        ctx.Transform = Matrix3x2.CreateRotation(MathF.PI, c) * world;
        ctx.DrawText(k.Label, fmt, new Rect(c.X - 10, c.Y - 4, 20, 8), B(_theme.Ink, glow > 0.5f ? 0.85f : 0.5f));
        ctx.Transform = world;
    }

    /// <summary>
    /// Letters of pressed keys hop up out of the keyboard as little key caps: they pop in with a
    /// small overshoot, rise and drift outward while slowing down, then fade.
    /// </summary>
    public void DrawPops(DeskRig rig, Matrix3x2 world)
    {
        var pops = rig.KeyPops;
        if (pops.Count == 0) return;
        var ctx = _gpu.Ctx;
        var t = _theme;
        foreach (var pop in pops)
        {
            float u = Math.Clamp(pop.Age / DeskRig.PopLife, 0f, 1f);
            float rise = 1f - (1f - u) * (1f - u) * (1f - u);
            // Pop-in: 0 → overshoot → 1 within the first ~0.15 s.
            float a = Math.Clamp(pop.Age / 0.15f, 0f, 1f);
            float scale = a < 1f ? 0.4f + 0.75f * MathF.Sin(a * MathF.PI * 0.62f) / MathF.Sin(MathF.PI * 0.62f) : 1f;
            float alpha = u < 0.55f ? 1f : 1f - (u - 0.55f) / 0.45f;
            var c = pop.Origin + new Vector2(pop.Side * 8f * rise, -8f - 24f * rise);
            bool word = pop.Label.Length > 1 && !char.IsSymbol(pop.Label[0]);
            float hw = word ? 9.5f : 7f, hh = 7f;

            ctx.Transform = Matrix3x2.CreateScale(scale, c) * world;
            var face = new System.Drawing.RectangleF(c.X - hw, c.Y - hh, hw * 2f, hh * 2f);
            var side = face with { Y = face.Y + 1.6f };
            float pr = _shape switch { KeyShape.Square => 0.8f, KeyShape.Round => hh, _ => 3f };
            ctx.FillRoundedRectangle(new RoundedRectangle(side, pr, pr), B(t.KeySide, alpha));
            ctx.FillRoundedRectangle(new RoundedRectangle(face, pr, pr), B(t.Key.Mix(t.KeyGlow, 0.25f), alpha));
            ctx.DrawText(pop.Label, word ? _popWord : _popLetter, new Rect(c.X - hw, c.Y - hh, hw * 2f, hh * 2f), B(t.Ink, 0.85f * alpha));
        }
        ctx.Transform = world;
    }

    private void DrawMouse(SceneLayout L, DeskPose pose)
    {
        var ctx = _gpu.Ctx;
        var t = _theme;
        var size = SceneLayout.MouseSize;
        var mc = L.MouseRest + pose.MouseOffset;
        var body = new Ellipse(mc, size.X, size.Y);

        // Cable leaves from the front (toward us).
        var plug = mc + new Vector2(0, size.Y);
        var cable = new PathData().MoveTo(plug)
            .CubicTo(plug + new Vector2(0, 5), new Vector2(L.MouseRest.X + 6, L.MousePad.Bottom - 4), new Vector2(L.MouseRest.X + 9, L.MousePad.Bottom + 4));
        using (var g = D2DPath.ToGeometry(_gpu.Factory, cable, filled: false))
            ctx.DrawGeometry(g, B(t.Ink, 0.55f), 1.6f, _round);

        ctx.FillEllipse(new Ellipse(mc + new Vector2(0, size.Y * 0.55f), size.X * 1.15f, 5f), B(new RgbaColor(0, 0, 0), 0.1f));
        ctx.FillEllipse(body, B(t.MouseBody));
        // Buttons face us (the cat's fingertips); the mouse's left button is on the cat's left = screen right.
        if (pose.MouseLeftDown) FillButton(mc, size, side: 1f);
        if (pose.MouseRightDown) FillButton(mc, size, side: -1f);
        const float lineY = 3f;
        float halfW = size.X * MathF.Sqrt(1f - lineY * lineY / (size.Y * size.Y));
        var seam = t.MouseBody.Darker(0.22f);
        ctx.DrawLine(mc + new Vector2(0, lineY), mc + new Vector2(0, size.Y - 0.5f), B(seam), 1f, _round);
        ctx.DrawLine(mc + new Vector2(-halfW + 0.6f, lineY), mc + new Vector2(halfW - 0.6f, lineY), B(seam), 1f, _round);

        // Scroll wheel with stripes that roll with the wheel angle.
        var wheel = new RectF(mc.X - 1.6f, mc.Y + 4.5f, 3.2f, 6.5f);
        var wr = new System.Drawing.RectangleF(wheel.X, wheel.Y, wheel.W, wheel.H);
        ctx.FillRoundedRectangle(new RoundedRectangle(wr, 1.5f, 1.5f), B(pose.MouseMiddleDown ? t.KeyGlow : t.Ink, pose.MouseMiddleDown ? 1f : 0.75f));
        float phase = pose.WheelAngle * 3f % 2f;
        if (phase < 0) phase += 2f;
        for (float y = wheel.Y + phase; y < wheel.Bottom; y += 2f)
            ctx.DrawLine(new Vector2(wheel.X + 0.4f, y), new Vector2(wheel.Right - 0.4f, y), B(t.MouseBody, 0.5f), 0.5f);
    }

    /// <summary>Highlights one button: the shell area below the button line on one side.</summary>
    private void FillButton(Vector2 mc, Vector2 size, float side)
    {
        const float lineY = 3f;
        var path = new PathData().MoveTo(mc + new Vector2(0, size.Y)).LineTo(mc + new Vector2(0, lineY));
        float a0 = MathF.Asin(lineY / size.Y), a1 = MathF.PI / 2f;
        for (int i = 0; i <= 8; i++)
        {
            float a = a0 + (a1 - a0) * i / 8f;
            path.LineTo(mc + new Vector2(side * size.X * MathF.Cos(a), size.Y * MathF.Sin(a)));
        }
        path.Close();
        using var g = D2DPath.ToGeometry(_gpu.Factory, path);
        _gpu.Ctx.FillGeometry(g, B(_theme.KeyGlow));
    }

    /// <summary>
    /// Renders the idle keyboard into a bitmap at the given scale. Call outside BeginDraw/EndDraw.
    /// RGB themes animate every key, so they skip the cache.
    /// </summary>
    public void Prepare(SceneLayout L, float scale)
    {
        if (_theme.Rgb) { DropCache(); return; }
        if (_cache is not null && _cacheLayout == L && MathF.Abs(_cacheScale - scale) < 1e-4f) return;
        DropCache();

        var ctx = _gpu.Ctx;
        int w = (int)MathF.Ceiling(SceneLayout.Width * scale), h = (int)MathF.Ceiling(SceneLayout.Height * scale);
        var bmp = ctx.CreateBitmap(new SizeI(w, h), IntPtr.Zero, 0,
            new BitmapProperties1(new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96, 96, BitmapOptions.Target));
        var old = ctx.Target;
        ctx.Target = bmp;
        ctx.BeginDraw();
        ctx.Clear(new Color4(0, 0, 0, 0));
        var world = Matrix3x2.CreateScale(scale);
        ctx.Transform = world;
        DrawStatic(L);
        var idle = new DeskRig(L, 0);
        foreach (var k in KeyboardLayout.All) DrawKey(L, k, idle, 0f, world, erase: false);
        ctx.EndDraw();
        ctx.Target = old;
        old?.Dispose();

        _cache = bmp;
        _cacheScale = scale;
        _cacheLayout = L;
    }

    private void DropCache()
    {
        _cache?.Dispose();
        _cache = null;
        _cacheLayout = null;
    }

    internal static RgbaColor Hsv(float h, float s, float v)
    {
        float i = MathF.Floor(h * 6f);
        float f = h * 6f - i;
        float p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
        return ((int)i % 6) switch
        {
            0 => new(v, t, p),
            1 => new(q, v, p),
            2 => new(p, v, t),
            3 => new(p, q, v),
            4 => new(t, p, v),
            _ => new(v, p, q),
        };
    }

    public void Dispose()
    {
        _gpu.DeviceRecreated -= Recreate;
        DropCache();
        foreach (var r in _res) r.Dispose();
        _res.Clear();
        _dw.Dispose();
    }
}
