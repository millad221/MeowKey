using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Imaging;

/// <summary>
/// Turns a photo of someone's own cat into a cartoon look for the character: the fur colours,
/// white markings and coat pattern are read from the picture, the drawing stays our own style.
/// Runs entirely on this computer; the photo is never stored or sent anywhere.
/// </summary>
public static class PetPhoto
{
    private const int MaxSamples = 9000;

    /// <summary>A colour group found in the photo; Share is its fraction of the cat.</summary>
    public readonly record struct Swatch(RgbaColor Color, float Share);

    public sealed record Result(CatAppearance Look, IReadOnlyList<Swatch> Colors, bool EyesFound);

    /// <param name="bgra">32-bit BGRA pixels, rows <paramref name="stride"/> bytes apart.</param>
    /// <param name="basis">Body shape and accessories to keep (only coat and colours change).</param>
    public static Result Analyze(ReadOnlySpan<byte> bgra, int width, int height, int stride, CatAppearance basis) =>
        Analyze(bgra, width, height, stride, basis, null, null);

    /// <param name="face">Box around the cat's face (0..1 of the picture), from the top of the head to the chin.</param>
    /// <param name="eye">A point on one eye (0..1 of the picture), for the exact eye colour.</param>
    public static Result Analyze(ReadOnlySpan<byte> bgra, int width, int height, int stride, CatAppearance basis, RectF? face, Vector2? eye)
    {
        if (width < 8 || height < 8) return new Result(basis, Array.Empty<Swatch>(), false);

        // ---- Sample: a grid over the picture -------------------------------------------
        int step = Math.Max(1, (int)MathF.Sqrt(width * (float)height / MaxSamples));
        int gw = (width + step - 1) / step, gh = (height + step - 1) / step;
        var lab = new Vector3[gw * gh];
        var where = new Vector2[gw * gh];
        int n = 0;
        for (int y = 0; y < height; y += step)
            for (int x = 0; x < width; x += step)
            {
                int o = y * stride + x * 4;
                var c = new RgbaColor(bgra[o + 2] / 255f, bgra[o + 1] / 255f, bgra[o] / 255f);
                lab[n] = ToLab(c);
                where[n] = new Vector2((x + 0.5f) / width * 2f - 1f, (y + 0.5f) / height * 2f - 1f);
                n++;
            }
        lab = lab[..n];
        where = where[..n];

        // ---- Background: whatever dominates the picture's border -------------------------
        var border = new List<Vector3>();
        for (int i = 0; i < n; i++)
            if (MathF.Max(MathF.Abs(where[i].X), MathF.Abs(where[i].Y)) > 0.86f) border.Add(lab[i]);
        var bg = KMeans(border, 3, 11).Where(c => c.share > 0.18f).Select(c => c.center).ToList();

        var subject = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var p = where[i];
            if (p.X * p.X / 0.72f + p.Y * p.Y / 0.8f > 1f) continue;
            bool isBg = false;
            foreach (var b in bg) if (Vector3.Distance(lab[i], b) < 16f) { isBg = true; break; }
            if (!isBg) subject.Add(i);
        }
        int central = 0;
        for (int i = 0; i < n; i++) if (where[i].X * where[i].X / 0.72f + where[i].Y * where[i].Y / 0.8f <= 1f) central++;
        // When the cat matches its background, fall back to the middle of the picture.
        if (subject.Count < central * 0.15f)
        {
            subject.Clear();
            for (int i = 0; i < n; i++) if (where[i].X * where[i].X / 0.36f + where[i].Y * where[i].Y / 0.4f <= 1f) subject.Add(i);
        }

        // ---- Eyes: a small, saturated patch unlike the fur, high in the picture -----------
        var furLab = subject.Select(i => lab[i]).ToList();
        var groups = Merge(KMeans(furLab, 6, 23), 13f).Where(g => g.share >= 0.035f).ToList();
        if (groups.Count == 0) return new Result(basis, Array.Empty<Swatch>(), false);
        float total = groups.Sum(g => g.share);
        groups = groups.Select(g => (g.center, share: g.share / total)).OrderByDescending(g => g.share).ToList();
        var eyes = FindEyes(lab, where, subject, groups);

        // ---- Coat --------------------------------------------------------------------------
        var look = Classify(groups, subject, lab, gw, basis);
        if (eyes is { } e) look = look with { Iris = e, IrisRight = null };
        look = look with { PatternSeed = (int)(Rng.Hash((uint)(groups.Count * 7919 + (int)(groups[0].center.X * 101))) % 100000) };

