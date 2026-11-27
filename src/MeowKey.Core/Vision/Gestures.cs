using System.Numerics;

namespace MeowKey.Core.Vision;

public enum Gesture : byte { None, Wave, Lift, Startle }

/// <summary>
/// Reads hand movements from a tiny greyscale camera picture (frame differences only; nothing is
/// stored): a quick side-to-side wave, slow back-and-forth strokes (petting), a sweep upwards
/// (lifting the cat), and a sudden big movement after stillness (a fright).
/// </summary>
public sealed class GestureDetector
{
    private const int Threshold = 22;
    private readonly List<(double t, float m, Vector2 c)> _hist = new();
    private byte[]? _prev;
    private int _w, _h;
    private double _waveUntil, _liftUntil, _startleUntil, _petSeen = double.NegativeInfinity;

    /// <summary>Fraction of the picture that moved in the last frame.</summary>
    public float Motion { get; private set; }

    /// <summary>A hand is stroking back and forth slowly, like petting.</summary>
    public bool Petting { get; private set; }

    public Gesture Feed(ReadOnlySpan<byte> gray, int w, int h, double t)
    {
        if (_prev is null || _w != w || _h != h)
        {
            _prev = gray.ToArray();
            _w = w;
            _h = h;
            return Gesture.None;
        }
        int count = 0;
        float sx = 0f, sy = 0f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (Math.Abs(gray[i] - _prev[i]) <= Threshold) continue;
                count++;
                sx += x;
                sy += y;
            }
        gray.CopyTo(_prev);
        float m = count / (float)(w * h);
        Motion = m;
        var c = count > 0 ? new Vector2(sx / count / w, sy / count / h) : new Vector2(0.5f);
        _hist.Add((t, m, c));
        _hist.RemoveAll(e => t - e.t > 3.0);

        // Sudden: a big change right after a still moment.
        float before = 0f;
        int nb = 0;
        foreach (var e in _hist) if (t - e.t > 0.25 && t - e.t < 1.5) { before += e.m; nb++; }
        if (m > 0.4f && nb >= 3 && before / nb < 0.04f && t > _startleUntil)
        {
            _startleUntil = t + 4.0;
            return Gesture.Startle;
        }

        // Back-and-forth movement of a moderate area: fast is a wave, slow is petting.
        var moving = _hist.Where(e => e.m is > 0.008f and < 0.45f).ToList();
        int rx = Reversals(moving.Where(e => t - e.t < 1.6).Select(e => (e.t, e.c.X)).ToList(), 0.05f, out double ix);
        if (rx >= 3 && ix < 0.45 && t > _waveUntil)
        {
            _waveUntil = t + 3.0;
            return Gesture.Wave;
        }
        var slow = moving.Where(e => t - e.t < 3.0).ToList();
        int sxr = Reversals(slow.Select(e => (e.t, e.c.X)).ToList(), 0.08f, out double six);
        int syr = Reversals(slow.Select(e => (e.t, e.c.Y)).ToList(), 0.08f, out double siy);
        if ((sxr >= 3 && six is >= 0.45 and <= 1.4) || (syr >= 3 && siy is >= 0.45 and <= 1.4)) _petSeen = t;
        Petting = t - _petSeen < 1.0;

        // A sweep upwards (smaller y is higher in the picture).
        var recent = moving.Where(e => t - e.t < 0.8).ToList();
        if (recent.Count >= 4 && t > _liftUntil)
        {
            float rise = recent[0].c.Y - recent[^1].c.Y;
            bool steady = true;
            for (int i = 1; i < recent.Count; i++) if (recent[i].c.Y > recent[i - 1].c.Y + 0.05f) steady = false;
            if (rise > 0.3f && steady)
            {
                _liftUntil = t + 3.0;
                return Gesture.Lift;
            }
        }
        return Gesture.None;
    }

    /// <summary>Direction changes bigger than <paramref name="amp"/>, and the mean time between them.</summary>
    private static int Reversals(List<(double t, float v)> s, float amp, out double meanInterval)
    {
        meanInterval = double.MaxValue;
        if (s.Count < 3) return 0;
        int dir = 0;
        float ext = s[0].v;
        double extT = s[0].t;
        var turns = new List<double>();
        foreach (var (t, v) in s)
        {
            if (dir == 0)
            {
                if (v - ext > amp) { dir = 1; ext = v; extT = t; }
                else if (ext - v > amp) { dir = -1; ext = v; extT = t; }
            }
            else if (dir == 1)
            {
                if (v > ext) { ext = v; extT = t; }
                else if (ext - v > amp) { turns.Add(extT); dir = -1; ext = v; extT = t; }
            }
            else
            {
                if (v < ext) { ext = v; extT = t; }
                else if (v - ext > amp) { turns.Add(extT); dir = 1; ext = v; extT = t; }
            }
        }
        if (turns.Count >= 2)
        {
            double sum = 0;
            for (int i = 1; i < turns.Count; i++) sum += turns[i] - turns[i - 1];
            meanInterval = sum / (turns.Count - 1);
        }
        return turns.Count;
    }
}
