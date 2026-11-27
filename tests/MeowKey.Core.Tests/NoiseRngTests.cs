using MeowKey.Core.Numerics;

namespace MeowKey.Core.Tests;

public class NoiseRngTests
{
    [Fact]
    public void Rng_IsDeterministic() => Assert.Equal(new Rng(7).NextUInt(), new Rng(7).NextUInt());

    [Fact]
    public void Rng_DifferentSeeds_Differ() => Assert.NotEqual(new Rng(7).NextUInt(), new Rng(8).NextUInt());

    [Fact]
    public void Rng_FloatInRange()
    {
        var r = new Rng(1);
        for (int i = 0; i < 10000; i++) Assert.InRange(r.NextFloat(), 0f, 0.99999994f);
    }

    [Fact]
    public void Rng_RangeInBounds()
    {
        var r = new Rng(5);
        for (int i = 0; i < 1000; i++) Assert.InRange(r.Range(-3f, 4f), -3f, 4f);
    }

    [Fact]
    public void Rng_ZeroSeed_StillWorks()
    {
        var r = new Rng(0);
        Assert.NotEqual(r.NextUInt(), r.NextUInt());
    }

    [Fact]
    public void Noise_InRange_AndContinuous()
    {
        float prev = Noise.Smooth(0, 3);
        for (float t = 0.001f; t < 50; t += 0.001f)
        {
            var v = Noise.Smooth(t, 3);
            Assert.InRange(v, -1f, 1f);
            Assert.True(MathF.Abs(v - prev) < 0.01f);
            prev = v;
        }
    }

    [Fact]
    public void Noise_NotConstant()
    {
        float min = 1, max = -1;
        for (float t = 0; t < 20; t += 0.1f) { var v = Noise.Smooth(t, 1); min = MathF.Min(min, v); max = MathF.Max(max, v); }
        Assert.True(max - min > 0.5f);
    }
}
