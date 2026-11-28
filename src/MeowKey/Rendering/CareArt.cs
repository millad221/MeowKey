using System.Numerics;
using MeowKey.Core.Care;
using MeowKey.Core.Cat;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>
/// Food bowl, water bowl, litter box and the little thought bubbles in which the cat asks for
/// something. Units match the roaming cat; each item stands with its bottom centre at the origin.
/// </summary>
internal sealed class CareArt : IDisposable
{
    /// <summary>Window size of an item (units); the scratching post is tall.</summary>
    public static Vector2 SizeOf(ItemKind k) => k == ItemKind.Scratcher ? new(130f, 176f) : new(130f, 76f);

    /// <summary>Where the bottom centre of an item sits inside its window (units).</summary>
    public static Vector2 AnchorOf(ItemKind k) => k == ItemKind.Scratcher ? new(65f, 170f) : new(65f, 70f);

    private static readonly RgbaColor Rope = RgbaColor.FromHex("#CFAE72"), RopeDark = RgbaColor.FromHex("#9E7C47");
    private static readonly RgbaColor Wood = RgbaColor.FromHex("#9C7D63"), Sisal = RgbaColor.FromHex("#DCC08A"), SisalDark = RgbaColor.FromHex("#B89A62");

    private static readonly RgbaColor FoodBowl = RgbaColor.FromHex("#E8606A"), WaterBowl = RgbaColor.FromHex("#4F86F7");
    private static readonly RgbaColor Kibble = RgbaColor.FromHex("#B9773F"), Kibble2 = RgbaColor.FromHex("#8F5528");
    private static readonly RgbaColor Water = RgbaColor.FromHex("#8FD3FF"), Tray = RgbaColor.FromHex("#8FA7BD");
    private static readonly RgbaColor Sand = RgbaColor.FromHex("#EBDAB0"), Lump = RgbaColor.FromHex("#9C7A55");
    private static readonly RgbaColor Wet = RgbaColor.FromHex("#C9B079"), Dropping = RgbaColor.FromHex("#6E4A2C");
    private static readonly RgbaColor Stink = RgbaColor.FromHex("#9DB36B");
    private static readonly RgbaColor White = new(1f, 1f, 1f);

    private readonly ID2D1DeviceContext _ctx;
    private readonly ID2D1Factory1 _factory;
    private readonly ID2D1SolidColorBrush _brush;

    public CareArt(GpuContext gpu)
    {
        _ctx = gpu.Ctx;
        _factory = gpu.Factory;
        _brush = _ctx.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
    }

    private ID2D1SolidColorBrush B(RgbaColor c, float a = 1f)
    {
        _brush.Color = new Color4(c.R, c.G, c.B, c.A * a);
        return _brush;
    }

    private void Fill(PathData p, RgbaColor c, float a = 1f)
    {
        using var g = D2DPath.ToGeometry(_factory, p);
        _ctx.FillGeometry(g, B(c, a));
    }

    /// <param name="world">Item units (bottom centre at the origin) → pixels.</param>
    /// <param name="play">Seconds into a play session with the rope (it swings and wiggles); 0 = still.</param>
    /// <param name="pee">Wet clumps in the litter box.</param>
    /// <param name="poop">Droppings in the litter box.</param>
    public void DrawItem(ItemKind kind, float level, Matrix3x2 world, bool hover = false, float play = 0f, int pee = 0, int poop = 0)
    {
        _pee = pee;
        _poop = poop;
        _ctx.Transform = world;
        _ctx.FillEllipse(new Ellipse(new Vector2(0, -1), kind is ItemKind.Litter ? 60f : kind == ItemKind.Scratcher ? 52f : 46f, 5f),
                         B(new RgbaColor(0, 0, 0), 0.14f));
        switch (kind)
        {
            case ItemKind.Litter: DrawLitter(level, world, hover); break;
            case ItemKind.Rope: DrawRope(play, hover); break;
            case ItemKind.Scratcher: DrawScratcher(hover); break;
            default: DrawBowl(kind, level, hover); break;
        }
    }

