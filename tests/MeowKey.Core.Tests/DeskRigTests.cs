using System.Numerics;
using MeowKey.Core.Desk;

namespace MeowKey.Core.Tests;

public class DeskRigTests
{
    private const float Dt = 1f / 120;
    private static readonly SceneLayout L = new();

    private static void Run(DeskRig r, float seconds)
    {
        for (int i = 0; i < (int)(seconds * 120); i++) r.Update(Dt);
    }

    private static Vector2 Key(ushort code) => L.KeyCenter(KeyboardLayout.Find(code)!.Value);

    /// <summary>Runs the rig and reports how close a paw came to a point and how hard it pressed.</summary>
    private static (float closest, float press) Track(DeskRig r, float seconds, Hand hand, Vector2 point)
    {
        float closest = float.MaxValue, press = 0f;
        for (int i = 0; i < (int)(seconds * 120); i++)
        {
            r.Update(Dt);
            var pose = r.Pose;
            var paw = hand == Hand.Left ? pose.LeftPaw : pose.RightPaw;
            closest = MathF.Min(closest, Vector2.Distance(paw, point));
            press = MathF.Max(press, hand == Hand.Left ? pose.LeftPress : pose.RightPress);
        }
        return (closest, press);
    }

    /// <summary>A typing paw lands on the key it presses, not short of it.</summary>
    private static void AssertTouches(DeskRig r, Hand hand, ushort code)
    {
        var (closest, press) = Track(r, 0.2f, hand, Key(code));
        Assert.True(closest < 2.5f, $"closest {closest}");
        Assert.True(press > 0.5f, $"press {press}");
    }

