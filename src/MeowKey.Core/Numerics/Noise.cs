namespace MeowKey.Core.Numerics;

/// <summary>Smooth 1D value noise in [-1, 1]; used for organic, non-repeating idle motion.</summary>
public static class Noise
{
    public static float Smooth(float t, uint seed = 0)
    {
        float fl = MathF.Floor(t);
        int i = (int)fl;
        float f = t - fl;
        float a = Lattice(i, seed);
        float b = Lattice(i + 1, seed);
        // Quintic fade: C2-continuous, so motion has no visible kinks.
        float u = f * f * f * (f * (f * 6f - 15f) + 10f);
        return a + (b - a) * u;
    }

    private static float Lattice(int i, uint seed)
    {
        uint h = Rng.Hash((uint)i * 0x9E3779B9u ^ Rng.Hash(seed + 0x85EBCA6Bu));
        return (h >> 8) * (2f / 16777215f) - 1f;
    }
}