    private int _pee, _poop;

    /// <summary>A knotted hemp rope lying on the ground; batted about, it wiggles and jumps.</summary>
    private void DrawRope(float play, bool hover)
    {
        var col = hover ? Rope.Mix(White, 0.12f) : Rope;
        float amp = play > 0f ? 5f + 4f * MathF.Sin(play * 9f) : 3f;
        float lift = play > 0f ? 6f * MathF.Max(0f, MathF.Sin(play * 6.5f)) : 0f;
        var pts = new Vector2[13];
        for (int i = 0; i < pts.Length; i++)
        {
            float x = -46f + 92f * i / (pts.Length - 1);
            pts[i] = new Vector2(x, -9f - lift * MathF.Sin(MathF.PI * i / (pts.Length - 1)) + amp * MathF.Sin(x * 0.09f + play * 7f));
        }
        RopeStrands(pts, col);
    }

    /// <summary>The rope clutched between the front and hind paws of a cat playing on its back (cat units).</summary>
    public void DrawRopeHeld(Vector2 front, Vector2 hind, float t, Matrix3x2 world)
    {
        _ctx.Transform = world;
        var along = front - hind;
        float len = along.Length();
        var dir = len > 1f ? along / len : Vector2.UnitX;
        var normal = new Vector2(-dir.Y, dir.X);
        // Longer than the gap between the paws: an end sticks out past each.
        var a = hind - dir * 24f;
        var pts = new Vector2[11];
        float total = len + 50f;
        for (int i = 0; i < pts.Length; i++)
        {
            float u = i / (pts.Length - 1f);
            float wave = 5f * MathF.Sin(u * 7f + t * 9f) * MathF.Sin(MathF.PI * u);
            pts[i] = a + dir * (total * u) + normal * wave;
        }
        RopeStrands(pts, Rope);
    }

    private void RopeStrands(Vector2[] pts, RgbaColor col)
    {
        using (var g = D2DPath.ToGeometry(_factory, PathData.SmoothOpen(pts), filled: false))
        using (var round = _factory.CreateStrokeStyle(new StrokeStyleProperties1 { StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round }, Array.Empty<float>()))
        {
            _ctx.DrawGeometry(g, B(col.Darker(0.15f)), 13f, round);
            _ctx.DrawGeometry(g, B(col), 10.5f, round);
        }
        // The twist of the strands.
        for (int i = 1; i < pts.Length - 1; i++)
        {
            var c = pts[i];
            _ctx.DrawLine(c + new Vector2(-2.5f, -4f), c + new Vector2(2.5f, 4f), B(RopeDark, 0.7f), 1.6f);
        }
        // Knots and frayed ends.
        foreach (var end in new[] { (pts[0], -1f), (pts[^1], 1f) })
        {
            var (p, side) = end;
            for (int k = -1; k <= 1; k++)
                _ctx.DrawLine(p + new Vector2(side * 6f, k * 3f), p + new Vector2(side * 14f, k * 4.5f + 2f), B(RopeDark), 1.8f);
            _ctx.FillEllipse(new Ellipse(p, 9f, 8f), B(col.Darker(0.08f)));
            _ctx.DrawLine(p + new Vector2(-4f, -5f), p + new Vector2(4f, 5f), B(RopeDark, 0.8f), 1.6f);
        }
    }

    /// <summary>A sisal-wrapped scratching post on a wooden base.</summary>
    private void DrawScratcher(bool hover)
    {
        var sisal = hover ? Sisal.Mix(White, 0.12f) : Sisal;
        Fill(Rounded(-52, -14, 52, 0, 5), Wood);
        _ctx.FillRectangle(new Rect(-50, -14, 100, 3), B(White, 0.18f));
        Fill(Rounded(-14, -156, 14, -12, 3), sisal);
        for (float y = -150; y < -14; y += 8f)
            _ctx.DrawLine(new Vector2(-13, y + 3), new Vector2(13, y - 2), B(SisalDark, 0.75f), 1.5f);
        _ctx.FillRectangle(new Rect(-14, -156, 5, 144), B(White, 0.15f));
        Fill(Rounded(-26, -166, 26, -154, 4), Wood);
    }

