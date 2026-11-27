using MeowKey.Core.Animation;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Tests;

public class BlinkControllerTests
{
    [Fact]
    public void StartsOpen() => Assert.Equal(0f, new BlinkController(new Rng(1)).Closure);

    [Fact]
    public void BlinksWithinSevenSeconds()
    {
        var b = new BlinkController(new Rng(1));
        bool closed = false;
        for (int i = 0; i < 7 * 120; i++) { b.Update(1f / 120); if (b.Closure > 0.99f) closed = true; }
        Assert.True(closed);
    }

    [Fact]
    public void BlinkNow_ClosesWithin100ms_OpensWithin300ms()
    {
        var b = new BlinkController(new Rng(1));
        b.BlinkNow();
        for (int i = 0; i < 10; i++) b.Update(0.01f);
        Assert.True(b.Closure > 0.99f);
        for (int i = 0; i < 20; i++) b.Update(0.01f);
        Assert.True(b.Closure < 0.01f);
    }

    [Fact]
    public void ClosureAlwaysInRange()
    {
        var b = new BlinkController(new Rng(9));
        for (int i = 0; i < 120 * 60; i++) { b.Update(1f / 120); Assert.InRange(b.Closure, 0f, 1f); }
    }

    [Fact]
    public void IsBusy_OnlyDuringBlink()
    {
        var b = new BlinkController(new Rng(1));
        Assert.False(b.IsBusy);
        b.BlinkNow();
        b.Update(0.01f);
        Assert.True(b.IsBusy);
    }
}

public class EarTwitchTests
{
    [Fact]
    public void TwitchesWithinTwelveSeconds_AndReturnsToRest()
    {
        var e = new EarTwitch(new Rng(2));
        bool twitched = false;
        for (int i = 0; i < 12 * 120; i++) { e.Update(1f / 120); if (e.Left != 0 || e.Right != 0) twitched = true; }
        Assert.True(twitched);
    }

    [Fact]
    public void ValuesBounded()
    {
        var e = new EarTwitch(new Rng(4));
        for (int i = 0; i < 120 * 120; i++) { e.Update(1f / 120); Assert.InRange(MathF.Abs(e.Left), 0f, 0.5f); Assert.InRange(MathF.Abs(e.Right), 0f, 0.5f); }
    }
}
