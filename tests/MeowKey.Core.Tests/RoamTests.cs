using System.Numerics;
using MeowKey.Core.Desk;
using MeowKey.Core.Roam;

namespace MeowKey.Core.Tests;

public class RoamTests
{
    private const float Dt = 1f / 120, Unit = 0.5f;
    private static readonly Ledge Floor = new(0, 1600, 900, 0);

    private static void Run(RoamRig r, float seconds, RoamSenses s = default)
    {
        for (int i = 0; i < (int)(seconds * 120); i++) r.Update(Dt, Unit, s);
    }

    private static RoamRig Landed(params Ledge[] extra)
    {
        var r = new RoamRig(1);
        r.SetLedges([Floor, .. extra]);
        r.Place(new Vector2(400, 860), Unit);
        Run(r, 1.5f);
        return r;
    }

    private static RoamSenses Chase(Vector2 cursor) => new() { Cursor = cursor, CursorMoved = true, Follow = true };

    [Fact]
    public void WindowEdges_CountOnlyWhereNothingCoversThem()
    {
        var area = new Box(0, 0, 1920, 1040);
        var front = new Box(100, 300, 500, 700);
        var back = new Box(300, 200, 900, 600);
        var ledges = Ledges.Build([(front, 1), (back, 2)], [area], room: 100, minWidth: 40);

        Assert.Contains(new Ledge(100, 500, 300, 1), ledges);
        // The back window's top edge runs above the front window, so all of it is visible.
        Assert.Contains(new Ledge(300, 900, 200, 2), ledges);
        Assert.Contains(new Ledge(0, 1920, 1040, 0), ledges);

        var tall = new Box(200, 100, 400, 800);
        var lower = Ledges.Build([(tall, 1), (back, 2)], [area], 50, 40);
        Assert.Contains(new Ledge(400, 900, 200, 2), lower);
        Assert.DoesNotContain(lower, l => l.Owner == 2 && l.X0 < 400);
    }

    [Fact]
    public void EdgesWithoutRoomAbove_AndMaximizedWindows_AreSkipped()
    {
        var area = new Box(0, 0, 1920, 1040);
        var ledges = Ledges.Build([(new Box(0, 0, 1920, 1040), 1), (new Box(200, 50, 800, 600), 2)], [area], 100, 40);
        Assert.All(ledges, l => Assert.Equal(0, l.Owner));
    }

    [Fact]
    public void FloorsOfSideBySideMonitors_AreJoined()
    {
        var floors = Ledges.Floors([new Box(1920, 0, 3840, 1040), new Box(0, 0, 1920, 1040)]);
        var f = Assert.Single(floors);
        Assert.Equal(0, f.X0);
        Assert.Equal(3840, f.X1);
    }

    [Fact]
    public void DroppedCat_FallsOntoTheFloor_AndSits()
    {
        var r = Landed();
        Assert.Equal(900, r.Feet.Y, 0.01f);
        Assert.Equal(RoamState.Sit, r.State);
        // It sits down side-on, the way it was walking, without turning round.
        Assert.True(r.Pose.Sit > 0.9f);
        Assert.True(r.Pose.Front < 0.1f);
    }

    [Fact]
    public void GettingUpFromTheDesk_StartsSittingInPlace_WithoutFalling()
    {
        var r = new RoamRig(5);
        r.PlaceSitting(new Vector2(500, 895), Unit, [Floor]);
        Assert.Equal(RoamState.Sit, r.State);
        Assert.Equal(new Vector2(500, 900), r.Feet);
        Assert.True(r.Pose.Front > 0.99f);
    }

    [Fact]
    public void ReturningHome_TurnsToFaceYou_OnlyWhenAsked()
    {
        var r = Landed();
        Run(r, 2f, new RoamSenses { FaceViewer = true });
        Assert.True(r.Pose.Front > 0.95f);
        Run(r, 2f);
        Assert.True(r.Pose.Front < 0.05f);
    }

    [Fact]
    public void ChasesThePointer_AlongItsLedge_AndStopsNearIt()
    {
        var r = Landed();
        var s = Chase(new Vector2(1200, 880));
        bool sideways = false;
        for (int i = 0; i < 12 * 120; i++)
        {
            r.Update(Dt, Unit, s);
            if (r.State == RoamState.Walk && r.Pose.Front < 0.1f) sideways = true;
        }
        Assert.True(sideways);
        Assert.InRange(r.Feet.X, 1200 - 80 * Unit, 1200);
        Assert.Equal(1f, r.Facing);
        Assert.Equal(RoamState.Sit, r.State);
    }