    private void DrawBowl(ItemKind kind, float level, bool hover)
    {
        var body = kind == ItemKind.Food ? FoodBowl : WaterBowl;
        if (hover) body = body.Mix(White, 0.12f);
        var bowl = new PathData().MoveTo(new(-44, -30))
            .CubicTo(new(-42, -12), new(-34, -1), new(-24, -1)).LineTo(new(24, -1))
            .CubicTo(new(34, -1), new(42, -12), new(44, -30)).Close();
        Fill(bowl, body);
        _ctx.FillEllipse(new Ellipse(new Vector2(0, -30), 44f, 9f), B(body.Mix(White, 0.25f)));
        _ctx.FillEllipse(new Ellipse(new Vector2(0, -30), 38f, 6.5f), B(body.Darker(0.35f)));
        float l = Math.Clamp(level, 0f, 1f);
        if (kind == ItemKind.Food)
        {
            // A heap of kibble that shrinks as it is eaten.
            int count = (int)MathF.Round(13 * l);
            for (int i = 0; i < count; i++)
            {
                float x = -28f + 56f * ((i * 7) % 13 / 12f);
                float y = -31f - 8f * l * MathF.Sin(MathF.PI * (x + 28f) / 56f) + (i % 3) * 1.5f;
                _ctx.FillEllipse(new Ellipse(new Vector2(x, y), 5.2f, 3.8f), B(i % 2 == 0 ? Kibble : Kibble2));
            }
        }
        else if (l > 0.05f)
        {
            float ry = 5.5f * MathF.Sqrt(l), rx = 36f * (0.75f + 0.25f * l);
            _ctx.FillEllipse(new Ellipse(new Vector2(0, -30 + 2.5f * (1 - l)), rx, ry), B(Water));
            _ctx.FillEllipse(new Ellipse(new Vector2(-12, -31 + 2.5f * (1 - l)), rx * 0.3f, ry * 0.3f), B(White, 0.7f));
        }
        // A little fish (or a drop) on the front.
        BowlBadge(kind);
    }

    private void DrawLitter(float level, Matrix3x2 world, bool hover)
    {
        var tray = hover ? Tray.Mix(White, 0.12f) : Tray;
        // Back wall, then the sand, then the front wall.
        Fill(Rounded(-58, -44, 58, -16, 8), tray.Darker(0.12f));
        _ctx.FillEllipse(new Ellipse(new Vector2(0, -30), 50f, 9f), B(Sand));
        if (_pee + _poop > 0)
        {
            // What the cat left: darker wet clumps, and droppings it didn't quite bury.
            for (int i = 0; i < Math.Min(_pee, 4); i++)
            {
                var c = new Vector2(-28f + i * 17f, -31f + (i % 2) * 3f);
                _ctx.FillEllipse(new Ellipse(c, 8f, 3.6f), B(Wet));
                _ctx.FillEllipse(new Ellipse(c + new Vector2(-1f, -0.6f), 5f, 2f), B(Wet.Darker(0.12f)));
            }
            for (int i = 0; i < Math.Min(_poop, 3); i++)
            {
                var c = new Vector2(22f - i * 20f, -32f + (i % 2) * 2.5f);
                _ctx.FillEllipse(new Ellipse(c + new Vector2(-4f, 0.5f), 4.6f, 2.6f), B(Dropping));
                _ctx.FillEllipse(new Ellipse(c + new Vector2(3.5f, 0f), 4.2f, 2.4f), B(Dropping.Darker(0.1f)));
                _ctx.FillEllipse(new Ellipse(c + new Vector2(0f, -2f), 3.6f, 2.2f), B(Dropping));
            }
        }
        else
        {
            int lumps = (int)MathF.Round((1f - Math.Clamp(level, 0f, 1f)) * 4f);
            for (int i = 0; i < lumps; i++)
                _ctx.FillEllipse(new Ellipse(new Vector2(-30 + i * 19, -31 + (i % 2) * 3), 5f, 3f), B(Lump));
        }
        DrawLitterFront(world, hover);
    }

