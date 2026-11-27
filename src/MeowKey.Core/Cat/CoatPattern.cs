using System.Numerics;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Cat;

public enum ColorSlot : byte { Fur, Pattern, Secondary, White, Belly }

/// <summary>A coat marking: drawn clipped to its body part. Soft marks fade at the edges.</summary>
public readonly record struct Mark(PathData Path, ColorSlot Slot, float Alpha = 1f, bool Soft = false, RgbaColor? Color = null);

/// <summary>How a coat pattern paints each part of the cat.</summary>
public sealed class CoatMarks
{
    /// <summary>Base fill of fur parts (head, body, arms, tail, ears).</summary>
    public ColorSlot BaseSlot { get; init; } = ColorSlot.Fur;
    public ColorSlot EarLeftSlot { get; init; } = ColorSlot.Fur;
    public ColorSlot EarRightSlot { get; init; } = ColorSlot.Fur;
    public ColorSlot TailSlot { get; init; } = ColorSlot.Fur;
    public ColorSlot PawSlot { get; init; } = ColorSlot.Fur;
    public ColorSlot MuzzleSlot { get; init; } = ColorSlot.Belly;
    /// <summary>Eyelid color (matches the fur around the eyes).</summary>
    public ColorSlot LidSlot { get; init; } = ColorSlot.Fur;
    public bool ShowBelly { get; init; }
    public ColorSlot BellySlot { get; init; } = ColorSlot.Belly;
    public List<Mark> Head { get; } = new();
    public List<Mark> Body { get; } = new();
    public List<Mark> EarLeft { get; } = new();
    public List<Mark> EarRight { get; } = new();

    // Per-frame tail/arm markings.
    public bool TailRings { get; init; }
    public ColorSlot? TailTip { get; init; }
    public bool ArmBands { get; init; }
    public bool ArmSpots { get; init; }
    /// <summary>Fraction of the arm (from the paw) painted <see cref="SockSlot"/>; 0 = none.</summary>
    public float Socks { get; init; }
    public ColorSlot SockSlot { get; init; } = ColorSlot.White;
    public bool SoftSocks { get; init; }
    public float MarkAlpha { get; init; } = 1f;
}

public static class CoatPattern
{
    private const float Cx = CatShapes.DesignSize / 2f;

    public static RgbaColor Resolve(CatAppearance a, ColorSlot slot) => slot switch
    {
        ColorSlot.Pattern => a.PatternColor,
        ColorSlot.Secondary => a.Secondary,
        ColorSlot.White => a.White,
        ColorSlot.Belly => a.Belly,
        _ => a.Fur,
    };

