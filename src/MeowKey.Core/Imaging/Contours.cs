using System.Numerics;

namespace MeowKey.Core.Imaging;

/// <summary>Grid clean-up and outline tracing for turning colour regions into smooth vector shapes.</summary>
public static class Contours
{
    /// <summary>Each cell takes the most common label around it (removes speckle). -1 cells are left alone.</summary>
    public static void Majority(int[] labels, int w, int h, int passes = 2)
    {
        var tmp = new int[labels.Length];
        Span<int> counts = stackalloc int[16];
        for (int p = 0; p < passes; p++)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int self = labels[y * w + x];
                    if (self < 0) { tmp[y * w + x] = self; continue; }
                    counts.Clear();
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            int l = labels[yy * w + xx];
                            if (l >= 0 && l < 16) counts[l]++;
                        }
                    int best = self;
                    for (int l = 0; l < 16; l++) if (counts[l] > counts[best]) best = l;
                    tmp[y * w + x] = best;
                }
            Array.Copy(tmp, labels, labels.Length);
        }
    }

    /// <summary>Connected areas of a label smaller than <paramref name="minCells"/> become <paramref name="fill"/>.</summary>
    public static void RemoveSmall(int[] labels, int w, int h, int minCells, int fill)
    {
        var seen = new bool[labels.Length];
        var stack = new Stack<int>();
        var region = new List<int>();
        for (int i = 0; i < labels.Length; i++)
        {
            if (seen[i] || labels[i] < 0) continue;
            int l = labels[i];
            region.Clear();
            stack.Push(i);
            seen[i] = true;
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                region.Add(c);
                int x = c % w, y = c / w;
                Visit(x - 1, y); Visit(x + 1, y); Visit(x, y - 1); Visit(x, y + 1);
            }
            if (region.Count < minCells) foreach (int c in region) labels[c] = fill;

            void Visit(int x, int y)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) return;
                int k = y * w + x;
                if (seen[k] || labels[k] != l) return;
                seen[k] = true;
                stack.Push(k);
            }
        }
    }

    /// <summary>
    /// Outlines of the cells where <paramref name="inside"/> holds, as closed loops in grid units
    /// (cell corners at integers). Outer loops wind one way and holes the other, so a non-zero
    /// fill of all loops together reproduces the region with its holes.
    /// </summary>
    public static List<Vector2[]> Trace(Func<int, int, bool> inside, int w, int h, float simplify = 0.6f)
    {
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && inside(x, y);
        // Corner samples sit at cell centres; the padded border guarantees closed loops.
        var next = new Dictionary<(int, int), List<(int, int)>>();
        void Seg((int, int) a, (int, int) b)
        {
            if (!next.TryGetValue(a, out var la)) next[a] = la = new();
            if (!next.TryGetValue(b, out var lb)) next[b] = lb = new();
            la.Add(b);
            lb.Add(a);
        }
        for (int y = -1; y < h; y++)
            for (int x = -1; x < w; x++)
            {
                int tl = In(x, y) ? 8 : 0, tr = In(x + 1, y) ? 4 : 0, br = In(x + 1, y + 1) ? 2 : 0, bl = In(x, y + 1) ? 1 : 0;
                // Edge midpoints in doubled coordinates (so they stay integers).
                var T = (2 * x + 2, 2 * y + 1); var R = (2 * x + 3, 2 * y + 2);
                var B = (2 * x + 2, 2 * y + 3); var L = (2 * x + 1, 2 * y + 2);
                switch (tl | tr | br | bl)
                {
                    case 1: case 14: Seg(L, B); break;
                    case 2: case 13: Seg(B, R); break;
                    case 3: case 12: Seg(L, R); break;
                    case 4: case 11: Seg(T, R); break;
                    case 6: case 9: Seg(T, B); break;
                    case 7: case 8: Seg(L, T); break;
                    case 5: Seg(L, T); Seg(B, R); break;
                    case 10: Seg(L, B); Seg(T, R); break;
                }
            }

        var loops = new List<Vector2[]>();
        var used = new HashSet<((int, int), (int, int))>();
        foreach (var start in next.Keys)
        {
            foreach (var first in next[start])
            {
                if (used.Contains((start, first))) continue;
                var pts = new List<Vector2>();
                var prev = start;
                var cur = first;
                used.Add((start, first)); used.Add((first, start));
                pts.Add(new Vector2(start.Item1, start.Item2) / 2f);
                while (cur != start && pts.Count < 100000)
                {
                    pts.Add(new Vector2(cur.Item1, cur.Item2) / 2f);
                    (int, int)? step = null;
                    foreach (var n in next[cur])
                        if (n != prev && !used.Contains((cur, n))) { step = n; break; }
                    if (step is not { } s) break;
                    used.Add((cur, s)); used.Add((s, cur));
                    prev = cur;
                    cur = s;
                }
                if (pts.Count >= 4) loops.Add(Simplify(pts, simplify));
            }
        }

        // Even nesting depth winds positive, odd (holes) negative.
        for (int i = 0; i < loops.Count; i++)
        {
            int depth = 0;
            for (int j = 0; j < loops.Count; j++)
                if (j != i && Contains(loops[j], loops[i][0])) depth++;
            bool positive = Area(loops[i]) > 0f;
            if (positive != (depth % 2 == 0)) Array.Reverse(loops[i]);
        }
        loops.RemoveAll(l => l.Length < 3);
        return loops;
    }

    public static float Area(ReadOnlySpan<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Length; i++)
        {
            var q = p[(i + 1) % p.Length];
            a += p[i].X * q.Y - q.X * p[i].Y;
        }
        return a / 2f;
    }

    public static bool Contains(ReadOnlySpan<Vector2> poly, Vector2 pt)
    {
        bool c = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)
                && pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                c = !c;
        return c;
    }

    /// <summary>Ramer–Douglas–Peucker on a closed loop.</summary>
    private static Vector2[] Simplify(List<Vector2> pts, float eps)
    {
        if (pts.Count < 8 || eps <= 0f) return pts.ToArray();
        // Split at the point farthest from the first so both halves are open polylines.
        int far = 0;
        float fd = -1f;
        for (int i = 1; i < pts.Count; i++)
        {
            float d = Vector2.DistanceSquared(pts[0], pts[i]);
            if (d > fd) { fd = d; far = i; }
        }
        var keep = new bool[pts.Count];
        keep[0] = keep[far] = true;
        Rdp(pts, 0, far, eps, keep);
        Rdp(pts, far, pts.Count, eps, keep);
        var r = new List<Vector2>();
        for (int i = 0; i < pts.Count; i++) if (keep[i]) r.Add(pts[i]);
        return r.ToArray();
    }

    private static void Rdp(List<Vector2> p, int a, int b, float eps, bool[] keep)
    {
        if (b - a < 2) return;
        var pa = p[a];
        var pb = p[b % p.Count];
        var d = pb - pa;
        float len = d.Length();
        int idx = -1;
        float max = eps;
        for (int i = a + 1; i < b; i++)
        {
            var v = p[i] - pa;
            float dist = len < 1e-5f ? v.Length() : MathF.Abs(d.X * v.Y - d.Y * v.X) / len;
            if (dist > max) { max = dist; idx = i; }
        }
        if (idx < 0) return;
        keep[idx] = true;
        Rdp(p, a, idx, eps, keep);
        Rdp(p, idx, b, eps, keep);
    }
}
