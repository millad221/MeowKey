using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowKey.Core.Audio;

/// <summary>Radix-2 FFT and the mel-cepstrum used to compare spoken words.</summary>
public static class Dsp
{
    public const int Rate = 16000;
    private const int Frame = 400, Hop = 160, NFft = 512, Mels = 26, Coeffs = 12;
    private static readonly float[] Window = Hamming(Frame);
    private static readonly float[][] Filters = MelFilters();

    /// <summary>In-place complex FFT (length must be a power of two).</summary>
    public static void Fft(Span<float> re, Span<float> im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            float ang = -2f * MathF.PI / len;
            float wr = MathF.Cos(ang), wi = MathF.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1f, ci = 0f;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    float nr = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr;
                    cr = nr;
                }
            }
        }
    }

    /// <summary>12 mel-cepstral coefficients per 10 ms, mean-normalized (so loudness and mic colour matter less).</summary>
    public static float[][] Mfcc(ReadOnlySpan<float> s)
    {
        int frames = s.Length < Frame ? 0 : 1 + (s.Length - Frame) / Hop;
        var result = new float[frames][];
        Span<float> re = stackalloc float[NFft], im = stackalloc float[NFft], mel = stackalloc float[Mels];
        for (int f = 0; f < frames; f++)
        {
            re.Clear(); im.Clear();
            int o = f * Hop;
            for (int i = 0; i < Frame; i++)
            {
                float pre = s[o + i] - (o + i > 0 ? 0.97f * s[o + i - 1] : 0f);
                re[i] = pre * Window[i];
            }
            Fft(re, im);
            for (int m = 0; m < Mels; m++)
            {
                float e = 1e-8f;
                var w = Filters[m];
                for (int k = 0; k < w.Length; k++) if (w[k] > 0f) e += w[k] * (re[k] * re[k] + im[k] * im[k]);
                mel[m] = MathF.Log(e);
            }
            var c = new float[Coeffs];
            for (int k = 0; k < Coeffs; k++)
            {
                float sum = 0f;
                for (int m = 0; m < Mels; m++) sum += mel[m] * MathF.Cos(MathF.PI * (k + 1) * (m + 0.5f) / Mels);
                c[k] = sum;
            }
            result[f] = c;
        }
        if (frames > 0)
            for (int k = 0; k < Coeffs; k++)
            {
                float mean = 0f;
                foreach (var c in result) mean += c[k];
                mean /= frames;
                foreach (var c in result) c[k] -= mean;
            }
        return result;
    }

    /// <summary>Dynamic time warping distance between two feature sequences, per step of the path.</summary>
    public static float Dtw(float[][] a, float[][] b)
    {
        int n = a.Length, m = b.Length;
        if (n == 0 || m == 0) return float.MaxValue;
        int band = Math.Max(Math.Abs(n - m), Math.Max(n, m) / 3) + 2;
        var prev = new float[m + 1];
        var cur = new float[m + 1];
        Array.Fill(prev, float.MaxValue);
        prev[0] = 0f;
        for (int i = 1; i <= n; i++)
        {
            Array.Fill(cur, float.MaxValue);
            int lo = Math.Max(1, i * m / n - band), hi = Math.Min(m, i * m / n + band);
            for (int j = lo; j <= hi; j++)
            {
                float d = 0f;
                var x = a[i - 1];
                var y = b[j - 1];
                for (int k = 0; k < x.Length; k++) { float t = x[k] - y[k]; d += t * t; }
                d = MathF.Sqrt(d);
                float best = MathF.Min(prev[j - 1], MathF.Min(prev[j], cur[j - 1]));
                cur[j] = best == float.MaxValue ? float.MaxValue : best + d;
            }
            (prev, cur) = (cur, prev);
        }
        return prev[m] == float.MaxValue ? float.MaxValue : prev[m] / (n + m);
    }

    private static float[] Hamming(int n)
    {
        var w = new float[n];
        for (int i = 0; i < n; i++) w[i] = 0.54f - 0.46f * MathF.Cos(2f * MathF.PI * i / (n - 1));
        return w;
    }

    private static float[][] MelFilters()
    {
        static float Mel(float f) => 2595f * MathF.Log10(1f + f / 700f);
        static float Hz(float m) => 700f * (MathF.Pow(10f, m / 2595f) - 1f);
        float lo = Mel(80f), hi = Mel(7600f);
        var edges = new float[Mels + 2];
        for (int i = 0; i < edges.Length; i++) edges[i] = Hz(lo + (hi - lo) * i / (Mels + 1)) * NFft / Rate;
        var f = new float[Mels][];
        for (int m = 0; m < Mels; m++)
        {
            f[m] = new float[NFft / 2 + 1];
            for (int k = 0; k <= NFft / 2; k++)
            {
                if (k >= edges[m] && k <= edges[m + 1]) f[m][k] = (k - edges[m]) / (edges[m + 1] - edges[m] + 1e-6f);
                else if (k > edges[m + 1] && k <= edges[m + 2]) f[m][k] = (edges[m + 2] - k) / (edges[m + 2] - edges[m + 1] + 1e-6f);
            }
        }
        return f;
    }
}