    /// <summary>Wavy lines rising from the litter box after the cat has done its business (cat units).</summary>
    public void DrawStink(Vector2 at, float t, float alpha, Matrix3x2 world)
    {
        if (alpha <= 0.01f) return;
        _ctx.Transform = world;
        using var round = _factory.CreateStrokeStyle(new StrokeStyleProperties1 { StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round }, Array.Empty<float>());
        for (int k = 0; k < 3; k++)
        {
            float rise = (t * 14f + k * 11f) % 33f;
            float a = alpha * MathF.Sin(MathF.PI * rise / 33f);
            var pts = new Vector2[6];
            for (int i = 0; i < pts.Length; i++)
                pts[i] = at + new Vector2((k - 1) * 11f + 3.5f * MathF.Sin(i * 1.3f + t * 4f + k), -rise - i * 5f);
            using var g = D2DPath.ToGeometry(_factory, PathData.SmoothOpen(pts), filled: false);
            _ctx.DrawGeometry(g, B(Stink, a), 2.6f, round);
        }
    }

    /// <summary>Litter grains kicked up while the cat digs (cat units).</summary>
    public void DrawGrains(IEnumerable<(Vector2 at, float alpha)> grains, Matrix3x2 world)
    {
        _ctx.Transform = world;
        foreach (var (at, alpha) in grains)
            _ctx.FillEllipse(new Ellipse(at, 2.2f, 1.8f), B(Sand.Darker(0.08f), alpha));
    }

    /// <summary>
    /// The front of a bowl, drawn again over a cat eating or drinking so that its muzzle is down
    /// inside the bowl rather than floating above it.
    /// </summary>
    public void DrawBowlFront(ItemKind kind, Matrix3x2 world)
    {
        _ctx.Transform = world;
        var body = kind == ItemKind.Food ? FoodBowl : WaterBowl;
        var front = new PathData().MoveTo(new(-44, -30))
            .CubicTo(new(-42, -12), new(-34, -1), new(-24, -1)).LineTo(new(24, -1))
            .CubicTo(new(34, -1), new(42, -12), new(44, -30))
            .CubicTo(new(44, -25), new(24, -21), new(0, -21))
            .CubicTo(new(-24, -21), new(-44, -25), new(-44, -30)).Close();
        Fill(front, body);
        var lip = new PathData().MoveTo(new(-44, -30)).CubicTo(new(-44, -25), new(-24, -21), new(0, -21))
            .CubicTo(new(24, -21), new(44, -25), new(44, -30))
            .CubicTo(new(38, -27), new(22, -24.5f), new(0, -24.5f))
            .CubicTo(new(-22, -24.5f), new(-38, -27), new(-44, -30)).Close();
        Fill(lip, body.Mix(White, 0.25f));
        BowlBadge(kind);
    }

    private void BowlBadge(ItemKind kind)
    {
        if (kind == ItemKind.Food)
        {
            var fish = new PathData().MoveTo(new(-10, -15)).CubicTo(new(-4, -22), new(6, -22), new(10, -15))
                .CubicTo(new(6, -8), new(-4, -8), new(-10, -15)).Close()
                .Append(new PathData().MoveTo(new(9, -15)).LineTo(new(16, -20)).LineTo(new(16, -10)).Close());
            Fill(fish, White, 0.75f);
        }
        else
        {
            var drop = new PathData().MoveTo(new(0, -24)).CubicTo(new(4, -18), new(7, -14), new(7, -11))
                .CubicTo(new(7, -6), new(-7, -6), new(-7, -11)).CubicTo(new(-7, -14), new(-4, -18), new(0, -24)).Close();
            Fill(drop, White, 0.75f);
        }
    }

