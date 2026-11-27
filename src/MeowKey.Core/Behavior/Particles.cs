using System.Numerics;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Behavior;

public enum ParticleKind : byte { Z, Heart }

public struct Particle
{
    public ParticleKind Kind;
    public Vector2 Position;
    public Vector2 Velocity;
    public float Age;
    public float Life;
    public float Size;
    public float Seed;

    /// <summary>Fades in quickly, out over the last 40% of life.</summary>
    public readonly float Alpha
    {
        get
        {
            float t = Age / Life;
            float fadeIn = Math.Clamp(Age / 0.15f, 0f, 1f);
            float fadeOut = t < 0.6f ? 1f : Math.Clamp((1f - t) / 0.4f, 0f, 1f);
            return fadeIn * fadeOut;
        }
    }
}

/// <summary>Small floating "Z"s (sleeping) and hearts (petted), positions relative to an emitter origin.</summary>
public sealed class Particles
{
    public const int MaxParticles = 24;

    private readonly List<Particle> _items = new();
    private readonly Rng _rng;
    private readonly float[] _timers = new float[2];
    private readonly float[] _intervals = new float[2];

    public Particles(uint seed) => _rng = new Rng(seed);

    public IReadOnlyList<Particle> Items => _items;
    public int Count => _items.Count;

    /// <summary>Keep an emitter running this frame, spawning one particle per <paramref name="interval"/> seconds.</summary>
    public void Emit(ParticleKind kind, float interval) => _intervals[(int)kind] = interval;

    public void Spawn(ParticleKind kind, Vector2 origin)
    {
        if (_items.Count >= MaxParticles) return;
        var p = new Particle { Kind = kind, Seed = _rng.NextFloat() * 10f };
        if (kind == ParticleKind.Z)
        {
            p.Position = origin + new Vector2(_rng.Range(-4f, 4f), 0);
            p.Velocity = new Vector2(9f, -15f);
            p.Life = 2.6f;
            p.Size = _rng.Range(7f, 10f);
        }
        else
        {
            p.Position = origin + new Vector2(_rng.Range(-28f, 28f), _rng.Range(-4f, 4f));
            p.Velocity = new Vector2(_rng.Range(-6f, 6f), -24f);
            p.Life = 1.5f;
            p.Size = _rng.Range(6f, 9f);
        }
        _items.Add(p);
    }

    public void Update(float dt)
    {
        for (int k = 0; k < 2; k++)
        {
            if (_intervals[k] <= 0f) { _timers[k] = 0f; continue; }
            _timers[k] += dt;
            if (_timers[k] >= _intervals[k])
            {
                _timers[k] = 0f;
                Spawn((ParticleKind)k, Vector2.Zero);
            }
            _intervals[k] = 0f; // emitters must be renewed every frame
        }

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var p = _items[i];
            p.Age += dt;
            if (p.Age >= p.Life) { _items.RemoveAt(i); continue; }
            // Gentle sideways sway.
            float sway = MathF.Sin(p.Age * 3f + p.Seed) * 6f;
            p.Position += (p.Velocity + new Vector2(sway, 0)) * dt;
            _items[i] = p;
        }
    }
}
