using System.Numerics;
using MeowKey.Core.Care;
using MeowKey.Core.Roam;

namespace MeowKey.Core.Tests;

public class CareTests
{
    private const float Dt = 1f / 120, Unit = 0.5f;

    [Fact]
    public void Needs_GrowOverTime_AndBecomePressing()
    {
        var n = new CatNeeds();
        Assert.Null(n.MostPressing());
        n.Update(1.6f * 3600f, petted: false);
        Assert.True(n.IsPressing(Need.Food));
        Assert.True(n.IsPressing(Need.Water));
        Assert.False(n.IsPressing(Need.Litter));
        Assert.Equal(Need.Water, n.MostPressing()); // thirst comes fastest
        n.Satisfy(Need.Water);
        Assert.Equal(Need.Food, n.MostPressing());
        Assert.Null(n.MostPressing(k => k != Need.Food));
    }

    [Fact]
    public void Petting_FillsTheNeedForLove_AndPaceSpeedsThingsUp()
    {
        var n = new CatNeeds();
        n.Update(3600f, false, pace: 2f);
        Assert.True(n.IsPressing(Need.Love));
        for (int i = 0; i < 10 * 120; i++) n.Update(Dt, petted: true);
        Assert.False(n.IsPressing(Need.Love));
    }

    [Fact]
    public void Items_RunOut_AfterAFewVisits()
    {
        var food = new CareItem { Kind = ItemKind.Food };
        int meals = 0;
        while (food.Usable && meals < 10) { food.Level -= CareItem.UseCost(food.Kind); meals++; }
        Assert.Equal(3, meals);
        Assert.Equal(Need.Litter, CareItem.NeedOf(ItemKind.Litter));
    }

    [Fact]
    public void Cat_WalksToAGoal_OnAnotherLedge_AndActsThere()
    {
        var floor = new Ledge(0, 1600, 900, 0);
        var window = new Ledge(900, 1300, 650, 9);
        var r = new RoamRig(4);
        r.SetLedges([floor, window]);
        r.Place(new Vector2(300, 880), Unit);
        for (int i = 0; i < 120; i++) r.Update(Dt, Unit, default);

        var spot = new Vector2(1100, 650);
        var s = new RoamSenses { Goal = spot, GoalNear = 6f };
        for (int i = 0; i < 25 * 120 && !r.IsAt(spot, 10f); i++) r.Update(Dt, Unit, s);
        Assert.True(r.IsAt(spot, 10f));

        s.Act = RoamAct.Eat;
        s.FaceX = 1200;
        for (int i = 0; i < 2 * 120; i++) r.Update(Dt, Unit, s);
        Assert.True(r.Pose.Dip > 0.9f);
        Assert.True(r.Pose.Front < 0.1f);   // eats seen from the side
        Assert.Equal(1f, r.Facing);
        Assert.True(r.IsAt(spot, 10f));      // and stays put

        s.Act = RoamAct.Litter;
        for (int i = 0; i < 2 * 120; i++) r.Update(Dt, Unit, s);
        Assert.True(r.Pose.Litter > 0.9f && r.Pose.Front > 0.9f);
    }

    [Fact]
    public void AGoal_WakesTheCat_AndOverridesTheChase()
    {
        var floor = new Ledge(0, 1600, 900, 0);
        var r = new RoamRig(4);
        r.SetLedges([floor]);
        r.Place(new Vector2(300, 880), Unit);
        for (int i = 0; i < 120; i++) r.Update(Dt, Unit, default);
        var s = new RoamSenses { Goal = new Vector2(1200, 900), GoalNear = 6f, Cursor = new Vector2(50, 880), CursorMoved = true, Follow = true, Sleepy = true };
        for (int i = 0; i < 20 * 120; i++) r.Update(Dt, Unit, s);
        Assert.InRange(r.Feet.X, 1190, 1210);
    }
}