/// <summary>The owner's way of saying the cat's name, learned from a few examples.</summary>
public sealed class VoiceProfile
{
    public const int Dims = 12;
    /// <summary>Each example's features, frames × <see cref="Dims"/> flattened.</summary>
    public List<float[]> Examples { get; set; } = new();
    /// <summary>A heard word closer than this to the examples is the name.</summary>
    public float Threshold { get; set; }
    public float Seconds { get; set; }

    public bool IsTrained => Examples.Count >= 2 && Threshold > 0f;

    public float[][] Example(int i)
    {
        var flat = Examples[i];
        var r = new float[flat.Length / Dims][];
        for (int f = 0; f < r.Length; f++) r[f] = flat.AsSpan(f * Dims, Dims).ToArray();
        return r;
    }

    /// <summary>Learns from examples of the name; the threshold sits a little above how different they are from each other.</summary>
    public static VoiceProfile Learn(IReadOnlyList<float[][]> examples, float seconds)
    {
        var p = new VoiceProfile { Seconds = seconds };
        foreach (var e in examples) p.Examples.Add(e.SelectMany(f => f).ToArray());
        float sum = 0f;
        int n = 0;
        for (int i = 0; i < examples.Count; i++)
            for (int j = i + 1; j < examples.Count; j++) { sum += Dsp.Dtw(examples[i], examples[j]); n++; }
        p.Threshold = n > 0 ? sum / n * 1.3f + 0.6f : 0f;
        return p;
    }

    public bool Matches(float[][] heard, float seconds)
    {
        if (!IsTrained || seconds < Seconds * 0.55f || seconds > Seconds * 1.8f) return false;
        float best = float.MaxValue;
        for (int i = 0; i < Examples.Count; i++) best = MathF.Min(best, Dsp.Dtw(heard, Example(i)));
        return best <= Threshold;
    }

    public static VoiceProfile? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), VoiceJsonContext.Default.VoiceProfile) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, VoiceJsonContext.Default.VoiceProfile));
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VoiceProfile))]
internal sealed partial class VoiceJsonContext : JsonSerializerContext;

public enum HeardKind : byte { None, Word, Loud }

/// <summary>Something the microphone picked up.</summary>
public readonly record struct Heard(HeardKind Kind, float[][]? Features = null, float Seconds = 0f, float Strength = 0f);

/// <summary>
/// Listens to 16 kHz mono audio: finds spoken words (a burst of sound between pauses) and sudden
/// loud noises. Audio is kept only for the word being spoken, in memory, and dropped right after.
/// </summary>
public sealed class VoiceListener
{
    private const int Step = 160;                 // 10 ms
    private const float MinWord = 0.25f, MaxWord = 1.8f;
    private readonly List<float> _word = new();
    private readonly float[] _step = new float[Step];
    private int _filled, _quiet, _calmSteps;
    private float _floor = 0.004f;
    private bool _speaking;

    /// <param name="samples">Signed 16-bit PCM at 16 kHz.</param>
    public void Feed(ReadOnlySpan<short> samples, List<Heard> into)
    {
        foreach (short v in samples)
        {
            _step[_filled++] = v / 32768f;
            if (_filled < Step) continue;
            _filled = 0;
            Process(into);
        }
    }

    private void Process(List<Heard> into)
    {
        float e = 0f;
        foreach (float x in _step) e += x * x;
        float rms = MathF.Sqrt(e / Step);

        // A sudden bang after calm.
        if (rms > 0.18f && rms > _floor * 25f && _calmSteps >= 30)
            into.Add(new Heard(HeardKind.Loud, Strength: Math.Clamp(rms / 0.5f, 0.4f, 1f)));
        _calmSteps = rms < _floor * 4f ? _calmSteps + 1 : 0;

        bool loud = rms > MathF.Max(_floor * 3.5f, 0.012f);
        if (!_speaking)
        {
            _floor += (MathF.Min(rms, _floor * 3f) - _floor) * 0.02f;
            _floor = Math.Clamp(_floor, 0.0005f, 0.05f);
            if (!loud) return;
            _speaking = true;
            _quiet = 0;
            _word.Clear();
        }
        _word.AddRange(_step);
        _quiet = loud ? 0 : _quiet + 1;
        if (_word.Count > MaxWord * Dsp.Rate * 1.5f) { _speaking = false; _word.Clear(); return; }
        if (_quiet < 25) return;   // a quarter of a second of quiet ends the word

        _speaking = false;
        int keep = _word.Count - _quiet * Step;
        float seconds = keep / (float)Dsp.Rate;
        if (seconds >= MinWord && seconds <= MaxWord)
            into.Add(new Heard(HeardKind.Word, Dsp.Mfcc(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_word)[..keep]), seconds));
        _word.Clear();
    }
}
