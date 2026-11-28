using System.Numerics;

namespace MeowKey.Core.Cat;

/// <summary>
/// Static outlines of an upright sitting cat seen from the front, built once per appearance. All
/// coordinates are absolute in the 256×256 design box (y down). Pivots are the points parts rotate
/// around. The cat's own left is the viewer's right.
/// </summary>
public sealed class CatShapes
{
    public const float DesignSize = 256f;
    private const float Cx = DesignSize / 2f;

    public required PathData Body { get; init; }
    /// <summary>A few tapered fur lines low on the flanks that hint at the folded legs (filled slivers).</summary>
    public required PathData Hatches { get; init; }
    /// <summary>Spiky tufts around the body, drawn behind it: fur standing on end when frightened.</summary>
    public PathData Bristle { get; init; } = new();
    /// <summary>Light chest patch.</summary>
    public required PathData Belly { get; init; }
    public required PathData Head { get; init; }
    public required PathData Muzzle { get; init; }
    public required PathData EarLeft { get; init; }
    public required PathData EarRight { get; init; }
    public required PathData EarInnerLeft { get; init; }
    public required PathData EarInnerRight { get; init; }
    /// <summary>Lynx-tip strands (open strokes), empty when the breed has none.</summary>
    public required PathData EarTufts { get; init; }
    /// <summary>Forehead wrinkles for hairless cats (open strokes), else empty.</summary>
    public required PathData Wrinkles { get; init; }
    /// <summary>Fold line on folded ears (open strokes), else empty.</summary>
    public required PathData EarFoldLines { get; init; }

    public Vector2 BodyPivot { get; init; }
    public Vector2 BodyCenter { get; init; }
    /// <summary>Half width and half height of the torso.</summary>
    public Vector2 BodyHalf { get; init; }
    public Vector2 HeadPivot { get; init; }
    public Vector2 HeadCenter { get; init; }
    public float HeadRx { get; init; }
    public float HeadRy { get; init; }
    public Vector2 EarLeftPivot { get; init; }
    public Vector2 EarRightPivot { get; init; }
    public Vector2 EarLeftTip { get; init; }
    public Vector2 EarRightTip { get; init; }
    /// <summary>Where the front legs join the body (screen left / screen right).</summary>
    public Vector2 ShoulderScreenLeft { get; init; }
    public Vector2 ShoulderScreenRight { get; init; }
    public Vector2 TailBase { get; init; }
    public Vector2 EyeLeft { get; init; }
    public Vector2 EyeRight { get; init; }
    public float EyeRx { get; init; }
    public float EyeRy { get; init; }
    public Vector2 Nose { get; init; }
    public Vector2 BlushLeft { get; init; }
    public Vector2 BlushRight { get; init; }
    public bool HasInnerEars { get; init; } = true;

    /// <summary>Where sleeping Zs start (cat design units).</summary>
    public Vector2 ZOrigin => HeadCenter + new Vector2(HeadRx * 0.75f, -HeadRy * 0.9f);
    /// <summary>Where hearts start when petted.</summary>
    public Vector2 HeartOrigin => HeadCenter + new Vector2(0f, -HeadRy * 1.25f);

    /// <summary>A point on the head in head-relative units (-1..1 across the skull).</summary>
    public Vector2 OnHead(float fx, float fy) => HeadCenter + new Vector2(fx * HeadRx, fy * HeadRy);

    /// <summary>A point on the torso in body-relative units (-1..1).</summary>
    public Vector2 OnBody(float fx, float fy) => BodyCenter + new Vector2(fx * BodyHalf.X, fy * BodyHalf.Y);

