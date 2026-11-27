using System.Numerics;
using MeowKey.Core.Animation;

namespace MeowKey.Core.Tests;

public class SpringTests
{
    [Fact]
    public void CriticallyDamped_ConvergesToTarget_WithoutOvershoot()
    {
        var s = new Spring(0f, frequency: 4f) { Target = 1f };
        float max = 0;
        for (int i = 0; i < 240; i++) { s.Step(1f / 120); max = MathF.Max(max, s.Value); }
        Assert.InRange(s.Value, 0.999f, 1.0005f);
        Assert.True(max <= 1.001f);
        Assert.True(s.IsSettled());
    }

    [Fact]
    public void LargeDt_IsStable()
    {
        var s = new Spring(0f, 10f) { Target = 5f };
        s.Step(0.5f); s.Step(0.5f);
        Assert.False(float.IsNaN(s.Value));
        Assert.InRange(s.Value, 4.9f, 5.1f);
    }

    [Fact]
    public void Underdamped_Overshoots()
    {
        var s = new Spring(0f, 3f, 0.3f) { Target = 1f };
        float max = 0;
        for (int i = 0; i < 120; i++) { s.Step(1f / 120); max = MathF.Max(max, s.Value); }
        Assert.True(max > 1.05f);
    }

    [Fact]
    public void Spring2_Converges()
    {
        var s = new Spring2(Vector2.Zero, 5f) { Target = new(3, -2) };
        for (int i = 0; i < 240; i++) s.Step(1f / 120);
        Assert.True(Vector2.Distance(s.Value, new(3, -2)) < 1e-3f);
    }

    [Fact]
    public void Snap_SetsValueAndClearsVelocity()
    {
        var s = new Spring(0f, 5f) { Target = 1f };
        s.Step(0.05f);
        s.Snap(2f);
        Assert.Equal(2f, s.Value);
        Assert.Equal(0f, s.Velocity);
        Assert.Equal(2f, s.Target);
    }
}