        bool eyesFound = eyes.HasValue;
        if (face is { W: > 0.02f, H: > 0.02f } f)
        {
            var img = new Img(bgra.ToArray(), width, height, stride);
            var furTone = ToLab(look.Fur);
            var marks = new List<PhotoMark>();
            if (eye is { } ep && img.EyeColor(ep, f.W) is { } iris)
            {
                look = look with { Iris = iris, IrisRight = null };
                eyesFound = true;
            }
            var e1 = eye is { } pe ? new Vector2(Math.Clamp((pe.X - f.X) / f.W, 0.1f, 0.9f), Math.Clamp((pe.Y - f.Y) / f.H, 0.15f, 0.8f)) : new Vector2(0.3f, 0.45f);
            var e2 = new Vector2(1f - e1.X, e1.Y);
            bool FaceCell(float u, float v)
            {
                float du = (u - 0.5f) / 0.5f, dv = (v - 0.5f) / 0.5f;
                if (du * du + dv * dv > 1.02f) return false;
                // The cartoon draws its own eyes, nose and mouth here.
                if (Vector2.Distance(new(u, v), e1) < 0.1f || Vector2.Distance(new(u, v), e2) < 0.1f) return false;
                return Vector2.Distance(new(u, v), new(0.5f, 0.68f)) >= 0.08f && Vector2.Distance(new(u, v), new(0.5f, 0.8f)) >= 0.06f;
            }
            marks.AddRange(Regions(img, f, MarkPart.Head, furTone, bg, FaceCell, (u, v) => new Vector2((u * 2f - 1f) * 1.04f, -1.1f + v * 2.08f)));
            var body = Clip(new RectF(f.X - 0.3f * f.W, f.Y + f.H, f.W * 1.6f, f.H * 1.5f));
            if (body is { } b)
                marks.AddRange(Regions(img, b, MarkPart.Body, furTone, bg, (_, _) => true, (u, v) => new Vector2((u * 2f - 1f) * 1.05f, -1.05f + v * 2.1f)));
            look = look with { PhotoMarks = marks };
        }

