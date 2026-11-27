using MeowKey.Core.Numerics;

namespace MeowKey.Core.Animation;

/// <summary>Occasional ear flicks. Outputs are rotation targets; the rig springs them for a bouncy flick.</summary>
public sealed class EarTwitch
{
    private const float Amplitude = 0.35f;
    private const float FlickDuration = 0.12f;

    private readonly Rng _rng;
    private float _untilNext;
    private float _flickRemaining;

    public EarTwitch(Rng rng)
    {
        _rng = rng;
        _untilNext = _rng.Range(4f, 11f);
    }

    /// <summary>Left ear rotation target (radians, negative = outward).</summary>
    public float Left { get; private set; }
    /// <summary>Right ear rotation target (radians, positive = outward).</summary>
    public float Right { get; private set; }

    public void Update(float dt)
    {
        if (_flickRemaining > 0f)
        {
            _flickRemaining -= dt;
            if (_flickRemaining <= 0f) { Left = 0f; Right = 0f; }
            return;
        }

        _untilNext -= dt;
        if (_untilNext > 0f) return;

        // 40% left only, 40% right only, 20% both.
        float pick = _rng.NextFloat();
        bool left = pick < 0.4f || pick >= 0.8f;
        bool right = pick >= 0.4f;
        Left = left ? -Amplitude : 0f;
        Right = right ? Amplitude : 0f;
        _flickRemaining = FlickDuration;
        _untilNext = _rng.Range(4f, 11f);
    }
}