    public static CatShapes Build(CatAppearance a)
    {
        float fur = a.Hairless ? 0f : Math.Clamp(a.FurLength, 0f, 1f);

        // ---- Body: one tall, soft bottle from the neck down; the head sits on it with no neck ---
        float bw = a.BodyWidth * (1f + 0.06f * fur);
        Vector2 B(float x, float y) => new(Cx + x * bw, y);
        var bodyPts = new List<Vector2>
        {
            B(0, 112), B(28, 115), B(40, 128), B(45, 150), B(49, 176), B(54, 204), B(52, 228), B(34, 239),
            B(0, 241), B(-34, 239), B(-52, 228), B(-54, 204), B(-49, 176), B(-45, 150), B(-40, 128), B(-28, 115),
        };
        var body = PathData.SmoothClosed(Fluff(bodyPts, new Vector2(Cx, 180), 4f * fur, p => p.Y > 140 && p.Y < 232).ToArray());
        var bellyPts = new List<Vector2>
        {
            B(0, 132), B(12, 138), B(17, 158), B(15, 184), B(0, 198), B(-15, 184), B(-17, 158), B(-12, 138),
        };
        var belly = PathData.SmoothClosed(Fluff(bellyPts, new Vector2(Cx, 160), 4f * fur, p => p.Y < 160).ToArray());
        var hatches = new PathData();
        foreach (float sd in stackalloc[] { -1f, 1f })
        {
            Vector2 H(float x, float y) => B(sd * x, y);
            hatches.Append(PathData.Hatch(H(28, 156), H(31, 182), H(37, 210), 2.7f));
            hatches.Append(PathData.Hatch(H(39, 168), H(42, 190), H(46, 212), 2.4f));
        }

        // ---- Head: superellipse with soft cheeks; fur tufts on the lower half --------------
        var headCenter = new Vector2(Cx, 86);
        float hrx = 55f * a.HeadWidth, hry = 47f;
        var headPts = PathData.Superellipse(headCenter, hrx, hry, a.HeadRoundness, 40);
        for (int i = 0; i < headPts.Length; i++)
        {
            var d = headPts[i] - headCenter;
            float ny = d.Y / hry;
            float cheek = MathF.Max(0, 1 - MathF.Abs(ny - 0.45f) / 0.45f);
            headPts[i].X += MathF.Sign(d.X) * 3.5f * a.CheekPuff * cheek * cheek;
            if (ny > 0.75f) headPts[i].Y -= (ny - 0.75f) * 8f;
        }
        var head = PathData.SmoothClosed(Fluff(headPts.ToList(), headCenter, 4f * fur, p => p.Y > headCenter.Y + 6).ToArray());

        // ---- Ears (upright) ----------------------------------------------------------------
        float es = a.EarSize;
        bool folded = a.EarFold > 0.5f;
        float tipR = folded ? 11f : 8.5f / MathF.Max(0.3f, a.EarSharpness);
        Vector2 earOuterBase = new(Cx - 52f * a.HeadWidth, 72);
        Vector2 earInnerBase = new(Cx - 15f * a.HeadWidth, 46);
        Vector2 earBaseMid = (earOuterBase + earInnerBase) / 2f;
        Vector2 tipDir = folded ? new Vector2(-18f, -12f) : new Vector2(-8f, -38f);
        float tuft = a.EarTufts;
        Vector2 earTip = earBaseMid + tipDir * es + (folded ? Vector2.Zero : Vector2.Normalize(tipDir) * 3f * tuft);
        if (tuft > 0.2f && !folded) tipR = MathF.Min(tipR, 4f);
        Vector2 earBuried = earBaseMid + new Vector2(8f, 18f);

        var earLeft = RoundedPolygon(new[] { earOuterBase, earTip, earInnerBase, earBuried },
                                     new[] { 6f, tipR, 8f, 3f }, bulge: folded ? 0.12f : 0.05f);
        Vector2 innerCentroid = earBaseMid + (earTip - earBaseMid) * 0.32f;
        Vector2 Shrink(Vector2 p, float s) => innerCentroid + (p - innerCentroid) * s;
        var earInnerLeft = RoundedPolygon(
            new[] { Shrink(earOuterBase, 0.58f), Shrink(earTip, 0.6f), Shrink(earInnerBase, 0.58f) },
            new[] { 4f, tipR * 0.8f, 4f }, bulge: 0.04f);

        var mirror = Matrix3x2.CreateScale(-1, 1) * Matrix3x2.CreateTranslation(DesignSize, 0);
        var earRight = earLeft.Transformed(mirror);
        var earInnerRight = earInnerLeft.Transformed(mirror);

        var tufts = new PathData();
        if (tuft > 0.2f && !folded)
        {
            var dir = Vector2.Normalize(tipDir);
            var side = new Vector2(-dir.Y, dir.X);
            for (int k = -1; k <= 1; k++)
                tufts.MoveTo(earTip - dir * 2f).LineTo(earTip + dir * (7f + 4f * tuft) + side * (k * 2.5f));
            tufts.Append(tufts.Transformed(mirror));
        }

        var foldLines = new PathData();
        if (folded)
        {
            var a0 = earBaseMid + new Vector2(-2f, -2f);
            var a1 = earBaseMid + tipDir * es * 0.75f + new Vector2(5f, 3f);
            foldLines.MoveTo(a0).CubicTo(a0 + new Vector2(-3f, -5f), a1 + new Vector2(3f, -2f), a1);
            foldLines.Append(foldLines.Transformed(mirror));
        }

        // ---- Face ---------------------------------------------------------------------------
        float eyeDx = 22.5f * a.HeadWidth;
        var eyeL = new Vector2(Cx - eyeDx, 91);
        var eyeR = new Vector2(Cx + eyeDx, 91);
        var nose = new Vector2(Cx, 108 - a.NoseLift);
        float ms = a.MuzzleSize;
        float my = 115 - a.NoseLift * 0.6f;
        var muzzle = PathData.Ellipse(new Vector2(Cx - 7.5f * ms, my), 9.5f * ms, 7.5f * ms)
            .Append(PathData.Ellipse(new Vector2(Cx + 7.5f * ms, my), 9.5f * ms, 7.5f * ms));

        var wrinkles = new PathData();
        if (a.Hairless)
        {
            for (int i = 0; i < 3; i++)
            {
                float y = 58 + i * 5f, w = 14f - i * 2.5f;
                wrinkles.MoveTo(new Vector2(Cx - w, y + 2)).CubicTo(new Vector2(Cx - w / 2, y - 2), new Vector2(Cx + w / 2, y - 2), new Vector2(Cx + w, y + 2));
            }
        }

        return new CatShapes
        {
            Body = body,
            Bristle = Bristled(bodyPts, new Vector2(Cx, 180), 10f, p => p.Y > 112 && p.Y < 236),
            Hatches = hatches,
            Belly = belly,
            Head = head,
            Muzzle = muzzle,
            EarLeft = earLeft,
            EarRight = earRight,
            EarInnerLeft = earInnerLeft,
            EarInnerRight = earInnerRight,
            EarTufts = tufts,
            Wrinkles = wrinkles,
            EarFoldLines = foldLines,
            HasInnerEars = !folded,

            BodyPivot = new Vector2(Cx, 240),
            BodyCenter = new Vector2(Cx, 180),
            BodyHalf = new Vector2(48f * bw, 62f),
            HeadPivot = new Vector2(Cx, 130),
            HeadCenter = headCenter,
            HeadRx = hrx,
            HeadRy = hry,
            EarLeftPivot = earBaseMid,
            EarRightPivot = Vector2.Transform(earBaseMid, mirror),
            EarLeftTip = earTip,
            EarRightTip = Vector2.Transform(earTip, mirror),
            ShoulderScreenLeft = B(-19, 140),
            ShoulderScreenRight = B(19, 140),
            TailBase = B(40, 228),
            EyeLeft = eyeL,
            EyeRight = eyeR,
            EyeRx = 12.5f * a.EyeSize,
            EyeRy = 13.5f * a.EyeSize,
            Nose = nose,
            BlushLeft = new Vector2(Cx - 37 * a.HeadWidth, 106),
            BlushRight = new Vector2(Cx + 37 * a.HeadWidth, 106),
        };
    }

