using System.Buffers.Binary;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Audio;

/// <summary>
/// Cat sounds: real recordings for the meow and the purr (see
/// Sounds/CREDITS.md), and a synthesized snore. Everything is built as an in-memory WAV.
/// </summary>
public static class CatSounds
{
    private const int Rate = 22050;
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

    /// <summary>Reads a bundled 16-bit mono WAV.</summary>
    private static (int rate, float[] samples) Recording(string name)
    {
        using var stream = typeof(CatSounds).Assembly.GetManifestResourceStream("MeowKey.Sounds." + name)
                           ?? throw new InvalidOperationException("Missing sound " + name);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        var d = data.AsSpan();
        int rate = BinaryPrimitives.ReadInt32LittleEndian(d[24..]);
        int pos = 12;
        while (pos + 8 <= d.Length)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(d[(pos + 4)..]);
            if (d.Slice(pos, 4).SequenceEqual("data"u8))
            {
                var pcm = d.Slice(pos + 8, Math.Min(size, d.Length - pos - 8));
                var samples = new float[pcm.Length / 2];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm[(i * 2)..]) / 32768f;
                return (rate, samples);
            }
            pos += 8 + size + (size & 1);
        }
        throw new InvalidDataException("No audio in " + name);
    }

    /// <summary>A soft, cute snore: rumbling inhale, whistly exhale (~3.2 s, loops seamlessly).</summary>
    public static byte[] Snore(float volume)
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
