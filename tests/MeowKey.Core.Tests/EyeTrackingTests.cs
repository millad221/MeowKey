using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Tests;

public class EyeTrackingTests
{
    [Fact]
    public void FarRight_PupilFullyRight_SmallDilation()
    {
        var (p, d, h) = EyeTracking.Compute(new(1000, 0));
        Assert.True(p.X > 0.99f && MathF.Abs(p.Y) < 1e-4f);
        Assert.True(d < 0.01f);
        Assert.True(h.X > 0.5f);
    }

    [Fact]
    public void Near_LargeDilation() => Assert.True(EyeTracking.Compute(new(20, 10)).dilation > 0.95f);

    [Fact]
    public void ZeroDelta_IsCentred()
    {
        var (p, _, h) = EyeTracking.Compute(Vector2.Zero);
        Assert.Equal(Vector2.Zero, p);
        Assert.Equal(Vector2.Zero, h);
    }

    [Fact]
    public void PupilMagnitudeNeverExceedsOne()
    {
        for (int x = -2000; x <= 2000; x += 37)
            for (int y = -2000; y <= 2000; y += 41)
                Assert.True(EyeTracking.Compute(new(x, y)).pupil.Length() <= 1.0001f);
    }
}

public class CatRigTests
{
    [Fact]
    public void PupilsFollowCursor_OverTime()
    {
        var r = new CatRig(1);
        for (int i = 0; i < 120; i++) r.Update(1f / 120, new Vector2(-800, 0));
        Assert.True(r.Pose.Pupil.X < -0.9f);
        Assert.True(r.Pose.HeadLook.X < -0.3f);
    }

    [Fact]
    public void Attention_OverridesCursor()
    {
        var r = new CatRig(1);
        for (int i = 0; i < 120; i++) r.Update(1f / 120, new Vector2(-800, 0), new Vector2(0, 120), 1f);
        Assert.True(r.Pose.Pupil.Y > 0.9f);
        Assert.True(MathF.Abs(r.Pose.Pupil.X) < 0.1f);
    }

    [Fact]
    public void UnknownCursor_EyesReturnToCentre()
    {
        var r = new CatRig(1);
        for (int i = 0; i < 120; i++) r.Update(1f / 120, new Vector2(-800, 0));
        for (int i = 0; i < 240; i++) r.Update(1f / 120, null);
        Assert.True(r.Pose.Pupil.Length() < 0.05f);
    }

    [Fact]
    public void PoseValuesStayInRange_ForTenMinutes()
    {
        var r = new CatRig(2);
        var rng = new Rng(3);
        for (int i = 0; i < 120 * 600; i++)
        {
            r.Update(1f / 120, new Vector2(rng.Range(-1500, 1500), rng.Range(-1500, 1500)));
            var p = r.Pose;
            Assert.InRange(p.LidClosure, 0f, 1f);
            Assert.InRange(p.Breath, 0f, 1f);
            Assert.InRange(p.PupilDilation, -0.1f, 1.1f);
            Assert.True(p.Pupil.Length() < 1.3f);
            Assert.InRange(p.HeadTilt, -0.3f, 0.3f);
        }
    }

    [Fact]
    public void NeedsFullRate_FalseWhenCursorStill_AfterSettling()
    {
        var r = new CatRig(4);
        bool sawFalse = false;
        for (int i = 0; i < 120 * 10; i++)
        {
            r.Update(1f / 120, new Vector2(100, 0));
            if (i > 240 && !r.NeedsFullRate) sawFalse = true;
        }
        Assert.True(sawFalse);
    }

    [Fact]
    public void NeedsFullRate_TrueRightAfterCursorJump()
    {
        var r = new CatRig(4);
        for (int i = 0; i < 600; i++) r.Update(1f / 120, new Vector2(100, 0));
        r.Update(1f / 120, new Vector2(-900, -300));
        Assert.True(r.NeedsFullRate);
    }

    [Fact]
    public void Asleep_ClosesEyes_AndDroopsHead_EmitsZ()
    {
        var r = new CatRig(6);
        r.Apply(new MeowKey.Core.Behavior.ActivityOutput { LidFloor = 1f, HeadDroop = 20f, SleepBlend = 1f, BreathRate = 0.55f });
        for (int i = 0; i < 120 * 6; i++) r.Update(1f / 120, Vector2.Zero);
        Assert.True(r.Pose.LidClosure > 0.98f);
        Assert.True(r.Pose.HeadOffset.Y > 15f);
        Assert.True(r.Particles.Count > 0);
    }

    [Fact]
    public void Nudge_SwingsHead_ThenSettles()
    {
        var r = new CatRig(6);
        r.Nudge(new Vector2(800, 0));
        r.Update(1f / 60, Vector2.Zero);
        r.Update(1f / 60, Vector2.Zero);
        Assert.True(r.Pose.HeadOffset.X < -0.5f);
        for (int i = 0; i < 600; i++) r.Update(1f / 120, Vector2.Zero);
        Assert.True(MathF.Abs(r.Pose.HeadOffset.X) < 0.5f);
    }

    [Fact]
    public void HugeDt_IsClamped_NoNaN()
    {
        var r = new CatRig(5);
        r.Update(10f, new Vector2(50, 50));
        Assert.False(float.IsNaN(r.Pose.Pupil.X));
        Assert.False(float.IsNaN(r.Pose.Tail.Points[^1].X));
    }
}