    [Fact]
    public void JumpsUpOntoTheWindowUnderThePointer()
    {
        var window = new Ledge(700, 1100, 700, 42);
        var r = Landed(window);
        var s = Chase(new Vector2(900, 650));
        bool flew = false;
        for (int i = 0; i < 15 * 120 && !(r.Ground is { Owner: 42 } && r.State == RoamState.Sit); i++)
        {
            r.Update(Dt, Unit, s);
            flew |= r.State == RoamState.Air;
        }
        Assert.True(flew);
        Assert.Equal(42, r.Ground?.Owner);
        Assert.Equal(700, r.Feet.Y, 0.01f);
    }

    [Fact]
    public void ClimbsViaAnIntermediateLedge_WhenOneJumpIsTooHigh()
    {
        var mid = new Ledge(500, 800, 600, 7);
        var high = new Ledge(850, 1200, 320, 8);
        var r = Landed(mid, high);
        var s = Chase(new Vector2(1000, 300));
        for (int i = 0; i < 25 * 120 && r.Ground?.Owner != 8; i++) r.Update(Dt, Unit, s);
        Assert.Equal(8, r.Ground?.Owner);
    }

    [Fact]
    public void FallsWhenItsWindowGoesAway()
    {
        var window = new Ledge(300, 700, 600, 5);
        var r = new RoamRig(2);
        r.SetLedges([Floor, window]);
        r.Place(new Vector2(500, 560), Unit);
        Run(r, 1f);
        Assert.Equal(5, r.Ground?.Owner);

        r.SetLedges([Floor]);
        Assert.Equal(RoamState.Air, r.State);
        Run(r, 2f);
        Assert.Equal(900, r.Feet.Y, 0.01f);
    }

    [Fact]
    public void RidesAWindowThatIsDragged()
    {
        var window = new Ledge(300, 700, 600, 5);
        var r = new RoamRig(2);
        r.SetLedges([Floor, window]);
        r.Place(new Vector2(500, 560), Unit);
        Run(r, 1f);
        r.Carry(5, new Vector2(120, -40));
        Assert.Equal(new Vector2(620, 560), r.Feet);
        r.SetLedges([Floor, window.Shifted(120, -40)]);
        Assert.Equal(5, r.Ground?.Owner);
    }

    [Fact]
    public void CurlsUpWhenAsleep_AndSitsUpOnWaking()
    {
        var r = Landed();
        Run(r, 4f, new RoamSenses { Asleep = true });
        Assert.Equal(RoamState.Lie, r.State);
        Assert.True(r.Pose.Lie > 0.9f);
        Assert.True(r.Pose.Front < 0.1f);
        // A real nap ends in a stretch: front legs out first, then a hind leg, then it sits.
        Run(r, 0.1f);
        Assert.Equal(RoamState.Stretch, r.State);
        float bow = 0f, hind = 0f;
        for (int i = 0; i < (int)(RoamRig.StretchTime * 120); i++)
        {
            r.Update(Dt, Unit, default);
            bow = MathF.Max(bow, r.Pose.Bow);
            hind = MathF.Max(hind, r.Pose.HindStretch);
        }
        Assert.True(bow > 0.8f && hind > 0.7f, $"bow {bow}, hind {hind}");
        Run(r, 0.2f);
        Assert.Equal(RoamState.Sit, r.State);
    }

    [Fact]
    public void Busy_StopsAWalk_AndSitsToWash()
    {
        var r = Landed();
        Run(r, 1f, Chase(new Vector2(1400, 800)));
        Assert.Equal(RoamState.Walk, r.State);
        Run(r, 1.5f, new RoamSenses { Busy = true, Lick = true });
        Assert.Equal(RoamState.Sit, r.State);
        Assert.True(r.Pose.Lick > 0.8f && r.Pose.Front < 0.1f);
    }

    [Fact]
    public void PlaysWithTheRope_SittingUp_ThenOnItsBack()
    {
        var r = Landed();
        Run(r, 1.5f, new RoamSenses { Act = RoamAct.Play, FaceX = 600 });
        Assert.True(r.Pose.Front > 0.9f, "bats at it sitting up, facing you");
        Run(r, 2f, new RoamSenses { Act = RoamAct.Play, PlayLie = true, FaceX = 600 });
        Assert.True(r.Pose.Roll > 0.9f && r.Pose.Front < 0.1f, "then rolls onto its back");
        var f = RoamFigure.Side(r.Pose, 1f);
        Assert.True(f.FrontNear.Paw.Y < -60f && f.HindNear.Paw.Y < -60f, "all four paws in the air");
    }