    public static CoatMarks Build(CatAppearance a, CatShapes s)
    {
        var rng = new Rng((uint)a.PatternSeed * 2654435761u + 1);
        CoatMarks m;
        switch (a.Coat)
        {
            case CoatKind.Solid:
                m = new CoatMarks();
                break;

            case CoatKind.WhiteBelly:
                m = new CoatMarks { ShowBelly = true };
                break;

            case CoatKind.Mackerel:
            case CoatKind.Cream:
            {
                float alpha = a.Coat == CoatKind.Cream ? 0.55f : 1f;
                m = new CoatMarks { TailRings = true, ArmBands = true, ShowBelly = true, MarkAlpha = alpha, TailTip = ColorSlot.Pattern };
                AddTabbyHead(m.Head, s, alpha);
                for (int i = 0; i < 4; i++)
                {
                    float y = 148 + i * 15;
                    m.Body.Add(new Mark(PathData.Capsule(new(Cx - 60, y), new(Cx - 34, y + 7), 4f, 2.4f), ColorSlot.Pattern, alpha));
                    m.Body.Add(new Mark(PathData.Capsule(new(Cx + 60, y), new(Cx + 34, y + 7), 4f, 2.4f), ColorSlot.Pattern, alpha));
                }
                break;
            }

            case CoatKind.Spotted:
                m = new CoatMarks { TailRings = true, ArmSpots = true, ShowBelly = true, TailTip = ColorSlot.Pattern };
                AddTabbyHead(m.Head, s, 1f, spots: true);
                for (int i = 0; i < 10; i++)
                {
                    float side = i % 2 == 0 ? -1 : 1;
                    var c = new Vector2(Cx + side * rng.Range(30, 50), rng.Range(142, 208));
                    m.Body.Add(new Mark(Blob(c, rng.Range(4f, 6.5f), rng), ColorSlot.Pattern));
                }
                break;

            case CoatKind.Tuxedo:
                m = new CoatMarks { MuzzleSlot = ColorSlot.White, PawSlot = ColorSlot.White, Socks = 0.3f, ShowBelly = true, BellySlot = ColorSlot.White };
                m.Head.Add(new Mark(PathData.Ellipse(RefNose(a) + new Vector2(0, 12), 30 * a.MuzzleSize, 22), ColorSlot.White));
                m.Body.Add(new Mark(PathData.Ellipse(new(Cx, 178), 30, 40), ColorSlot.White));
                break;

            case CoatKind.Calico:
                m = new CoatMarks
                {
                    BaseSlot = ColorSlot.White, EarLeftSlot = ColorSlot.Fur, EarRightSlot = ColorSlot.Secondary,
                    TailSlot = ColorSlot.Secondary, TailTip = ColorSlot.Fur, PawSlot = ColorSlot.White, MuzzleSlot = ColorSlot.White,
                    LidSlot = ColorSlot.White,
                };
                m.Head.Add(new Mark(Blob(new(Cx - 40 + rng.Range(-6, 6), 60), 30, rng), ColorSlot.Fur));
                m.Head.Add(new Mark(Blob(new(Cx + 44 + rng.Range(-6, 6), 86), 22, rng), ColorSlot.Secondary));
                m.Body.Add(new Mark(Blob(new(Cx - 34, 192), 24, rng), ColorSlot.Fur));
                m.Body.Add(new Mark(Blob(new(Cx + 40, 160), 22, rng), ColorSlot.Secondary));
                m.Body.Add(new Mark(Blob(new(Cx + 30, 205), 14, rng), ColorSlot.Fur));
                break;

            case CoatKind.Tortie:
                m = new CoatMarks { TailRings = false, TailTip = ColorSlot.Pattern, MuzzleSlot = ColorSlot.Belly };
                for (int i = 0; i < 7; i++)
                    m.Head.Add(new Mark(Blob(new(Cx + rng.Range(-60, 60), rng.Range(48, 140)), rng.Range(8, 16), rng), ColorSlot.Pattern, 0.95f));
                for (int i = 0; i < 6; i++)
                    m.Body.Add(new Mark(Blob(new(Cx + rng.Range(-48, 48), rng.Range(135, 212)), rng.Range(9, 17), rng), ColorSlot.Pattern, 0.95f));
                m.EarLeft.Add(new Mark(PathData.Ellipse(s.EarLeftTip, 11, 11), ColorSlot.Pattern));
                break;

            case CoatKind.Point:
                m = new CoatMarks
                {
                    EarLeftSlot = ColorSlot.Pattern, EarRightSlot = ColorSlot.Pattern, TailSlot = ColorSlot.Pattern,
                    PawSlot = ColorSlot.Pattern, MuzzleSlot = ColorSlot.Pattern, Socks = 0.45f, SockSlot = ColorSlot.Pattern, SoftSocks = true,
                };
                m.Head.Add(new Mark(PathData.Ellipse(RefNose(a) + new Vector2(0, -2), 36 * a.MuzzleSize, 32), ColorSlot.Pattern, 1f, Soft: true));
                break;

            case CoatKind.Bicolor:
                m = new CoatMarks
                {
                    MuzzleSlot = ColorSlot.White, PawSlot = ColorSlot.White, Socks = 0.6f, ShowBelly = true, BellySlot = ColorSlot.White,
                };
                m.Head.Add(new Mark(PathData.SmoothClosed(new Vector2[]
                {
                    new(Cx, 70), new(Cx + 10, 96), new(Cx + 30, 122), new(Cx + 34, 150), new(Cx - 34, 150), new(Cx - 30, 122), new(Cx - 10, 96),
                }, 0.4f), ColorSlot.White));
                m.Body.Add(new Mark(PathData.Ellipse(new(Cx, 186), 40, 44), ColorSlot.White));
                break;

            case CoatKind.Van:
                m = new CoatMarks
                {
                    BaseSlot = ColorSlot.White, EarLeftSlot = ColorSlot.Fur, EarRightSlot = ColorSlot.Fur, TailSlot = ColorSlot.Fur,
                    PawSlot = ColorSlot.White, MuzzleSlot = ColorSlot.White, LidSlot = ColorSlot.White, TailRings = true,
                };
                m.Head.Add(new Mark(Blob(new(Cx - 32, 58), 20, rng), ColorSlot.Fur));
                m.Head.Add(new Mark(Blob(new(Cx + 32, 58), 20, rng), ColorSlot.Fur));
                break;

            case CoatKind.Mitted:
                m = new CoatMarks
                {
                    MuzzleSlot = ColorSlot.White, PawSlot = ColorSlot.White, Socks = 0.35f, ShowBelly = true, BellySlot = ColorSlot.White,
                };
                break;

            case CoatKind.Shaded:
                m = new CoatMarks { MuzzleSlot = ColorSlot.White, TailTip = ColorSlot.Pattern, ShowBelly = true, BellySlot = ColorSlot.White };
                m.Head.Add(new Mark(PathData.Ellipse(new(Cx, 50), 66, 26), ColorSlot.Pattern, 0.45f, Soft: true));
                m.Body.Add(new Mark(PathData.Ellipse(new(Cx, 134), 56, 20), ColorSlot.Pattern, 0.4f, Soft: true));
                m.EarLeft.Add(new Mark(PathData.Ellipse(s.EarLeftTip, 10, 10), ColorSlot.Pattern, 0.6f, Soft: true));
                m.EarRight.Add(new Mark(PathData.Ellipse(s.EarRightTip, 10, 10), ColorSlot.Pattern, 0.6f, Soft: true));
                break;

            case CoatKind.Ticked:
                m = new CoatMarks { TailTip = ColorSlot.Pattern, ShowBelly = true };
                AddTabbyHead(m.Head, s, 0.45f, cheeks: false);
                m.EarLeft.Add(new Mark(PathData.Ellipse(s.EarLeftTip, 8, 8), ColorSlot.Pattern, 0.9f));
                m.EarRight.Add(new Mark(PathData.Ellipse(s.EarRightTip, 8, 8), ColorSlot.Pattern, 0.9f));
                m.Body.Add(new Mark(PathData.Ellipse(new(Cx, 132), 50, 16), ColorSlot.Pattern, 0.35f, Soft: true));
                break;

            case CoatKind.Smoke:
                m = new CoatMarks();
                m.Head.Add(new Mark(PathData.Ellipse(new(Cx - 52, 122), 20, 16), ColorSlot.Pattern, 0.4f, Soft: true));
                m.Head.Add(new Mark(PathData.Ellipse(new(Cx + 52, 122), 20, 16), ColorSlot.Pattern, 0.4f, Soft: true));
                m.Body.Add(new Mark(PathData.Ellipse(new(Cx, 165), 30, 26), ColorSlot.Pattern, 0.35f, Soft: true));
                break;

            default:
                m = new CoatMarks();
                break;
        }

        // Markings are authored in a reference head (centre 128,98; radii 73×56) and torso
        // (centre 128,175; half size 50×45); map them onto this cat's actual head and torso.
        var headMap = Matrix3x2.CreateTranslation(-Cx, -RefHeadY) * Matrix3x2.CreateScale(s.HeadRx / RefHeadRx, s.HeadRy / RefHeadRy)
                      * Matrix3x2.CreateTranslation(s.HeadCenter);
        var bodyMap = Matrix3x2.CreateTranslation(-Cx, -RefBodyY) * Matrix3x2.CreateScale(s.BodyHalf.X / RefBodyHx, s.BodyHalf.Y / RefBodyHy)
                      * Matrix3x2.CreateTranslation(s.BodyCenter);
        for (int i = 0; i < m.Head.Count; i++) m.Head[i] = m.Head[i] with { Path = m.Head[i].Path.Transformed(headMap) };
        for (int i = 0; i < m.Body.Count; i++) m.Body[i] = m.Body[i] with { Path = m.Body[i].Path.Transformed(bodyMap) };

        // A cat made from a photo wears its own markings instead of the generic ones.
        if (a.PhotoMarks is { Count: > 0 } photo)
        {
            if (photo.Any(p => p.Part == MarkPart.Head)) m.Head.Clear();
            if (photo.Any(p => p.Part == MarkPart.Body)) m.Body.Clear();
            foreach (var p in photo)
            {
                var center = p.Part == MarkPart.Head ? s.HeadCenter : s.BodyCenter;
                var half = p.Part == MarkPart.Head ? new Vector2(s.HeadRx, s.HeadRy) : s.BodyHalf;
                var path = new PathData();
                foreach (var loop in p.Loops)
                {
                    if (loop.Length < 3) continue;
                    var pts = new Vector2[loop.Length];
                    for (int i = 0; i < loop.Length; i++) pts[i] = center + loop[i] * half;
                    path.Append(PathData.SmoothClosed(pts, 0.45f));
                }
                (p.Part == MarkPart.Head ? m.Head : m.Body).Add(new Mark(path, ColorSlot.Fur, 1f, false, p.Color));
            }
        }
        return m;
    }

