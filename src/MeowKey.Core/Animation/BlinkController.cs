using MeowKey.Core.Numerics;

namespace MeowKey.Core.Animation;

/// <summary>Schedules natural-looking blinks (random intervals, occasional double blink).</summary>
public sealed class BlinkController
{
    private const float CloseTime = 0.07f;
    private const float HoldTime = 0.04f;
    private const float OpenTime = 0.13f;
    private const float DoubleGap = 0.18f;
    private const float DoubleChance = 0.15f;

    private readonly Rng _rng;
    private float _untilNext;
    private float _phaseTime = -1f;   // < 0 = not blinking
    private bool _pendingDouble;

    public BlinkController(Rng rng)
    {
        _rng = rng;
        _untilNext = _rng.Range(2f, 6f);
    }

    /// <summary>0 = fully open, 1 = fully closed.</summary>
    public float Closure { get; private set; }

    public bool IsBusy => _phaseTime >= 0f;

    public void BlinkNow()
    {
        _phaseTime = 0f;
        _pendingDouble = false;
    }

    public void Update(float dt)
    {
        if (_phaseTime < 0f)
        {
            _untilNext -= dt;
            if (_untilNext > 0f) { Closure = 0f; return; }
            _phaseTime = 0f;
            _pendingDouble = _rng.Chance(DoubleChance);
        }

        _phaseTime += dt;
        float t = _phaseTime;
        if (t < CloseTime)
        {
            float u = t / CloseTime;
            Closure = u * u; // ease-in: lids accelerate shut
        }
        else if (t < CloseTime + HoldTime)
        {
            Closure = 1f;
        }
        else if (t < CloseTime + HoldTime + OpenTime)
        {
            float u = (t - CloseTime - HoldTime) / OpenTime;
            Closure = 1f - (1f - (1f - u) * (1f - u)); // ease-out opening
        }
        else
        {
            Closure = 0f;
            if (_pendingDouble)
            {
                _pendingDouble = false;
                _phaseTime = -1f;
                _untilNext = DoubleGap;
            }
            else
            {
                _phaseTime = -1f;
                _untilNext = _rng.Range(2f, 6f);
            }
        }
    }
}