    [Fact]
    public void LeftKey_MovesLeftPaw_TowardKey()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnKeyDown(0x10); // Q
        AssertTouches(r, Hand.Left, 0x10);
        // The other paw only rises into the ready stance above its home key.
        Assert.True(Vector2.Distance(r.Pose.RightPaw, L.PawRestRight) < 20f);
        Assert.True(r.Pose.RightPress < 0.1f);
    }

    [Fact]
    public void RightKey_MovesRightPaw()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnKeyDown(0x19); // P
        AssertTouches(r, Hand.Right, 0x19);
    }

    [Fact]
    public void OneHanded_WhileMousing_FreePawTypesEverything_MousePawStays()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseMove(10, 0);
        Run(r, 1f);                       // mouse used a second ago: still one-handed
        Assert.True(r.OneHanded);
        r.OnKeyDown(0x19);                // P, a right-hand key
        AssertTouches(r, Hand.Left, 0x19);
        Assert.True(r.Pose.MouseHold > 0.9f);
    }

    [Fact]
    public void WhileTyping_PawTapsAndSpringsBackUp_EvenIfKeyIsHeld()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnKeyDown(0x21); // F
        Run(r, 0.1f);
        r.OnKeyUp(0x21);
        Run(r, 0.3f);
        Assert.True(r.Engage > 0.5f);
        r.OnKeyDown(0x10); // Q, held down
        AssertTouches(r, Hand.Left, 0x10);
        Run(r, 0.15f);
        Assert.True(r.Pose.LeftLift > 0.5f);
        Assert.True(Vector2.Distance(r.Pose.LeftPaw, Key(0x10)) > 8f);
    }

    [Fact]
    public void TwoHanded_AfterLettingGoOfTheMouse()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseMove(10, 0);
        Run(r, DeskRig.MouseHoldTime + 0.5f);
        Assert.False(r.OneHanded);
        r.OnKeyDown(0x19);
        AssertTouches(r, Hand.Right, 0x19);
    }

    [Fact]
    public void FastTyping_LiftsLess()
    {
        var slow = new DeskRig(L, seed: 1);
        slow.OnKeyDown(0x10);
        slow.Update(0.02f);
        float slowLift = slow.Pose.LeftLift;

        var fast = new DeskRig(L, seed: 1);
        ushort[] keys = [0x1E, 0x1F, 0x20, 0x21, 0x22, 0x1E, 0x1F, 0x20];
        foreach (var k in keys) { fast.OnKeyDown(k); fast.Update(0.06f); fast.OnKeyUp(k); fast.Update(0.04f); }
        Assert.True(fast.TypingSpeed >= 7f);
        fast.OnKeyDown(0x10);
        fast.Update(0.02f);
        Assert.True(fast.Pose.LeftLift < slowLift);
    }

    [Fact]
    public void Struck_ReportsTheTypingPaw()
    {
        var r = new DeskRig(L, seed: 1);
        Hand? got = null;
        r.Struck += h => got = h;
        r.OnKeyDown(0x10);
        Assert.Equal(Hand.Left, got);
    }

    [Fact]
    public void KeyUp_ReleasesPress_AndPawReturnsToRest()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnKeyDown(0x10);
        Run(r, 0.1f);
        r.OnKeyUp(0x10);
        Run(r, 0.2f);
        Assert.True(r.Pose.LeftPress < 0.1f);
        // Still in the typing stance: the paw waits raised over its home key.
        Assert.True(r.Pose.LeftLift > 0.5f);
        Assert.True(r.Engage > 0.5f);
        // Once typing has stopped for a while, the paw settles back down.
        Run(r, 3f);
        Assert.True(r.Engage < 0.05f);
        Assert.True(Vector2.Distance(r.Pose.LeftPaw, L.PawRestLeft) < 2f);
        Assert.True(r.Pose.LeftLift < 0.05f);
    }

    [Fact]
    public void PressedKey_Glows_ThenFades()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnKeyDown(0x1E);
        r.Update(Dt);
        Assert.True(r.KeyGlow(0x1E) > 0.9f);
        Assert.True(r.IsKeyDown(0x1E));
        r.OnKeyUp(0x1E);
        Run(r, 1f);
        Assert.Equal(0f, r.KeyGlow(0x1E));
        Assert.False(r.IsKeyDown(0x1E));
    }

    [Fact]
    public void KeyRepeat_DoesNotRetrigger()
    {
        var r = new DeskRig(L, seed: 1);
        Assert.True(r.OnKeyDown(0x1E));
        Assert.False(r.OnKeyDown(0x1E)); // auto-repeat while held
    }

    [Fact]
    public void MouseMove_PutsRightPawOnMouse_ThenReturns()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseMove(40, 0);
        Run(r, 0.3f);
        Assert.True(r.Pose.MouseHold > 0.9f);
        Assert.True(Vector2.Distance(r.Pose.RightPaw, L.MousePalm(L.MouseRest + r.Pose.MouseOffset)) < 3f);
        Assert.True(r.Pose.MouseOffset.X > 0f);
        Run(r, 3f);
        Assert.True(r.Pose.MouseHold < 0.1f);
        Assert.True(r.Pose.MouseOffset.Length() < 0.5f);
    }

    [Fact]
    public void MouseOffset_IsBounded()
    {
        var r = new DeskRig(L, seed: 1);
        for (int i = 0; i < 100; i++) { r.OnMouseMove(500, -500); r.Update(Dt); }
        var max = L.MouseRange.Length() + DeskRig.MaxJiggle + 0.01f;
        Assert.True(r.Pose.MouseOffset.Length() <= max);
    }

    [Fact]
    public void MiniMouse_FollowsPointer()
    {
        var r = new DeskRig(L, seed: 1) { Pointer = new Vector2(1, 0) };
        Run(r, 1f);
        Assert.True(r.Pose.MouseOffset.X > L.MouseRange.X * 0.9f);
        r.Pointer = new Vector2(-1, -1);
        Run(r, 1f);
        Assert.True(r.Pose.MouseOffset.X < -L.MouseRange.X * 0.9f);
        Assert.True(r.Pose.MouseOffset.Y < -L.MouseRange.Y * 0.9f);
    }

    [Fact]
    public void PawAction_MovesPaw_InFront_AndTypingCancelsIt()
    {
        var r = new DeskRig(L, seed: 1);
        var mouth = L.HeadCenter + new Vector2(0, 30);
        r.SetPawAction(Hand.Left, mouth, 1f, inFront: true);
        Run(r, 0.5f);
        Assert.True(Vector2.Distance(r.Pose.LeftPaw, mouth) < 3f);
        Assert.True(r.Pose.LeftInFront);
        r.OnKeyDown(0x10);
        r.Update(Dt);
        Assert.False(r.Pose.LeftInFront);
    }

    [Fact]
    public void Kneading_AlternatesPresses()
    {
        var r = new DeskRig(L, seed: 1) { KneadBlend = 1f };
        float maxL = 0, maxR = 0;
        bool alternated = false;
        for (int i = 0; i < 240; i++)
        {
            r.Update(Dt);
            maxL = MathF.Max(maxL, r.Pose.LeftPress);
            maxR = MathF.Max(maxR, r.Pose.RightPress);
            if (r.Pose.LeftPress > 0.6f && r.Pose.RightPress < 0.2f) alternated = true;
        }
        Assert.True(maxL > 0.6f && maxR > 0.6f && alternated);
    }

    [Fact]
    public void IsPawFree_FalseWhileTypingOrMousing()
    {
        var r = new DeskRig(L, seed: 1);
        Run(r, 1f);
        Assert.True(r.IsPawFree(Hand.Left));
        r.OnKeyDown(0x10);
        Assert.False(r.IsPawFree(Hand.Left));
        r.OnMouseMove(5, 0);
        r.Update(Dt);
        Assert.False(r.IsPawFree(Hand.Right));
    }

    [Fact]
    public void RightKey_WhileMousing_UsesLeftHand()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseMove(10, 0);
        r.Update(Dt);
        r.OnKeyDown(0x19); // P (right side)
        AssertTouches(r, Hand.Left, 0x19);
        Assert.True(r.Pose.MouseHold > 0.9f);
    }

    [Fact]
    public void MouseButtons_AndWheel()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseButton(MouseButton.Left, true);
        r.Update(Dt);
        Assert.True(r.Pose.MouseLeftDown);
        r.OnMouseButton(MouseButton.Left, false);
        r.OnWheel(120);
        Run(r, 0.2f);
        Assert.False(r.Pose.MouseLeftDown);
        Assert.True(r.Pose.WheelAngle > 0.1f);
    }

    [Fact]
    public void Space_UsesFreeHand()
    {
        var r = new DeskRig(L, seed: 1);
        r.OnMouseMove(10, 0);
        r.Update(Dt);
        r.OnKeyDown(0x39);
        Run(r, 0.15f);
        Assert.True(Vector2.Distance(r.Pose.LeftPaw, Key(0x39)) < 25f); // space is wide; left paw went there
        Assert.True(r.Pose.MouseHold > 0.9f);
    }

    [Fact]
    public void Privacy_PressesSomeKeyOnSameSide_NotTheRealOne()
    {
        var r = new DeskRig(L, seed: 3) { Privacy = true };
        int same = 0;
        for (int i = 0; i < 20; i++)
        {
            r.OnKeyDown(0x1E); // A
            var shown = r.LastShownKey;
            Assert.Equal(Hand.Left, KeyboardLayout.Find(shown)!.Value.Hand);
            if (shown == 0x1E) same++;
            r.OnKeyUp(0x1E);
            r.Update(Dt);
        }
        Assert.True(same < 10);
    }

    [Fact]
    public void LastActivity_Tracked()
    {
        var r = new DeskRig(L, seed: 1);
        Run(r, 1f);
        Assert.True(r.SecondsSinceInput >= 0.99f);
        r.OnKeyDown(0x10);
        Assert.Equal(0f, r.SecondsSinceInput);
    }

    [Fact]
    public void KeyPress_PopsItsLetter_ThenItFades()
    {
        var r = new DeskRig(L, 1);
        r.OnKeyDown(0x20); // D
        var pop = Assert.Single(r.KeyPops);
        Assert.Equal("D", pop.Label);
        Assert.Equal(Key(0x20), pop.Origin);
        Run(r, DeskRig.PopLife + 0.05f);
        Assert.Empty(r.KeyPops);
    }

    [Fact]
    public void NoLetterPops_InPrivacyMode_OrForStandInKeys_OrWhenOff()
    {
        var r = new DeskRig(L, 1) { Privacy = true };
        r.OnKeyDown(0x20);
        Assert.Empty(r.KeyPops);

        r = new DeskRig(L, 1);
        r.OnKeyDown(0x02); // "1" stands in as Q on the mini keyboard
        Assert.Empty(r.KeyPops);

        r = new DeskRig(L, 1) { ShowKeyPops = false };
        r.OnKeyDown(0x20);
        Assert.Empty(r.KeyPops);
    }

    [Fact]
    public void LetterPops_AreCapped()
    {
        var r = new DeskRig(L, 1);
        ushort[] codes = [0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1E, 0x1F];
        foreach (var c in codes) { r.OnKeyDown(c); r.OnKeyUp(c); }
        Assert.True(r.KeyPops.Count <= 8);
        Assert.Equal("S", r.KeyPops[^1].Label);
    }

    [Fact]
    public void MiniMouse_MovesOnlyALittle_AndGlides()
    {
        var r = new DeskRig(L, 1) { Pointer = new Vector2(1f, 1f) };
        r.OnMouseMove(1, 1);
        Run(r, 0.05f);
        float early = r.Pose.MouseOffset.X;
        Run(r, 2f);
        var settled = r.Pose.MouseOffset;
        Assert.InRange(settled.X, L.MouseRange.X - 0.5f, L.MouseRange.X + 3.5f);
        Assert.True(settled.Length() < 12f, $"{settled}");
        Assert.True(early < settled.X * 0.6f, $"early {early} vs {settled.X}");
    }
}