    private const float RefHeadY = 98f, RefHeadRx = 73f, RefHeadRy = 56f;
    private const float RefBodyY = 175f, RefBodyHx = 50f, RefBodyHy = 45f;

    /// <summary>Nose position in the reference head frame.</summary>
    private static Vector2 RefNose(CatAppearance a) => new(Cx, 120 - a.NoseLift);

    private static void AddTabbyHead(List<Mark> head, CatShapes s, float alpha, bool spots = false, bool cheeks = true)
    {
        // Forehead "M".
        head.Add(new Mark(PathData.Capsule(new(Cx, 48), new(Cx, 70), 3.4f, 2.4f), ColorSlot.Pattern, alpha));
        head.Add(new Mark(PathData.Capsule(new(Cx - 14, 52), new(Cx - 12, 70), 2.8f, 2f), ColorSlot.Pattern, alpha));
        head.Add(new Mark(PathData.Capsule(new(Cx + 14, 52), new(Cx + 12, 70), 2.8f, 2f), ColorSlot.Pattern, alpha));
        if (spots)
        {
            head.Add(new Mark(PathData.Ellipse(new(Cx - 26, 62), 3.2f, 2.6f), ColorSlot.Pattern, alpha));
            head.Add(new Mark(PathData.Ellipse(new(Cx + 26, 62), 3.2f, 2.6f), ColorSlot.Pattern, alpha));
        }
        if (!cheeks) return;
        const float hx = RefHeadRx;
        for (int side = -1; side <= 1; side += 2)
        {
            head.Add(new Mark(PathData.Capsule(new(Cx + side * (hx + 6), 104), new(Cx + side * (hx - 16), 99), 3f, 2f), ColorSlot.Pattern, alpha));
            head.Add(new Mark(PathData.Capsule(new(Cx + side * (hx + 4), 117), new(Cx + side * (hx - 14), 111), 3f, 2f), ColorSlot.Pattern, alpha));
        }
    }

