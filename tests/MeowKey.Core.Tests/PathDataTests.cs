using System.Numerics;
using MeowKey.Core.Cat;

namespace MeowKey.Core.Tests;

public class PathDataTests
{
    [Fact]
    public void SmoothClosed_PassesThroughAllPoints_AndCloses()
    {
        var pts = new Vector2[] { new(0, 0), new(10, 0), new(10, 10), new(0, 10) };
        var p = PathData.SmoothClosed(pts);
        Assert.Equal(PathOp.MoveTo, p.Commands[0].Op);
        Assert.Equal(pts[0], p.Commands[0].P1);
        Assert.Equal(4, p.Commands.Count(c => c.Op == PathOp.CubicTo));
        Assert.Contains(p.Commands, c => c.Op == PathOp.CubicTo && c.P3 == pts[2]);
        Assert.True(p.IsClosed);
    }

    [Fact]
    public void SmoothOpen_EndsAtLastPoint_NotClosed()
    {
        var pts = new Vector2[] { new(0, 0), new(5, 5), new(10, 0) };
        var p = PathData.SmoothOpen(pts);
        Assert.Equal(2, p.Commands.Count(c => c.Op == PathOp.CubicTo));
        Assert.Equal(pts[2], p.Commands[^1].P3);
        Assert.False(p.IsClosed);
    }

    [Fact]
    public void Superellipse_PointsLieOnCurve()
    {
        foreach (var v in PathData.Superellipse(new(5, 5), 4, 2, 2.5f, 32))
        {
            var d = MathF.Pow(MathF.Abs((v.X - 5) / 4), 2.5f) + MathF.Pow(MathF.Abs((v.Y - 5) / 2), 2.5f);
            Assert.InRange(d, 0.99f, 1.01f);
        }
    }

    [Fact]
    public void Bounds_CoversPoints()
    {
        var p = new PathData().MoveTo(new(1, 2)).LineTo(new(5, -3)).Close();
        Assert.Equal((new Vector2(1, -3), new Vector2(5, 2)), p.Bounds());
    }

    [Fact]
    public void Transformed_MovesAllPoints()
    {
        var p = new PathData().MoveTo(new(1, 1)).CubicTo(new(2, 2), new(3, 3), new(4, 4)).Close();
        var t = p.Transformed(Matrix3x2.CreateTranslation(10, 0));
        Assert.Equal(new Vector2(11, 1), t.Commands[0].P1);
        Assert.Equal(new Vector2(14, 4), t.Commands[1].P3);
        Assert.True(t.IsClosed);
    }

    [Fact]
    public void Capsule_CoversBothEnds()
    {
        var p = PathData.Capsule(new(0, 0), new(0, 50), 10, 6);
        var (mn, mx) = p.Bounds();
        Assert.True(p.IsClosed);
        Assert.InRange(mn.Y, -12f, -9f);
        Assert.InRange(mx.Y, 55f, 58f);
        Assert.InRange(mx.X, 9f, 12f);
    }

    [Fact]
    public void Limb_PassesThroughElbow_AndBendsOutward()
    {
        var straight = PathData.Limb(new(0, 0), new(0, 80), bend: 0f, 10f, 8f);
        var bent = PathData.Limb(new(0, 0), new(0, 80), bend: 12f, 10f, 8f);
        Assert.True(straight.IsClosed && bent.IsClosed);
        // Bending to +x pushes the limb's outline out on that side.
        Assert.True(bent.Bounds().max.X > straight.Bounds().max.X + 8f);
        Assert.InRange(bent.Bounds().max.Y, 85f, 92f);
        Assert.Equal(new Vector2(0, 40) + new Vector2(12, 0), PathData.LimbElbow(new(0, 0), new(0, 80), 12f));
    }

    [Fact]
    public void Ellipse_IsClosed_AndBounded()
    {
        var p = PathData.Ellipse(new(10, 20), 5, 3);
        var (mn, mx) = p.Bounds();
        Assert.True(p.IsClosed);
        Assert.InRange(mn.X, 4.9f, 5.1f);
        Assert.InRange(mx.Y, 22.9f, 23.1f);
    }
}
