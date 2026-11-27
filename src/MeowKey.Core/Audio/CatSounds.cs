using System.Buffers.Binary;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Audio;

/// <summary>
/// Procedurally synthesized cat sounds (no recorded samples): a "meow" by additive synthesis
/// through moving vowel formants, and a loopable purr from pulsed, low-passed noise.
/// </summary>
public static class CatSounds
{
    private const int Rate = 22050;

    public static byte[] Meow(float volume, uint seed)
    {
        var rng = new Rng(seed);
        float dur = rng.Range(0.55f, 0.7f);
        float pitch = rng.Range(0.92f, 1.1f);
        int n = (int)(dur * Rate);
        var buf = new float[n];
        const int harmonics = 14;
        var phase = new double[harmonics];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float u = t / dur; // 0..1
            // Pitch: rises then falls ("mi-AOW"), with a little vibrato.
            float f0 = pitch * (520f + 260f * MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.4f)) - 90f * u)
                       * (1f + 0.012f * MathF.Sin(2f * MathF.PI * 6f * t));
            // Formants glide m → i → a → u.
            float f1 = Seg(u, 350f, 650f, 1000f, 600f);
            float f2 = Seg(u, 1200f, 2200f, 1600f, 900f);
            float sample = 0f;
            for (int k = 1; k <= harmonics; k++)
            {
                float fk = f0 * k;
                if (fk > Rate * 0.45f) break;
                float amp = (Resonance(fk, f1, 180f) + 0.6f * Resonance(fk, f2, 260f)) / MathF.Pow(k, 0.5f);
                phase[k - 1] += 2.0 * Math.PI * fk / Rate;
                sample += amp * (float)Math.Sin(phase[k - 1]);
            }
            // Envelope: soft nasal onset, sustain, gentle release.
            float env = MathF.Min(1f, t / 0.05f) * MathF.Min(1f, (dur - t) / 0.18f);
            env *= 0.55f + 0.45f * MathF.Min(1f, u / 0.15f);
            buf[i] = sample * env;
        }
        return ToWav(buf, volume);
    }

    /// <summary>About two seconds (one breath in and out); loops seamlessly.</summary>
    public static byte[] Purr(float volume)
    {
        var rng = new Rng(77);
        // Exhale (stronger, ~26 Hz) then inhale (softer, ~23 Hz); whole pulses so the loop is seamless.
        int exhalePulses = 28, inhalePulses = 20;
        float exhaleHz = 26f, inhaleHz = 23f;
        int exhaleLen = (int)(exhalePulses / exhaleHz * Rate);
        int inhaleLen = (int)(inhalePulses / inhaleHz * Rate);
        var buf = new float[exhaleLen + inhaleLen];

        float lp1 = 0, lp2 = 0;
        const float a = 0.08f; // one-pole low-pass ≈ 300 Hz at 22 kHz
        for (int i = 0; i < buf.Length; i++)
        {
            bool exhale = i < exhaleLen;
            float hz = exhale ? exhaleHz : inhaleHz;
            int local = exhale ? i : i - exhaleLen;
            float pulsePos = local * hz / Rate % 1f;              // 0..1 inside one muscle pulse
            float burst = MathF.Exp(-pulsePos * 9f) * MathF.Min(1f, pulsePos * 40f);
            float noise = rng.NextFloat() * 2f - 1f;
            lp1 += a * (noise - lp1);
            lp2 += a * (lp1 - lp2);
            float tone = MathF.Sin(2f * MathF.PI * hz * 3f * local / Rate) * 0.25f;
            float breath = exhale ? 1f : 0.65f;
            float phaseLen = exhale ? exhaleLen : inhaleLen;
            float swell = MathF.Sin(MathF.PI * local / phaseLen); // each breath swells and fades
            buf[i] = (lp2 * 6f + tone) * burst * breath * (0.35f + 0.65f * swell);
        }
        return ToWav(buf, volume);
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

    private static float Seg(float u, float a, float b, float c, float d) =>
        u < 0.2f ? a + (b - a) * (u / 0.2f)
        : u < 0.55f ? b + (c - b) * ((u - 0.2f) / 0.35f)
        : c + (d - c) * ((u - 0.55f) / 0.45f);

    private static float Resonance(float f, float center, float bandwidth)
    {
        float x = (f - center) / bandwidth;
        return 1f / (1f + x * x);
    }

    private static byte[] ToWav(float[] buf, float volume)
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
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], Rate);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], Rate * 2);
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
