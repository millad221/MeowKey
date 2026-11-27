using System.Numerics;
using MeowKey.Core.Cat;

namespace MeowKey.Core.Tests;

public class CatShapesTests
{
    private static readonly CatShapes S = CatShapes.Build(CatAppearance.Default);

    private static IEnumerable<PathData> AllParts() => new[]
    {
        S.Body, S.Belly, S.Head, S.Muzzle, S.EarLeft, S.EarRight, S.EarInnerLeft, S.EarInnerRight,
    };

    [Fact]
    public void AllPartsAreClosed()
    {
        foreach (var p in AllParts()) Assert.True(p.IsClosed);
    }

    [Fact]
    public void CatFitsDesignBox()
    {
        foreach (var p in AllParts())
        {
            var (mn, mx) = p.Bounds();
            Assert.True(mn.X >= 0 && mn.Y >= 0 && mx.X <= CatShapes.DesignSize && mx.Y <= CatShapes.DesignSize, $"{mn} {mx}");
        }
    }

    [Fact]
    public void IsSymmetric()
    {
        Assert.Equal(CatShapes.DesignSize - S.EarLeftPivot.X, S.EarRightPivot.X, 3);
        Assert.Equal(CatShapes.DesignSize - S.EyeLeft.X, S.EyeRight.X, 3);
        Assert.Equal(S.EyeLeft.Y, S.EyeRight.Y, 3);
        var (lmn, lmx) = S.EarLeft.Bounds();
        var (rmn, rmx) = S.EarRight.Bounds();
        Assert.Equal(CatShapes.DesignSize - lmn.X, rmx.X, 2);
    }

    [Fact]
    public void WiderHeadParam_WidensHead()
    {
        var wide = CatShapes.Build(CatAppearance.Default with { HeadWidth = 1.15f });
        Assert.True(wide.Head.Bounds().max.X > S.Head.Bounds().max.X);
    }

    [Fact]
    public void BiggerEars_ReachHigher()
    {
        var big = CatShapes.Build(CatAppearance.Default with { EarSize = 1.25f });
        Assert.True(big.EarLeft.Bounds().min.Y < S.EarLeft.Bounds().min.Y);
    }

    [Fact]
    public void EyesInsideHead()
    {
        var (mn, mx) = S.Head.Bounds();
        foreach (var e in new[] { S.EyeLeft, S.EyeRight })
            Assert.True(e.X - S.EyeRx > mn.X && e.X + S.EyeRx < mx.X && e.Y - S.EyeRy > mn.Y && e.Y + S.EyeRy < mx.Y);
    }

    [Fact]
    public void FromHex_Parses()
    {
        Assert.Equal(new RgbaColor(1, 0, 0, 1), RgbaColor.FromHex("#FF0000"));
        Assert.Equal(new RgbaColor(0, 0, 1, 0.5f).A, RgbaColor.FromHex("0000FF80").A, 2);
    }

    [Fact]
    public void Mix_Interpolates()
    {
        var m = new RgbaColor(0, 0, 0).Mix(new RgbaColor(1, 1, 1), 0.25f);
        Assert.Equal(0.25f, m.R, 3);
    }
}
