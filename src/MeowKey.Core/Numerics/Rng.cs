namespace MeowKey.Core.Numerics;

/// <summary>Small, fast, seedable xorshift32 random generator (deterministic for tests).</summary>
public sealed class Rng
{
    private uint _state;

    public Rng(uint seed)
    {
        // Mix the seed so nearby seeds diverge and zero is valid.
        _state = Hash(seed) | 1u;
    }

    public uint NextUInt()
    {
        uint x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }

    /// <summary>Uniform float in [0, 1).</summary>
    public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

    public float Range(float min, float max) => min + (max - min) * NextFloat();

    public bool Chance(float probability) => NextFloat() < probability;

    internal static uint Hash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7feb352dU;
        x ^= x >> 15;
        x *= 0x846ca68bU;
        x ^= x >> 16;
        return x;
    }
}
