using System.Numerics;

namespace MeowKey.Core.Cat;

public enum PathOp : byte { MoveTo, LineTo, CubicTo, Close }

/// <summary>For MoveTo/LineTo only P1 is used; for CubicTo P1,P2 are controls and P3 the end point.</summary>
public readonly record struct PathCmd(PathOp Op, Vector2 P1, Vector2 P2 = default, Vector2 P3 = default);

/// <summary>Renderer-independent vector path. Converted to Direct2D geometry by the app.</summary>
public sealed class PathData
{
    // Magic number for approximating a quarter circle with one cubic Bézier.
    private const float Kappa = 0.5522847f;

    public List<PathCmd> Commands { get; } = new();

    public bool IsClosed => Commands.Count > 0 && Commands[^1].Op == PathOp.Close;

    public PathData MoveTo(Vector2 p) { Commands.Add(new(PathOp.MoveTo, p)); return this; }
    public PathData LineTo(Vector2 p) { Commands.Add(new(PathOp.LineTo, p)); return this; }
    public PathData CubicTo(Vector2 c1, Vector2 c2, Vector2 p) { Commands.Add(new(PathOp.CubicTo, c1, c2, p)); return this; }
    public PathData Close() { Commands.Add(new(PathOp.Close, default)); return this; }

    /// <summary>Appends another path's commands (multi-figure paths).</summary>
    public PathData Append(PathData other) { Commands.AddRange(other.Commands); return this; }

    /// <summary>Closed Catmull-Rom spline through all points, as cubic Béziers.</summary>
    public static PathData SmoothClosed(ReadOnlySpan<Vector2> pts, float tension = 0.5f)
    {
        var p = new PathData();
        int n = pts.Length;
        if (n == 0) return p;
        p.MoveTo(pts[0]);
        float k = tension / 3f;
        for (int i = 0; i < n; i++)
        {
            Vector2 p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
            p.CubicTo(p1 + (p2 - p0) * k, p2 - (p3 - p1) * k, p2);
        }
        return p.Close();
    }