    [Fact]
    public void Eating_PutsTheMuzzleDownAtBowlHeight()
    {
        var f = RoamFigure.Side(new RoamPose { Face = 1f, Dip = 1f }, 1f);
        // The chin (head pivot) comes down to the rim of a bowl (about 30 units high).
        Assert.InRange(f.Neck.Y * RoamFigure.SideScale, -45f, -10f);
    }

    [Fact]
    public void StrokedAtTheBaseOfTheTail_StandsAndRaisesItsRear()
    {
        var r = Landed();
        Run(r, 2f);
        Run(r, 1.5f, new RoamSenses { Petted = true, RumpPet = true });
        Assert.Equal(RoamState.Sit, r.State);
        Assert.True(r.Pose.Sit < 0.1f && r.Pose.Front < 0.1f, $"sit {r.Pose.Sit}, front {r.Pose.Front}");
        Assert.True(r.Pose.RumpUp > 0.8f);
    }

    [Fact]
    public void BaseOfTheTail_IsForStroking_FromEitherView()
    {
        var side = new RoamPose { Face = 1f, Sit = 0f };
        var f = RoamFigure.Side(side, 1f);
        Assert.Equal(HitPart.Rump, RoamFigure.HitTest(f.TailBase * RoamFigure.SideScale, side, 1f));
        Assert.Equal(HitPart.Body, RoamFigure.HitTest(f.Torso * RoamFigure.SideScale, side, 1f));
        var front = new RoamPose { Front = 1f, Face = 1f };
        Assert.Equal(HitPart.Rump, RoamFigure.HitTest(new Vector2(44f, -30f), front, 1f));
    }

    [Fact]
    public void Thrown_KeepsMomentum_ThenLands()
    {
        var r = Landed();
        for (int i = 0; i < 10; i++) r.Hold(new Vector2(400 + i * 10, 500), Dt);
        Assert.Equal(RoamState.Held, r.State);
        r.Release();
        Assert.Equal(RoamState.Air, r.State);
        Run(r, 3f);
        Assert.True(r.Feet.X > 500);
        Assert.Equal(900, r.Feet.Y, 0.01f);
    }

    [Fact]
    public void StaysOnScreen_WhenThrownAtTheEdge()
    {
        var r = Landed();
        for (int i = 0; i < 10; i++) r.Hold(new Vector2(1500 + i * 30, 700), Dt);
        r.Release();
        Run(r, 3f);
        Assert.InRange(r.Feet.X, 0, 1600);
    }

    [Fact]
    public void WandersOnItsOwn_WhenLeftAlone()
    {
        var r = Landed();
        float start = r.Feet.X;
        Run(r, 40f);
        Assert.NotEqual(start, r.Feet.X);
    }

    [Fact]
    public void HitTest_FindsHeadAndBody_InBothViews()
    {
        var front = new RoamPose { Front = 1f, Face = 1f };
        Assert.Equal(HitPart.Head, RoamFigure.HitTest(new Vector2(0, -150), front, 1f));
        Assert.Equal(HitPart.Body, RoamFigure.HitTest(new Vector2(0, -40), front, 1f));
        Assert.Equal(HitPart.None, RoamFigure.HitTest(new Vector2(140, -40), front, 1f));

        var left = new RoamPose { Front = 0f, Face = -1f, Move = 1f };
        var f = RoamFigure.Side(left, 1f);
        Assert.Equal(HitPart.Head, RoamFigure.HitTest(new Vector2(-f.Neck.X, f.Neck.Y - 30), left, 1f));
        Assert.Equal(HitPart.Body, RoamFigure.HitTest(new Vector2(-f.Torso.X, f.Torso.Y), left, 1f));
    }

    [Fact]
    public void WalkCycle_AlwaysKeepsTwoPawsOnTheGround()
    {
        var pose = new RoamPose { Face = 1f, Move = 1f };
        for (int i = 0; i < 24; i++)
        {
            var f = RoamFigure.Side(pose with { GaitPhase = i / 24f }, 1f);
            int down = new[] { f.FrontNear, f.FrontFar, f.HindNear, f.HindFar }.Count(l => l.Paw.Y > -2.5f);
            Assert.True(down >= 2, $"phase {i}: only {down} paws down");
        }
    }
}