        var swatches = groups.Select(g => new Swatch(FromLab(g.center), g.share)).ToList();
        return new Result(look, swatches, eyesFound);
    }

    private static CatAppearance Classify(List<(Vector3 center, float share)> groups, List<int> subject, Vector3[] lab,
                                          int gw, CatAppearance basis)
    {
        static bool IsWhite(Vector3 c) => c.X > 78f && Chroma(c) < 14f;
        static bool IsDark(Vector3 c) => c.X < 30f;
        static bool IsOrange(Vector3 c) => Chroma(c) > 18f && c.X is > 38f and < 88f && Hue(c) is > 25f and < 85f;

        float white = groups.Where(g => IsWhite(g.center)).Sum(g => g.share);
        var colored = groups.Where(g => !IsWhite(g.center)).ToList();
        var whiteColor = groups.Where(g => IsWhite(g.center)).Select(g => (Vector3?)g.center).FirstOrDefault();
        var W = whiteColor is { } wc ? Lighten(FromLab(wc), 0.35f) : RgbaColor.FromHex("#FFFDF8");

        CoatKind coat;
        Vector3 fur, pattern, second;
        if (colored.Count == 0 || white > 0.82f)
        {
            // An all-white cat.
            coat = CoatKind.Solid;
            fur = whiteColor ?? groups[0].center;
            pattern = Shade(fur, -14f);
            second = pattern;
        }
        else
        {
            fur = colored[0].center;
            pattern = Shade(fur, -22f);
            second = colored.Count > 1 ? colored[1].center : pattern;
            var others = colored.Skip(1).Where(g => g.share > 0.07f).ToList();
            var orange = colored.Where(g => IsOrange(g.center) && g.share > 0.07f).Select(g => (Vector3?)g.center).FirstOrDefault();
            var dark = colored.Where(g => IsDark(g.center) && g.share > 0.07f).Select(g => (Vector3?)g.center).FirstOrDefault();

            var main = fur;
            var tones = others.Where(g => SameFamily(g.center, main)).ToList();
            if (tones.Count > 0 && Striped(subject, lab, gw, fur, tones[0].center))
            {
                // Two shades of one colour woven together: a tabby.
                coat = CoatKind.Mackerel;
                var tone = tones[0].center;
                (fur, pattern) = fur.X >= tone.X ? (fur, tone) : (tone, fur);
            }
            else if (orange is { } o && dark is { } d && white > 0.08f)
            {
                coat = CoatKind.Calico;
                fur = o;
                second = d;
            }
            else if (orange is { } o2 && dark is { } d2)
            {
                coat = CoatKind.Tortie;
                fur = d2;
                pattern = o2;
            }
            else if (white > 0.62f)
            {
                coat = CoatKind.Van;
            }
            else if (white > 0.34f)
            {
                coat = CoatKind.Bicolor;
            }
            else if (white > 0.12f)
            {
                coat = IsDark(fur) ? CoatKind.Tuxedo : CoatKind.WhiteBelly;
            }
            else
            {
                coat = CoatKind.Solid;
            }
        }

        var furC = Lighten(FromLab(fur), 0.08f);
        bool darkCat = CatRandomizer.Luminance(furC) < 0.25f;
        var belly = whiteColor.HasValue ? W : furC.Mix(W, darkCat ? 0.25f : 0.6f);
        return basis with
        {
            Coat = coat,
            Fur = furC,
            PatternColor = FromLab(pattern),
            Secondary = FromLab(second),
            White = W,
            Belly = belly,
            Outline = darkCat ? RgbaColor.FromHex("#141011") : CatAppearance.Default.Outline,
            Nose = darkCat ? RgbaColor.FromHex("#4A3A3A") : IsOrange(fur) ? RgbaColor.FromHex("#EE8A86") : RgbaColor.FromHex("#D89A9E"),
            InnerEar = darkCat ? RgbaColor.FromHex("#4A3F48") : CatAppearance.Default.InnerEar,
            Hairless = false,
        };
    }

    /// <summary>Two colours of the same family (hue or greyness), one clearly lighter.</summary>
    private static bool SameFamily(Vector3 a, Vector3 b)
    {
        if (MathF.Abs(a.X - b.X) < 10f) return false;
        if (Chroma(a) < 12f && Chroma(b) < 12f) return true;
        float dh = MathF.Abs(Hue(a) - Hue(b));
        return MathF.Min(dh, 360f - dh) < 30f;
    }

    /// <summary>Whether the two tones alternate a lot across the coat (stripes) rather than lying in big patches.</summary>
    private static bool Striped(List<int> subject, Vector3[] lab, int gw, Vector3 a, Vector3 b)
    {
        var tag = new Dictionary<int, bool>(subject.Count);
        foreach (int i in subject)
        {
            float da = Vector3.Distance(lab[i], a), db = Vector3.Distance(lab[i], b);
            if (MathF.Min(da, db) < 22f) tag[i] = da < db;
        }
        int pairs = 0, changes = 0;
        foreach (var (i, t) in tag)
        {
            if (tag.TryGetValue(i + 1, out var r) && i % gw != gw - 1) { pairs++; if (r != t) changes++; }
            if (tag.TryGetValue(i + gw, out var d)) { pairs++; if (d != t) changes++; }
        }
        return pairs > 40 && changes / (float)pairs > 0.06f;
    }

    private static RgbaColor? FindEyes(Vector3[] lab, Vector2[] where, List<int> subject, List<(Vector3 center, float share)> groups)
    {
        var picks = new List<Vector3>();
        foreach (int i in subject)
        {
            var c = lab[i];
            if (where[i].Y > 0.15f || Chroma(c) < 22f || c.X < 30f) continue;
            float h = Hue(c);
            bool eyeHue = h is > 70f and < 260f;      // yellow-green through blue; orange fur is excluded
            if (!eyeHue) continue;
            bool unlikeFur = groups.All(g => g.share < 0.12f || Vector3.Distance(g.center, c) > 28f);
            if (unlikeFur) picks.Add(c);
        }
        if (picks.Count < Math.Max(4, subject.Count / 400)) return null;
        var mean = picks.Aggregate(Vector3.Zero, (s, v) => s + v) / picks.Count;
        // Photos mute colours; a cartoon eye reads better a little brighter and richer.
        mean.X = Math.Clamp(mean.X + 10f, 45f, 82f);
        mean.Y *= 1.25f;
        mean.Z *= 1.25f;
        return FromLab(mean);
    }

    // ======================================================================================
    // Markings traced from the photo
    // ======================================================================================

    private sealed class Img(byte[] px, int w, int h, int stride)
    {
        /// <summary>Lab colour around a point (0..1 of the picture), averaged over a few pixels.</summary>
        public Vector3 Lab(float u, float v, int r = 1)
        {
            int cx = Math.Clamp((int)(u * w), 0, w - 1), cy = Math.Clamp((int)(v * h), 0, h - 1);
            Vector3 sum = default;
            int n = 0;
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(w - 1, cx + r); x++)
                {
                    int o = y * stride + x * 4;
                    sum += ToLab(new RgbaColor(px[o + 2] / 255f, px[o + 1] / 255f, px[o] / 255f));
                    n++;
                }
            return sum / Math.Max(1, n);
        }

        /// <summary>The iris colour around a clicked point: coloured pixels, not the pupil or the shine.</summary>
        public RgbaColor? EyeColor(Vector2 at, float faceW)
        {
            int rad = Math.Max(2, (int)(faceW * w * 0.035f));
            int cx = (int)(at.X * w), cy = (int)(at.Y * h);
            Vector3 sum = default;
            int n = 0;
            for (int y = cy - rad; y <= cy + rad; y++)
                for (int x = cx - rad; x <= cx + rad; x++)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h || (x - cx) * (x - cx) + (y - cy) * (y - cy) > rad * rad) continue;
                    var l = Lab((x + 0.5f) / w, (y + 0.5f) / h, 0);
                    if (l.X < 22f || l.X > 92f || Chroma(l) < 8f) continue;
                    sum += l;
                    n++;
                }
            if (n < 3) return null;
            var m = sum / n;
            m.X = Math.Clamp(m.X + 6f, 40f, 85f);
            m.Y *= 1.15f;
            m.Z *= 1.15f;
            return FromLab(m);
        }
    }

    private static RectF? Clip(RectF r)
    {
        float x0 = Math.Clamp(r.X, 0f, 1f), y0 = Math.Clamp(r.Y, 0f, 1f), x1 = Math.Clamp(r.Right, 0f, 1f), y1 = Math.Clamp(r.Bottom, 0f, 1f);
        return x1 - x0 > 0.05f && y1 - y0 > 0.05f ? new RectF(x0, y0, x1 - x0, y1 - y0) : null;
    }

    /// <summary>
    /// Posterizes a region of the photo into a few colours and traces every patch that differs
    /// from the main fur into smooth outlines, in the part's own -1..1 units.
    /// </summary>
    private static List<PhotoMark> Regions(Img img, RectF r, MarkPart part, Vector3 furLab, List<Vector3> background,
                                           Func<float, float, bool> include, Func<float, float, Vector2> map)
    {
        const int G = 48;
        var cells = new Vector3[G * G];
        var valid = new bool[G * G];
        var pts = new List<Vector3>();
        for (int gy = 0; gy < G; gy++)
            for (int gx = 0; gx < G; gx++)
            {
                float u = (gx + 0.5f) / G, v = (gy + 0.5f) / G;
                if (!include(u, v)) continue;
                var c = img.Lab(r.X + u * r.W, r.Y + v * r.H);
                bool isBg = false;
                foreach (var b in background) if (Vector3.Distance(c, b) < 12f) { isBg = true; break; }
                if (isBg) continue;
                cells[gy * G + gx] = c;
                valid[gy * G + gx] = true;
                pts.Add(c);
            }
        var result = new List<PhotoMark>();
        if (pts.Count < G * G / 10) return result;

        var groups = Merge(KMeans(pts, 5, 37), 14f).Where(g => g.share >= 0.03f).ToList();
        if (groups.Count < 2) return result;
        int baseIdx = 0;
        for (int i = 1; i < groups.Count; i++)
            if (Vector3.Distance(groups[i].center, furLab) < Vector3.Distance(groups[baseIdx].center, furLab)) baseIdx = i;

        var labels = new int[G * G];
        for (int i = 0; i < labels.Length; i++)
        {
            if (!valid[i]) { labels[i] = -1; continue; }
            int best = 0;
            float bd = float.MaxValue;
            for (int k = 0; k < groups.Count; k++)
            {
                float d = Vector3.Distance(cells[i], groups[k].center);
                if (d < bd) { bd = d; best = k; }
            }
            labels[i] = best;
        }
        Contours.Majority(labels, G, G, 1);
        int minCells = Math.Max(4, (int)(pts.Count * 0.006f));
        Contours.RemoveSmall(labels, G, G, minCells, baseIdx);

        for (int k = 0; k < groups.Count; k++)
        {
            if (k == baseIdx || Vector3.Distance(groups[k].center, groups[baseIdx].center) < 12f) continue;
            int count = 0;
            foreach (int l in labels) if (l == k) count++;
            if (count < minCells) continue;
            int kk = k;
            var loops = Contours.Trace((x, y) => labels[y * G + x] == kk, G, G, 0.7f);
            if (loops.Count == 0) continue;
            var mapped = loops.Select(loop => loop.Select(p => map(p.X / G, p.Y / G)).ToArray()).ToArray();
            result.Add(new PhotoMark(part, Lighten(FromLab(groups[k].center), 0.06f), mapped));
        }
        return result;
    }

    // ======================================================================================
    // Clustering
    // ======================================================================================

    private static List<(Vector3 center, float share)> KMeans(List<Vector3> pts, int k, uint seed)
    {
        var result = new List<(Vector3, float)>();
        if (pts.Count == 0) return result;
        k = Math.Min(k, pts.Count);
        var rng = new Rng(seed);
        var centers = new Vector3[k];
        centers[0] = pts[(int)(rng.NextUInt() % (uint)pts.Count)];
        var d2 = new float[pts.Count];
        for (int c = 1; c < k; c++)
        {
            float sum = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                float best = float.MaxValue;
                for (int j = 0; j < c; j++) best = MathF.Min(best, Vector3.DistanceSquared(pts[i], centers[j]));
                d2[i] = best;
                sum += best;
            }
            float r = rng.NextFloat() * sum;
            int pick = 0;
            for (; pick < pts.Count - 1 && r > d2[pick]; pick++) r -= d2[pick];
            centers[c] = pts[pick];
        }

        var assign = new int[pts.Count];
        var counts = new int[k];
        for (int iter = 0; iter < 14; iter++)
        {
            var sums = new Vector3[k];
            Array.Clear(counts);
            for (int i = 0; i < pts.Count; i++)
            {
                int best = 0;
                float bd = float.MaxValue;
                for (int j = 0; j < k; j++)
                {
                    float d = Vector3.DistanceSquared(pts[i], centers[j]);
                    if (d < bd) { bd = d; best = j; }
                }
                assign[i] = best;
                sums[best] += pts[i];
                counts[best]++;
            }
            for (int j = 0; j < k; j++) if (counts[j] > 0) centers[j] = sums[j] / counts[j];
        }
        for (int j = 0; j < k; j++)
            if (counts[j] > 0) result.Add((centers[j], counts[j] / (float)pts.Count));
        return result;
    }

    /// <summary>Joins groups closer than <paramref name="distance"/> (ΔE), weighted by size.</summary>
    private static List<(Vector3 center, float share)> Merge(List<(Vector3 center, float share)> groups, float distance)
    {
        var g = groups.OrderByDescending(x => x.share).ToList();
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int a = 0; a < g.Count && !merged; a++)
                for (int b = a + 1; b < g.Count && !merged; b++)
                {
                    if (Vector3.Distance(g[a].center, g[b].center) >= distance) continue;
                    float s = g[a].share + g[b].share;
                    g[a] = ((g[a].center * g[a].share + g[b].center * g[b].share) / s, s);
                    g.RemoveAt(b);
                    merged = true;
                }
        }
        return g;
    }

    // ======================================================================================
    // Colour space (sRGB ↔ CIE Lab, D65)
    // ======================================================================================

    private static float Chroma(Vector3 lab) => MathF.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);

    private static float Hue(Vector3 lab)
    {
        float h = MathF.Atan2(lab.Z, lab.Y) * 180f / MathF.PI;
        return h < 0f ? h + 360f : h;
    }

    private static Vector3 Shade(Vector3 lab, float dl) => lab with { X = Math.Clamp(lab.X + dl, 4f, 96f) };

    private static RgbaColor Lighten(RgbaColor c, float t) => c.Mix(new RgbaColor(1, 1, 1), t);

    public static Vector3 ToLab(RgbaColor c)
    {
        static float Lin(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        float r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
        float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
        float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
        float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
        static float F(float t) => t > 0.008856f ? MathF.Cbrt(t) : 7.787f * t + 16f / 116f;
        float fx = F(x), fy = F(y), fz = F(z);
        return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
    }

    public static RgbaColor FromLab(Vector3 lab)
    {
        float fy = (lab.X + 16f) / 116f, fx = fy + lab.Y / 500f, fz = fy - lab.Z / 200f;
        static float Inv(float t) => t * t * t > 0.008856f ? t * t * t : (t - 16f / 116f) / 7.787f;
        float x = Inv(fx) * 0.95047f, y = Inv(fy), z = Inv(fz) * 1.08883f;
        float r = 3.2406f * x - 1.5372f * y - 0.4986f * z;
        float g = -0.9689f * x + 1.8758f * y + 0.0415f * z;
        float b = 0.0557f * x - 0.2040f * y + 1.0570f * z;
        static float Gam(float v) => Math.Clamp(v <= 0.0031308f ? 12.92f * v : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f, 0f, 1f);
        return new RgbaColor(Gam(r), Gam(g), Gam(b));
    }
}