    /// <summary>Open Catmull-Rom spline through all points (end tangents mirror neighbours).</summary>
    public static PathData SmoothOpen(ReadOnlySpan<Vector2> pts, float tension = 0.5f)
    {
        var p = new PathData();
        int n = pts.Length;
        if (n == 0) return p;
        p.MoveTo(pts[0]);
        float k = tension / 3f;
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p1 = pts[i], p2 = pts[i + 1];
            Vector2 p0 = i > 0 ? pts[i - 1] : p1 - (p2 - p1);
            Vector2 p3 = i + 2 < n ? pts[i + 2] : p2 + (p2 - p1);
            p.CubicTo(p1 + (p2 - p0) * k, p2 - (p3 - p1) * k, p2);
        }
        return p;
    }

    /// <summary>Points on |x/rx|^n + |y/ry|^n = 1, starting at the top, clockwise (y down).</summary>
    public static Vector2[] Superellipse(Vector2 center, float rx, float ry, float n, int count)
    {
        var pts = new Vector2[count];
        float e = 2f / n;
        for (int i = 0; i < count; i++)
        {
            float a = -MathF.PI / 2f + 2f * MathF.PI * i / count;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            pts[i] = center + new Vector2(
                rx * MathF.Sign(c) * MathF.Pow(MathF.Abs(c), e),
                ry * MathF.Sign(s) * MathF.Pow(MathF.Abs(s), e));
        }
        return pts;
    }

    public static PathData Ellipse(Vector2 c, float rx, float ry)
    {
        float kx = rx * Kappa, ky = ry * Kappa;
        return new PathData()
            .MoveTo(c + new Vector2(0, -ry))
            .CubicTo(c + new Vector2(kx, -ry), c + new Vector2(rx, -ky), c + new Vector2(rx, 0))
            .CubicTo(c + new Vector2(rx, ky), c + new Vector2(kx, ry), c + new Vector2(0, ry))
            .CubicTo(c + new Vector2(-kx, ry), c + new Vector2(-rx, ky), c + new Vector2(-rx, 0))
            .CubicTo(c + new Vector2(-rx, -ky), c + new Vector2(-kx, -ry), c + new Vector2(0, -ry))
            .Close();
    }

    /// <summary>Smooth tapered capsule from a (radius ra) to b (radius rb) — used for arms.</summary>
    public static PathData Capsule(Vector2 a, Vector2 b, float ra, float rb)
    {
        var d = b - a;
        float len = d.Length();
        d = len > 1e-4f ? d / len : new Vector2(0, 1);
        var n = new Vector2(-d.Y, d.X);
        Span<Vector2> pts = stackalloc Vector2[14];
        int k = 0;
        // Semicircle around b (from +n through +d to -n), then around a (from -n through -d to +n).
        for (int i = 0; i <= 6; i++)
        {
            float t = MathF.PI * i / 6f;
            pts[k++] = b + (n * MathF.Cos(t) + d * MathF.Sin(t)) * rb;
        }
        for (int i = 0; i <= 6; i++)
        {
            float t = MathF.PI * i / 6f;
            pts[k++] = a + (-n * MathF.Cos(t) - d * MathF.Sin(t)) * ra;
        }
        return SmoothClosed(pts[..k], 0.45f);
    }

    /// <summary>
    /// A hand-drawn hatch line: a slim filled sliver along a quadratic curve a→c→b, widest in the
    /// middle and tapering to points at both ends.
    /// </summary>
    public static PathData Hatch(Vector2 a, Vector2 c, Vector2 b, float width)
    {
        const int n = 8;
        Span<Vector2> pts = stackalloc Vector2[2 * n];
        for (int i = 0; i < n; i++)
        {
            float t = (i + 0.5f) / n, u = 1f - t;
            var p = u * u * a + 2f * u * t * c + t * t * b;
            var tg = 2f * u * (c - a) + 2f * t * (b - c);
            tg = tg.LengthSquared() > 1e-8f ? Vector2.Normalize(tg) : new Vector2(0, 1);
            var nrm = new Vector2(-tg.Y, tg.X) * (width / 2f) * MathF.Pow(MathF.Sin(t * MathF.PI), 0.8f);
            pts[i] = p + nrm;
            pts[2 * n - 1 - i] = p - nrm;
        }
        var path = new PathData().MoveTo(a);
        foreach (var q in pts[..n]) path.LineTo(q);
        path.LineTo(b);
        foreach (var q in pts[n..]) path.LineTo(q);
        return SmoothClosedThrough(path);
    }

    private static PathData SmoothClosedThrough(PathData poly)
    {
        var pts = new Vector2[poly.Commands.Count];
        for (int i = 0; i < pts.Length; i++) pts[i] = poly.Commands[i].P1;
        return SmoothClosed(pts, 0.4f);
    }

    /// <summary>Elbow point of a limb: the midpoint pushed sideways by <paramref name="bend"/> (+ = to the right of shoulder→wrist when it points down).</summary>
    public static Vector2 LimbElbow(Vector2 shoulder, Vector2 wrist, float bend)
    {
        var d = wrist - shoulder;
        float len = d.Length();
        d = len > 1e-4f ? d / len : new Vector2(0, 1);
        return (shoulder + wrist) / 2f + new Vector2(-d.Y, d.X) * -bend;
    }

    /// <summary>
    /// A soft, bent limb from shoulder to wrist: the spine is a curve through the elbow, the
    /// thickness tapers from <paramref name="rShoulder"/> to <paramref name="rWrist"/> with rounded ends.
    /// A <paramref name="taper"/> above 1 thins the limb quickly after a broad base, so it reads as
    /// growing out of the body rather than as a tube.
    /// </summary>
    public static PathData Limb(Vector2 shoulder, Vector2 wrist, float bend, float rShoulder, float rWrist,
                                float taper = 1f, float bulge = 0.9f)
    {
        var elbow = LimbElbow(shoulder, wrist, bend);
        var ctrl = 2f * elbow - (shoulder + wrist) / 2f;   // quadratic control point so the curve passes the elbow
        const int n = 8;
        Span<Vector2> spine = stackalloc Vector2[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n, u = 1f - t;
            spine[i] = u * u * shoulder + 2f * u * t * ctrl + t * t * wrist;
        }

        Vector2 Tangent(ReadOnlySpan<Vector2> s, int i) =>
            Vector2.Normalize(i == 0 ? s[1] - s[0] : i == n ? s[n] - s[n - 1] : s[i + 1] - s[i - 1]);
        float Radius(int i)
        {
            float t = i / (float)n;
            // A little fuller around the forearm reads as soft fur rather than a stick.
            return rWrist + (rShoulder - rWrist) * MathF.Pow(1f - t, taper) + bulge * MathF.Sin(t * MathF.PI);
        }

        Span<Vector2> pts = stackalloc Vector2[(n + 1) * 2 + 10];
        int k = 0;
        for (int i = 0; i <= n; i++)
        {
            var tg = Tangent(spine, i);
            pts[k++] = spine[i] + new Vector2(-tg.Y, tg.X) * Radius(i);
        }
        var te = Tangent(spine, n);
        var ne = new Vector2(-te.Y, te.X);
        for (int j = 1; j <= 4; j++)
        {
            float a = MathF.PI * j / 5f;
            pts[k++] = spine[n] + (ne * MathF.Cos(a) + te * MathF.Sin(a)) * Radius(n);
        }
        for (int i = n; i >= 0; i--)
        {
            var tg = Tangent(spine, i);
            pts[k++] = spine[i] - new Vector2(-tg.Y, tg.X) * Radius(i);
        }
        var ts = Tangent(spine, 0);
        var ns = new Vector2(-ts.Y, ts.X);
        for (int j = 1; j <= 4; j++)
        {
            float a = MathF.PI * j / 5f;
            pts[k++] = spine[0] + (-ns * MathF.Cos(a) - ts * MathF.Sin(a)) * Radius(0);
        }
        return SmoothClosed(pts[..k], 0.45f);
    }

    public (Vector2 min, Vector2 max) Bounds()
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var c in Commands)
        {
            switch (c.Op)
            {
                case PathOp.MoveTo:
                case PathOp.LineTo:
                    min = Vector2.Min(min, c.P1); max = Vector2.Max(max, c.P1);
                    break;
                case PathOp.CubicTo:
                    min = Vector2.Min(min, Vector2.Min(c.P1, Vector2.Min(c.P2, c.P3)));
                    max = Vector2.Max(max, Vector2.Max(c.P1, Vector2.Max(c.P2, c.P3)));
                    break;
            }
        }
        return (min, max);
    }

    public PathData Transformed(Matrix3x2 m)
    {
        var r = new PathData();
        foreach (var c in Commands)
            r.Commands.Add(c.Op == PathOp.Close
                ? c
                : new PathCmd(c.Op, Vector2.Transform(c.P1, m), Vector2.Transform(c.P2, m), Vector2.Transform(c.P3, m)));
        return r;
    }
}
