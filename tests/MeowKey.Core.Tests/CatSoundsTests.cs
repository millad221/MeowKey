using System.Buffers.Binary;
using System.Text;
using MeowKey.Core.Audio;

namespace MeowKey.Core.Tests;

public class CatSoundsTests
{
    private static (int rate, short[] samples) Parse(byte[] wav)
    {
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20)));  // PCM
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)));  // mono
        int rate = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24));
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        int len = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40));
        Assert.Equal(wav.Length - 44, len);
        var s = new short[len / 2];
        for (int i = 0; i < s.Length; i++) s[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44 + i * 2));
        return (rate, s);
    }

    private static double Rms(short[] s) => Math.Sqrt(s.Average(x => (double)x * x));

    [Fact]
    public void ClawsOnThePost_TailStroking_HissAndGrowl_AreBuiltIn()
    {
        foreach (var name in CatSounds.Names.Where(n => n is not ("meow" or "purr" or "snore" or "play")))
        {
            var wav = CatSounds.Effect(name, 0.8f);
            Assert.NotNull(wav);
            var (rate, s) = Parse(wav!);
            Assert.True(s.Length > rate / 4, name);
            Assert.True(Rms(s) > 500, name);
        }
        Assert.Null(CatSounds.Effect("no-such-sound", 0.8f));
        // No built-in sound for playing with the rope for now: it stays silent unless the user adds one.
        Assert.Null(CatSounds.Effect("play", 0.8f));
        Assert.Contains("tailpet", CatSounds.Names);
    }

    [Fact]
    public void EveryMeow_IsValid_Audible_NotClipped()
    {
        for (uint i = 0; i < CatSounds.MeowCount; i++)
        {
            var (rate, s) = Parse(CatSounds.Meow(0.8f, i));
            Assert.InRange(s.Length / (double)rate, 0.4, 1.8);
            Assert.True(Rms(s) > 1000);
            Assert.True(s.Max(x => Math.Abs((int)x)) <= 32767 * 0.8 + 1);
        }
    }

    [Fact]
    public void Purr_IsValid_AndLoopable()
    {
        var (rate, s) = Parse(CatSounds.Purr(0.6f));
        Assert.InRange(s.Length / (double)rate, 8.0, 12.0);
        Assert.True(Rms(s) > 500);
        // Seamless loop: the last sample runs straight into the first.
        Assert.True(Math.Abs(s[0] - s[^1]) < 600);
    }

    [Fact]
    public void Snore_IsValid_AndLoopable()
    {
        var (rate, s) = Parse(CatSounds.Snore(0.5f));
        Assert.InRange(s.Length / (double)rate, 5.0, 8.0);
        Assert.True(Rms(s) > 300);
        Assert.True(Math.Abs((int)s[0]) < 500 && Math.Abs((int)s[^1]) < 500);
    }

    [Fact]
    public void EverySound_IsAsLoudAsTheOthers()
    {
        // Loudness of the sounding parts (50 ms frames above a fifth of the loudest), in dB.
        double Level(byte[] wav)
        {
            var (rate, s) = Parse(wav);
            int w = rate / 20;
            var frames = Enumerable.Range(0, s.Length / w).Select(i => Rms(s.Skip(i * w).Take(w).ToArray())).ToArray();
            double max = frames.Max();
            var active = frames.Where(f => f > 0.2 * max).ToArray();
            return 20 * Math.Log10(Math.Sqrt(active.Average(f => f * f)));
        }
        var levels = CatSounds.Names.Select(n => n switch
        {
            "meow" => CatSounds.Meow(1f, 0),
            "purr" => CatSounds.Purr(1f),
            "snore" => CatSounds.Snore(1f),
            _ => CatSounds.Effect(n, 1f),
        }).OfType<byte[]>().Select(Level).ToArray();
        Assert.True(levels.Max() - levels.Min() < 4.5, string.Join(", ", levels.Select(l => l.ToString("0.0"))));
    }

    [Fact]
    public void Volume_ScalesLoudness()
    {
        var (_, loud) = Parse(CatSounds.Meow(1f, 1));
        var (_, quiet) = Parse(CatSounds.Meow(0.25f, 1));
        Assert.True(Rms(quiet) < Rms(loud) * 0.35);
    }

    [Fact]
    public void ZeroVolume_IsSilent() => Assert.True(Parse(CatSounds.Meow(0f, 1)).samples.All(x => x == 0));
}
