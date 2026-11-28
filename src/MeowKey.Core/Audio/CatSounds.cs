using System.Buffers.Binary;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Audio;

/// <summary>
/// Cat sounds: real recordings for the meow, the purr and claws on the scratching post (see
/// Sounds/CREDITS.md), a synthesized snore and hiss. Everything is built as an in-memory WAV.
/// </summary>
public static class CatSounds
{
    private const int Rate = 22050;

    /// <summary>
    /// A folder where the user can put their own sounds (see <see cref="Names"/>); a file there
    /// replaces the built-in sound of the same name. Null = built-in sounds only.
    /// </summary>
    public static string? CustomFolder { get; set; }

    /// <summary>
    /// Every sound the cat can make: meow, purr and snore; claws on the post; the happy sound when
    /// stroked at the base of the tail; an angry growl (dirty litter box); a hiss (frightened).
    /// </summary>
    public static readonly string[] Names = ["meow", "purr", "snore", "scratch", "tailpet", "angry", "hiss"];
    /// <summary>Pitch variations of the one recorded meow, so it doesn't sound the same every time.</summary>
    public const int MeowCount = 3;

    /// <summary>The recorded meow, a little higher or lower each time.</summary>
    public static byte[] Meow(float volume, uint seed)
    {
        var rng = new Rng(seed);
        var (rate, src) = Recording("meow");
        float pitch = (seed % MeowCount) switch { 0 => 1f, 1 => 1.06f, _ => 0.95f } * rng.Range(0.99f, 1.01f);
        int n = (int)(src.Length / pitch);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float x = i * pitch;
            int k = (int)x;
            float f = x - k;
            float a = src[Math.Min(k, src.Length - 1)], b = src[Math.Min(k + 1, src.Length - 1)];
            buf[i] = a + (b - a) * f;
        }
        return ToWav(buf, volume, rate);
    }

    /// <summary>About ten seconds of a real purr; loops seamlessly.</summary>
    public static byte[] Purr(float volume)
    {
        var (rate, src) = Recording("purr");
        return ToWav(src, volume, rate);
    }

    /// <summary>The user's own file if there is a readable one, else the bundled recording.</summary>
    private static (int rate, float[] samples) Recording(string name) => Custom(name) ?? Bundled(name);

    private static (int rate, float[] samples) Bundled(string name)
    {
        using var stream = typeof(CatSounds).Assembly.GetManifestResourceStream("MeowKey.Sounds." + name)
                           ?? throw new InvalidOperationException("Missing sound " + name);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return ReadWav(data) ?? throw new InvalidDataException("No audio in " + name);
    }

    private static (int rate, float[] samples)? Custom(string name)
    {
        if (CustomFolder is null) return null;
        try
        {
            string path = Path.Combine(CustomFolder, name + ".wav");
            if (!File.Exists(path) || new FileInfo(path).Length > 20_000_000) return null;
            return ReadWav(File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reads a PCM WAV (8, 16, 24 or 32-bit integer, or 32-bit float; any channels; any rate) as mono samples.</summary>
    public static (int rate, float[] samples)? ReadWav(byte[] data)
    {
        var d = data.AsSpan();
        if (d.Length < 44 || !d[..4].SequenceEqual("RIFF"u8) || !d.Slice(8, 4).SequenceEqual("WAVE"u8)) return null;
        int format = 0, channels = 0, rate = 0, bits = 0;
        int pos = 12;
        while (pos + 8 <= d.Length)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(d[(pos + 4)..]);
            if (size < 0) return null;
            var chunk = d.Slice(pos, 4);
            if (chunk.SequenceEqual("fmt "u8) && size >= 16)
            {
                format = BinaryPrimitives.ReadInt16LittleEndian(d[(pos + 8)..]);
                channels = BinaryPrimitives.ReadInt16LittleEndian(d[(pos + 10)..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(d[(pos + 12)..]);
                bits = BinaryPrimitives.ReadInt16LittleEndian(d[(pos + 22)..]);
                if (format == -2 && size >= 40) format = BinaryPrimitives.ReadInt16LittleEndian(d[(pos + 32)..]); // extensible
            }
            else if (chunk.SequenceEqual("data"u8))
            {
                if (channels <= 0 || rate <= 0 || bits is not (8 or 16 or 24 or 32) || format is not (1 or 3)) return null;
                var pcm = d.Slice(pos + 8, Math.Min(size, d.Length - pos - 8));
                int bytes = bits / 8, frame = bytes * channels;
                var samples = new float[pcm.Length / frame];
                for (int i = 0; i < samples.Length; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++)
                    {
                        var s = pcm.Slice(i * frame + c * bytes, bytes);
                        sum += format == 3 && bits == 32 ? BinaryPrimitives.ReadSingleLittleEndian(s)
                             : bits == 8 ? (s[0] - 128) / 128f
                             : bits == 16 ? BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f
                             : bits == 24 ? ((s[2] << 24) | (s[1] << 16) | (s[0] << 8)) / 2147483648f
                             : BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f;
                    }
                    samples[i] = sum / channels;
                }
                return (rate, samples);
            }
            pos += 8 + size + (size & 1);
        }
        return null;
    }

    /// <summary>
    /// Any other sound by name: the user's file, else the bundled recording, else a stand-in (a low
    /// meow for "angry", a synthesized hiss), else null when the cat has nothing to play for it.
    /// </summary>
    public static byte[]? Effect(string name, float volume)
    {
        if (Custom(name) is { } c) return ToWav(c.samples, volume, c.rate);
        return Fallback(name, volume);
    }

    private static byte[]? Fallback(string name, float volume)
    {
        if (HasBundled(name))
        {
            var b = Bundled(name);
            return ToWav(b.samples, volume, b.rate);
        }
        return name switch
        {
            "angry" => Pitched(Recording("meow"), 0.74f, volume),
            "hiss" => SynthHiss(volume),
            _ => null,
        };
    }

    private static bool HasBundled(string name) =>
        typeof(CatSounds).Assembly.GetManifestResourceInfo("MeowKey.Sounds." + name) is not null;

    private static byte[] Pitched((int rate, float[] samples) rec, float pitch, float volume)
    {
        var src = rec.samples;
        int n = (int)(src.Length / pitch);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float x = i * pitch;
            int k = (int)x;
            float f = x - k;
            float a = src[Math.Min(k, src.Length - 1)], b = src[Math.Min(k + 1, src.Length - 1)];
            buf[i] = a + (b - a) * f;
        }
        return ToWav(buf, volume, rec.rate);
    }

    /// <summary>A short, breathy hiss: high-passed noise that bursts and fades (~0.9 s).</summary>
    private static byte[] SynthHiss(float volume)
    {
        var rng = new Rng(77);
        int n = (int)(0.9f * Rate);
        var buf = new float[n];
        float lp = 0f, hp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = rng.NextFloat() * 2f - 1f;
            lp += 0.55f * (noise - lp);
            hp = 0.9f * (hp + lp - prev);
            prev = lp;
            float env = MathF.Min(1f, t / 0.04f) * MathF.Exp(-MathF.Max(0f, t - 0.15f) * 3.2f);
            buf[i] = hp * env;
        }
        return ToWav(buf, volume);
    }

    /// <summary>The user's own snore.wav if there is one, else a synthesized snore.</summary>
    public static byte[] Snore(float volume) =>
        Custom("snore") is { } c ? ToWav(c.samples, volume, c.rate) : SynthSnore(volume);

    /// <summary>The built-in version of a sound at full volume (to show the user what is used).</summary>
    /// <returns>Null when there is no built-in sound of that name (the user can add one).</returns>
    public static byte[]? BuiltIn(string name) => name switch
    {
        "meow" or "purr" => ToWav(Bundled(name).samples, 1f, Bundled(name).rate),
        "snore" => SynthSnore(1f),
        _ => Fallback(name, 1f),
    };

    /// <summary>A soft, cute snore: rumbling inhale, whistly exhale (~3.2 s, loops seamlessly).</summary>
    private static byte[] SynthSnore(float volume)
    {
        var rng = new Rng(31);
        float dur = 3.2f;
        int n = (int)(dur * Rate);
        var buf = new float[n];
        float lp = 0, lp2 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float u = t / dur;
            float noise = rng.NextFloat() * 2f - 1f;
            lp += 0.05f * (noise - lp);
            lp2 += 0.05f * (lp - lp2);
            float s = 0f;
            if (u < 0.45f)
            {
                // Inhale: a gentle flutter (~38 Hz) of filtered noise, swelling then fading.
                float env = MathF.Sin(MathF.PI * u / 0.45f);
                float flutter = 0.6f + 0.4f * MathF.Sin(MathF.Tau * 38f * t);
                s = lp2 * 9f * flutter * env;
            }
            else if (u > 0.55f && u < 0.92f)
            {
                // Exhale: a soft, airy "fuu" with a faint whistle.
                float v = (u - 0.55f) / 0.37f;
                float env = MathF.Sin(MathF.PI * v) * 0.55f;
                s = (lp * 3f + 0.25f * MathF.Sin(MathF.Tau * (620f - 120f * v) * t)) * env;
            }
            buf[i] = s;
        }
        return ToWav(buf, volume);
    }

    private static byte[] ToWav(float[] buf, float volume, int rate = Rate)
    {
        float peak = 1e-6f;
        foreach (var v in buf) peak = MathF.Max(peak, MathF.Abs(v));
        float gain = Math.Clamp(volume, 0f, 1f) * 32767f / peak;

        var wav = new byte[44 + buf.Length * 2];
        var s = wav.AsSpan();
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], wav.Length - 8);
        "WAVE"u8.CopyTo(s[8..]);
        "fmt "u8.CopyTo(s[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(s[20..], 1);      // PCM
        BinaryPrimitives.WriteInt16LittleEndian(s[22..], 1);      // mono
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[34..], 16);
        "data"u8.CopyTo(s[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[40..], buf.Length * 2);
        for (int i = 0; i < buf.Length; i++)
        {
            int v = (int)MathF.Round(buf[i] * gain);
            BinaryPrimitives.WriteInt16LittleEndian(s[(44 + i * 2)..], (short)Math.Clamp(v, -32767, 32767));
        }
        return wav;
    }
}