    /// <summary>
    /// Markings for the side-view torso of the roaming cat, in its own frame: centred on the
    /// origin, nose toward +x, about 102 × 56 units.
    /// </summary>
    public static List<Mark> SideMarks(CatAppearance a, CoatMarks m)
    {
        var rng = new Rng((uint)a.PatternSeed * 2246822519u + 5);
        var r = new List<Mark>();
        switch (a.Coat)
        {
            case CoatKind.Mackerel:
            case CoatKind.Cream:
                foreach (float x in stackalloc[] { -32f, -16f, 0f, 16f })
                    r.Add(new Mark(PathData.Hatch(new(x + 2f, -31f), new(x - 1f, -16f), new(x - 6f, -1f), 6.5f), ColorSlot.Pattern, m.MarkAlpha));
                break;
            case CoatKind.Spotted:
                for (int i = 0; i < 7; i++)
                    r.Add(new Mark(Blob(new(rng.Range(-40f, 30f), rng.Range(-22f, 8f)), rng.Range(4f, 6.5f), rng), ColorSlot.Pattern));
                break;
            case CoatKind.Calico:
                r.Add(new Mark(Blob(new(-24f, -12f), 20f, rng), ColorSlot.Fur));
                r.Add(new Mark(Blob(new(14f, -20f), 15f, rng), ColorSlot.Secondary));
                break;
            case CoatKind.Tortie:
                for (int i = 0; i < 5; i++)
                    r.Add(new Mark(Blob(new(rng.Range(-42f, 36f), rng.Range(-24f, 14f)), rng.Range(9f, 15f), rng), ColorSlot.Pattern, 0.95f));
                break;
            case CoatKind.Shaded:
                r.Add(new Mark(PathData.Ellipse(new(-4f, -28f), 54f, 14f), ColorSlot.Pattern, 0.4f, Soft: true));
                break;
            case CoatKind.Ticked:
                r.Add(new Mark(PathData.Ellipse(new(-4f, -28f), 52f, 12f), ColorSlot.Pattern, 0.35f, Soft: true));
                break;
            case CoatKind.Smoke:
                r.Add(new Mark(PathData.Ellipse(new(-6f, -6f), 34f, 18f), ColorSlot.Pattern, 0.35f, Soft: true));
                break;
        }
        if (m.ShowBelly)
        {
            r.Add(new Mark(PathData.Ellipse(new(14f, 22f), 34f, 11f), m.BellySlot));
            if (m.BellySlot == ColorSlot.White) r.Add(new Mark(PathData.Ellipse(new(42f, 8f), 14f, 18f), m.BellySlot));
        }
        return r;
    }