    /// <summary>
    /// Inserts outward tufts between outline points where <paramref name="where"/> holds:
    /// after smoothing they read as soft locks of long fur.
    /// </summary>
    internal static List<Vector2> Fluff(List<Vector2> pts, Vector2 center, float amount, Func<Vector2, bool> where)
    {
        if (amount <= 0.01f) return pts;
        var r = new List<Vector2>(pts.Count * 2);
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            r.Add(a);
            var mid = (a + b) / 2f;
            if (!where(mid)) continue;
            var outDir = Vector2.Normalize(mid - center);
            // One soft lock per edge; alternate heights so it doesn't read as a saw blade.
            r.Add(mid + outDir * amount * (i % 2 == 0 ? 1f : 0.7f));
        }
        return r;
    }

    /// <summary>
    /// The outline with sharp tufts sticking out wherever <paramref name="where"/> holds; drawn
    /// behind the shape and grown outward, it reads as fur standing on end.
    /// </summary>
    public static PathData Bristled(List<Vector2> pts, Vector2 center, float length, Func<Vector2, bool> where)
    {
        var path = new PathData().MoveTo(pts[0]);
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            if (where((a + b) / 2f))
            {
                for (int k = 0; k < 3; k++)
                {
                    var tipAt = Vector2.Lerp(a, b, (k + 0.5f) / 3f);
                    float len = length * (k == 1 ? 1f : 0.7f) * (i % 2 == 0 ? 1f : 0.85f);
                    path.LineTo(tipAt + Vector2.Normalize(tipAt - center) * len);
                    path.LineTo(Vector2.Lerp(a, b, (k + 1f) / 3f));
                }
            }
            else
            {
                path.LineTo(b);
            }
        }
        return path.Close();
    }

    /// <summary>Polygon with rounded corners (per-corner radius) and slightly convex sides.</summary>
    public static PathData RoundedPolygon(ReadOnlySpan<Vector2> pts, ReadOnlySpan<float> radii, float bulge)
    {
        int n = pts.Length;
        var centroid = Vector2.Zero;
        foreach (var p in pts) centroid += p;
        centroid /= n;

        var entry = new Vector2[n];
        var exit = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 v = pts[i], prev = pts[(i - 1 + n) % n], next = pts[(i + 1) % n];
            float r = radii[i];
            entry[i] = v + Vector2.Normalize(prev - v) * MathF.Min(r, Vector2.Distance(prev, v) * 0.45f);
            exit[i] = v + Vector2.Normalize(next - v) * MathF.Min(r, Vector2.Distance(next, v) * 0.45f);
        }

        var path = new PathData().MoveTo(exit[0]);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector2 a = exit[i], b = entry[j];
            Vector2 mid = (a + b) / 2f;
            Vector2 dir = b - a;
            Vector2 normal = Vector2.Normalize(new Vector2(-dir.Y, dir.X));
            if (Vector2.Dot(normal, mid - centroid) < 0) normal = -normal;
            Vector2 off = normal * dir.Length() * bulge;
            path.CubicTo(a + dir / 3f + off, a + dir * (2f / 3f) + off, b);
            Vector2 v = pts[j];
            path.CubicTo(entry[j] + (v - entry[j]) * 0.55f, exit[j] + (v - exit[j]) * 0.55f, exit[j]);
        }
        return path.Close();
    }
}
