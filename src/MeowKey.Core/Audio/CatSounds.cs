using System.Buffers.Binary;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Audio;

/// <summary>
/// Cat sounds: real recordings (see Sounds/CREDITS.md), built as in-memory WAVs. Every sound, the
/// bundled ones and the user's own, is brought to the same loudness so the cat sounds like one cat.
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
    /// Every sound the cat can make: meow, purr and snore; claws on the post; eating and drinking;
    /// happy chirps at play; the happy sound when stroked at the base of the tail; an angry growl
    /// (dirty litter box); a frightened yowl.
    /// </summary>
    public static readonly string[] Names = ["meow", "purr", "snore", "scratch", "eat", "drink", "play", "tailpet", "angry", "scared"];

    /// <summary>Loudness every sound is brought to (RMS of its sounding parts, full scale = 1).</summary>
    private const float TargetLevel = 0.14f;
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

    /// <summary>A real snore, two breaths long; loops seamlessly.</summary>
    public static byte[] Snore(float volume)
    {
        var (rate, src) = Recording("snore");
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
    /// Any sound by name: the user's file, else the bundled recording, else null when the cat has
    /// nothing to play for it.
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
        return null;
    }

    private static bool HasBundled(string name) =>
        typeof(CatSounds).Assembly.GetManifestResourceInfo("MeowKey.Sounds." + name) is not null;




    /// <summary>The built-in version of a sound at full volume (to show the user what is used).</summary>
    /// <returns>Null when there is no built-in sound of that name (the user can add one).</returns>
    public static byte[]? BuiltIn(string name) => Fallback(name, 1f);


    /// <summary>
    /// Brings a sound to <see cref="TargetLevel"/>: measured over its sounding parts only (so pauses
    /// don't count), with a soft limit on the few peaks that would go over.
    /// </summary>
    private static float[] Level(float[] buf, int rate)
    {
        int w = Math.Max(1, rate / 20);
        double max = 0, sum = 0;
        int count = 0;
        var frames = new List<double>();
        for (int i = 0; i + w <= buf.Length || i == 0 && buf.Length > 0; i += w)
        {
            double e = 0;
            int end = Math.Min(buf.Length, i + w);
            for (int k = i; k < end; k++) e += buf[k] * buf[k];
            e = Math.Sqrt(e / Math.Max(1, end - i));
            frames.Add(e);
            max = Math.Max(max, e);
        }
        foreach (var e in frames)
            if (e > 0.2 * max) { sum += e * e; count++; }
        double active = count > 0 ? Math.Sqrt(sum / count) : 0;
        if (active < 1e-6) return buf;
        float gain = (float)(TargetLevel / active);
        var y = new float[buf.Length];
        for (int i = 0; i < buf.Length; i++)
        {
            float v = buf[i] * gain, m = MathF.Abs(v);
            y[i] = m <= 0.9f ? v : MathF.Sign(v) * (0.9f + 0.08f * MathF.Tanh((m - 0.9f) / 0.08f));
        }
        return y;
    }

    private static byte[] ToWav(float[] buf, float volume, int rate = Rate)
    {
        buf = Level(buf, rate);
        float gain = Math.Clamp(volume, 0f, 1f) * 32767f;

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