    /// <summary>Organic blob (patches, spots), seeded.</summary>
    public static PathData Blob(Vector2 c, float r, Rng rng)
    {
        Span<Vector2> pts = stackalloc Vector2[7];
        float rot = rng.Range(0, MathF.Tau);
        for (int i = 0; i < pts.Length; i++)
        {
            float a = rot + MathF.Tau * i / pts.Length;
            float rr = r * rng.Range(0.72f, 1.18f);
            pts[i] = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rr;
        }
        return PathData.SmoothClosed(pts);
    }

    /// <summary>Per-frame tail markings in tail-local coordinates (relative to the tail base).</summary>
    public static void TailMarks(CoatMarks m, ReadOnlySpan<Vector2> spine, List<Mark> into)
    {
        int n = spine.Length;
        if (m.TailRings)
        {
            for (int i = 2; i < n - 1; i += 2)
            {
                var d = Vector2.Normalize(spine[Math.Min(i + 1, n - 1)] - spine[i - 1]);
                var nrm = new Vector2(-d.Y, d.X);
                into.Add(new Mark(PathData.Capsule(spine[i] - nrm * 16f, spine[i] + nrm * 16f, 2.8f, 2.8f), ColorSlot.Pattern, m.MarkAlpha));
            }
        }
        if (m.TailTip is { } tip)
            into.Add(new Mark(PathData.Ellipse(spine[n - 1], 13f, 13f), tip, 1f, Soft: tip == ColorSlot.Pattern && m.BaseSlot != ColorSlot.White));
    }

    /// <summary>Per-frame arm markings in scene coordinates.</summary>
    public static void ArmMarks(CoatMarks m, Vector2 shoulder, Vector2 paw, List<Mark> into)
    {
        var d = paw - shoulder;
        float len = d.Length();
        if (len < 1e-3f) return;
        d /= len;
        var n = new Vector2(-d.Y, d.X);
        if (m.ArmBands)
        {
            foreach (float t in stackalloc[] { 0.42f, 0.66f })
            {
                var c = shoulder + d * len * t;
                into.Add(new Mark(PathData.Capsule(c - n * 16f, c + n * 16f, 2.6f, 2.6f), ColorSlot.Pattern, m.MarkAlpha));
            }
        }
        if (m.ArmSpots)
        {
            into.Add(new Mark(PathData.Ellipse(shoulder + d * len * 0.45f + n * 3f, 3.6f, 3f), ColorSlot.Pattern));
            into.Add(new Mark(PathData.Ellipse(shoulder + d * len * 0.7f - n * 3f, 3.2f, 2.8f), ColorSlot.Pattern));
        }
        if (m.Socks > 0f)
        {
            var from = paw - d * len * m.Socks;
            into.Add(new Mark(PathData.Capsule(from, paw + d * 20f, 18f, 18f), m.SockSlot, 1f, m.SoftSocks));
        }
    }
}
