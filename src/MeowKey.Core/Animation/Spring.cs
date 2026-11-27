using System.Numerics;

namespace MeowKey.Core.Animation;

/// <summary>
/// Damped spring chasing <see cref="Target"/>. Behaviours only set targets; springs
/// guarantee that motion never jumps, even when the target changes mid-flight.
/// </summary>
public struct Spring
{
    private const float MaxSubstep = 1f / 240f;

    public float Value;
    public float Velocity;
    public float Target;
    /// <summary>Natural frequency in Hz (higher = snappier).</summary>
    public float Frequency;
    /// <summary>1 = critically damped (no overshoot); &lt;1 = bouncy.</summary>
    public float DampingRatio;

    public Spring(float value, float frequency, float dampingRatio = 1f)
    {
        Value = value;
        Target = value;
        Velocity = 0;
        Frequency = frequency;
        DampingRatio = dampingRatio;
    }

    public void Step(float dt)
    {
        if (dt <= 0) return;
        float omega = 2f * MathF.PI * Frequency;
        int steps = (int)MathF.Ceiling(dt / MaxSubstep);
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
            Integrate(ref Value, ref Velocity, Target, omega, DampingRatio, h);
    }

    public readonly bool IsSettled(float epsilon = 1e-3f) =>
        MathF.Abs(Target - Value) < epsilon && MathF.Abs(Velocity) < epsilon * 10f;

    public void Snap(float value)
    {
        Value = value;
        Target = value;
        Velocity = 0;
    }

    /// <summary>
    /// One backward-Euler step of the damped oscillator: unconditionally stable for any h;
    /// substeps of at most 1/240 s keep it visually indistinguishable from the exact solution.
    /// </summary>
    internal static void Integrate(ref float x, ref float v, float target, float omega, float zeta, float h)
    {
        float k = omega * omega;
        float c = 2f * zeta * omega;
        // Implicit (backward) Euler: v' = (v + h*k*(target - x)) / (1 + h*c + h*h*k)
        float vNew = (v + h * k * (target - x)) / (1f + h * c + h * h * k);
        x += vNew * h;
        v = vNew;
    }
}

public struct Spring2
{
    private const float MaxSubstep = 1f / 240f;

    public Vector2 Value;
    public Vector2 Velocity;
    public Vector2 Target;
    public float Frequency;
    public float DampingRatio;

    public Spring2(Vector2 value, float frequency, float dampingRatio = 1f)
    {
        Value = value;
        Target = value;
        Velocity = Vector2.Zero;
        Frequency = frequency;
        DampingRatio = dampingRatio;
    }

    public void Step(float dt)
    {
        if (dt <= 0) return;
        float omega = 2f * MathF.PI * Frequency;
        int steps = (int)MathF.Ceiling(dt / MaxSubstep);
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            Spring.Integrate(ref Value.X, ref Velocity.X, Target.X, omega, DampingRatio, h);
            Spring.Integrate(ref Value.Y, ref Velocity.Y, Target.Y, omega, DampingRatio, h);
        }
    }

    public readonly bool IsSettled(float epsilon = 1e-3f) =>
        Vector2.Distance(Target, Value) < epsilon && Velocity.Length() < epsilon * 10f;

    public void Snap(Vector2 value)
    {
        Value = value;
        Target = value;
        Velocity = Vector2.Zero;
    }
}
