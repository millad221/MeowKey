using System.Numerics;
using MeowKey.Core.Cat;

namespace MeowKey.Core.Tests;

public class TailChainTests
{
    [Fact]
    public void PointsCount_AndSegmentLengths()
    {
        var t = new TailChain(7, 11f);
        t.Update(0.016f);
        Assert.Equal(8, t.Points.Length);
        Assert.Equal(Vector2.Zero, t.Points[0]);
        for (int i = 1; i < 8; i++) Assert.Equal(11f, Vector2.Distance(t.Points[i - 1], t.Points[i]), 2);
    }

    [Fact]
    public void TipFollowsBaseWithLag()
    {
        var t = new TailChain();
        for (int i = 0; i < 600; i++) t.Update(1f / 120);
        var tipBefore = t.Points[^1];
        var firstBefore = t.Points[1];
        t.BaseAngle -= 0.8f;
        for (int i = 0; i < 6; i++) t.Update(1f / 120);
        // The first joint reacts before the far end of the chain catches up its own lag.
        float firstMoved = Vector2.Distance(firstBefore, t.Points[1]);
        Assert.True(firstMoved > 0.05f);
        for (int i = 0; i < 600; i++) t.Update(1f / 120);
        Assert.True(Vector2.Distance(tipBefore, t.Points[^1]) > 5f);
    }

    [Fact]
    public void SettlesWhenTargetsConstant()
    {
        var t = new TailChain();
        for (int i = 0; i < 1200; i++) t.Update(1f / 120);
        Assert.True(t.IsSettled);
    }

    [Fact]
    public void Outline_IsClosed_AndWiderThanSpine()
    {
        var t = new TailChain();
        t.Update(0.016f);
        var o = t.BuildOutline();
        Assert.True(o.IsClosed);
        var (mn, mx) = o.Bounds();
        Assert.True(mx.X - mn.X > 10f);
    }
}