    /// <summary>The litter box's front wall; drawn again over a cat sitting in the box.</summary>
    public void DrawLitterFront(Matrix3x2 world, bool hover = false)
    {
        _ctx.Transform = world;
        var tray = hover ? Tray.Mix(White, 0.12f) : Tray;
        Fill(Rounded(-60, -26, 60, 0, 9), tray);
        _ctx.FillRectangle(new Rect(-52, -22, 104, 3), B(White, 0.35f));
        // Paw print on the front.
        var c = new Vector2(0, -11);
        _ctx.FillEllipse(new Ellipse(c, 4.5f, 3.6f), B(White, 0.6f));
        foreach (var o in stackalloc[] { new Vector2(-5, -5), new Vector2(-1.7f, -7.5f), new Vector2(1.7f, -7.5f), new Vector2(5, -5) })
            _ctx.FillEllipse(new Ellipse(c + o, 1.6f, 1.8f), B(White, 0.6f));
    }

    /// <summary>A thought bubble with what the cat wants, floating at <paramref name="at"/> (units).</summary>
    public void DrawWish(Need need, Vector2 at, float alpha, Matrix3x2 world)
    {
        if (alpha <= 0.01f) return;
        _ctx.Transform = world;
        var shade = new RgbaColor(0.35f, 0.38f, 0.45f);
        _ctx.FillEllipse(new Ellipse(at + new Vector2(-20, 26), 4f, 4f), B(White, alpha));
        _ctx.FillEllipse(new Ellipse(at + new Vector2(-12, 18), 6f, 6f), B(White, alpha));
        _ctx.FillEllipse(new Ellipse(at, 24f, 21f), B(shade, 0.18f * alpha));
        _ctx.FillEllipse(new Ellipse(at + new Vector2(0, -1), 23f, 20f), B(White, alpha));
        var m = Matrix3x2.CreateTranslation(at) * world;
        _ctx.Transform = m;
        switch (need)
        {
            case Need.Food:
                Fill(new PathData().MoveTo(new(-12, 0)).CubicTo(new(-5, -9), new(6, -9), new(10, 0))
                    .CubicTo(new(6, 9), new(-5, 9), new(-12, 0)).Close(), FoodBowl, alpha);
                Fill(new PathData().MoveTo(new(9, 0)).LineTo(new(17, -7)).LineTo(new(17, 7)).Close(), FoodBowl, alpha);
                _ctx.FillEllipse(new Ellipse(new Vector2(-6, -2), 1.6f, 1.6f), B(White, alpha));
                break;
            case Need.Water:
                Fill(new PathData().MoveTo(new(0, -13)).CubicTo(new(6, -5), new(10, 0), new(10, 4))
                    .CubicTo(new(10, 11), new(-10, 11), new(-10, 4)).CubicTo(new(-10, 0), new(-6, -5), new(0, -13)).Close(), WaterBowl, alpha);
                break;
            case Need.Litter:
                Fill(Rounded(-16, -9, 16, -2, 3), Tray.Darker(0.12f), alpha);
                _ctx.FillEllipse(new Ellipse(new Vector2(0, -5), 13f, 3.5f), B(Sand, alpha));
                Fill(Rounded(-17, -3, 17, 9, 3), Tray, alpha);
                _ctx.FillEllipse(new Ellipse(new Vector2(0, 3), 2.6f, 2f), B(White, alpha * 0.8f));
                break;
            default:
                Fill(new PathData().MoveTo(new(0, 10))
                    .CubicTo(new(-16, -1), new(-9, -14), new(0, -5))
                    .CubicTo(new(9, -14), new(16, -1), new(0, 10)).Close(), RgbaColor.FromHex("#FF7A95"), alpha);
                break;
        }
    }

    private static PathData Rounded(float l, float t, float r, float b, float rad) => new PathData()
        .MoveTo(new(l + rad, t)).LineTo(new(r - rad, t)).CubicTo(new(r, t), new(r, t), new(r, t + rad))
        .LineTo(new(r, b - rad)).CubicTo(new(r, b), new(r, b), new(r - rad, b))
        .LineTo(new(l + rad, b)).CubicTo(new(l, b), new(l, b), new(l, b - rad))
        .LineTo(new(l, t + rad)).CubicTo(new(l, t), new(l, t), new(l + rad, t)).Close();

    public void Dispose() => _brush.Dispose();
}
