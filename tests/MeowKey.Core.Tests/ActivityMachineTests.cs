using System.Numerics;
using MeowKey.Core.Behavior;

namespace MeowKey.Core.Tests;

public class ActivityMachineTests
{
    private const float Dt = 1f / 30;

    private static ActivityMachine New(float sleepy = 30, float asleep = 120) =>
        new(seed: 1) { SleepyDelay = sleepy, AsleepDelay = asleep };

    private static void Idle(ActivityMachine m, float seconds)
    {
        for (int i = 0; i < (int)(seconds / Dt); i++) m.Update(Dt, input: false, petHeld: false);
    }

    [Fact]
    public void StartsActive() => Assert.Equal(Activity.Active, New().State);

    [Fact]
    public void BecomesSleepy_ThenAsleep()
    {
        var m = New(sleepy: 5, asleep: 10);
        Idle(m, 5.5f);
        Assert.Equal(Activity.Sleepy, m.State);
        Assert.True(m.Output.LidFloor > 0.3f);
        Idle(m, 5f);
        Assert.Equal(Activity.Asleep, m.State);
        Assert.Equal(1f, m.Output.LidFloor);
        Assert.True(m.Output.SleepBlend > 0.99f);
        Assert.True(m.IsAsleep);
    }

    [Fact]
    public void InputWhileAsleep_Wakes_WithMeow_ThenActive()
    {
        var m = New(sleepy: 5, asleep: 6);
        Idle(m, 7f);
        m.Update(Dt, input: true, petHeld: false);
        Assert.Equal(Activity.Waking, m.State);
        Assert.True(m.TakeMeow());
        Assert.False(m.TakeMeow()); // consumed
        Idle(m, 3.6f);              // stretch + head shake, still before getting sleepy again
        Assert.True(m.State is Activity.Active or Activity.Idle);
        Assert.Equal(0f, m.Output.LidFloor);
    }

    [Fact]
    public void InputKeepsCatAwake()
    {
        var m = New(sleepy: 2);
        for (int i = 0; i < 300; i++) m.Update(Dt, input: i % 30 == 0, petHeld: false);
        Assert.NotEqual(Activity.Sleepy, m.State);
        Assert.NotEqual(Activity.Asleep, m.State);
    }

    [Fact]
    public void Petting_StartsPurr_AndStopsOnRelease()
    {
        var m = New();
        for (int i = 0; i < 10; i++) m.Update(Dt, input: false, petHeld: true);
        Assert.Equal(Activity.Petted, m.State);
        Assert.True(m.Output.Happy > 0.99f);
        Assert.True(m.IsPurring);
        m.Update(Dt, input: false, petHeld: false);
        Assert.NotEqual(Activity.Petted, m.State);
        Assert.False(m.IsPurring);
    }

    [Fact]
    public void QuickClickOnHead_IsNotPetting()
    {
        var m = New();
        m.Update(Dt, input: false, petHeld: true);
        m.Update(Dt, input: false, petHeld: false);
        Assert.NotEqual(Activity.Petted, m.State);
    }

    [Fact]
    public void Daydreams_SometimesWhenIdle_AndReturns()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        bool dreamed = false, returned = false;
        for (int i = 0; i < (int)(120 / Dt); i++)
        {
            m.Update(Dt, false, false);
            if (m.State == Activity.Daydream) dreamed = true;
            else if (dreamed) returned = true;
        }
        Assert.True(dreamed);
        Assert.True(returned);
    }

    [Fact]
    public void Daydream_LooksStraightAhead()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        for (int i = 0; i < (int)(120 / Dt) && m.State != Activity.Daydream; i++) m.Update(Dt, false, false);
        Assert.Equal(Activity.Daydream, m.State);
        Assert.NotNull(m.Output.Gaze);
    }

    private static void Run(ActivityMachine m, float seconds, Senses s)
    {
        for (int i = 0; i < (int)(seconds / Dt); i++) m.Update(Dt, s);
    }

    [Fact]
    public void Sleepy_Yawns()
    {
        var m = New(sleepy: 2, asleep: 1000);
        float maxMouth = 0;
        for (int i = 0; i < (int)(6 / Dt); i++) { m.Update(Dt, false, false); maxMouth = MathF.Max(maxMouth, m.Output.MouthOpen); }
        Assert.Equal(Activity.Sleepy, m.State);
        Assert.True(maxMouth > 0.9f);
    }

    [Fact]
    public void DeepSleep_Snores_ThenStretchesOnWaking()
    {
        var m = New(sleepy: 1, asleep: 2);
        Idle(m, 10f);
        Assert.True(m.IsSnoring);
        Assert.Equal(1f, m.Output.Snore);
        Assert.True(m.Output.TailBase > 0.3f); // tail lies on the desk
        m.Update(Dt, true, false);
        float maxStretch = 0;
        for (int i = 0; i < (int)(1.5f / Dt); i++) { m.Update(Dt, false, false); maxStretch = MathF.Max(maxStretch, m.Output.StretchBlend); }
        Assert.True(maxStretch > 0.9f);
        Assert.False(m.IsSnoring);
    }

    [Fact]
    public void Grooms_WithAPawInFrontOfTheFace()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        bool groomed = false;
        for (int i = 0; i < (int)(200 / Dt) && !groomed; i++)
        {
            m.Update(Dt, false, false);
            if (m.State == Activity.Grooming && m.Output.Paw is { InFront: true }) groomed = true;
        }
        Assert.True(groomed);
        m.Update(Dt, true, false);
        Assert.Equal(Activity.Grooming, m.State); // the mouse moving about doesn't stop a wash
        m.Update(Dt, new Senses { Input = true, KeysPressed = 1 });
        Assert.NotEqual(Activity.Grooming, m.State); // typing does
    }

    [Fact]
    public void AWash_EndsWithLickingTheFlank()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        m.Groom();
        bool flank = false;
        for (int i = 0; i < (int)(9 / Dt) && m.State == Activity.Grooming; i++)
        {
            m.Update(Dt, false, false);
            if (m.Output.LickBody > 0.5f && m.Output.Paw is null && m.Output.Tongue > 0f) flank = true;
        }
        Assert.True(flank);
    }

    [Fact]
    public void ABigFright_Hisses_Once()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        Assert.True(m.Scare(1f, 0f, force: true));
        Assert.True(m.TakeHiss());
        Assert.False(m.TakeHiss());
    }

    [Fact]
    public void SuddenClick_AfterLongIdle_Startles()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        Idle(m, 8f);
        m.Update(Dt, new Senses { Input = true, Clicks = 1 });
        m.Update(Dt, new Senses());
        Run(m, 0.25f, new Senses());
        Assert.True(m.Output.EarBack > 0.5f);
        Assert.Equal(1f, m.Output.DilationBoost);
    }

    [Fact]
    public void FastTyping_Excites_TailSwaysFaster()
    {
        var m = New();
        for (int i = 0; i < (int)(3 / Dt); i++) m.Update(Dt, new Senses { Input = true, KeysPressed = 1 }); // 30 keys/s
        Assert.True(m.Excitement > 0.8f);
        Assert.True(m.Output.TailSpeed > 2f);
    }

    [Fact]
    public void FranticClicking_Annoys()
    {
        var m = New();
        for (int i = 0; i < 6; i++) m.Update(Dt, new Senses { Input = true, Clicks = 1 });
        Assert.True(m.IsAnnoyed);
        Assert.True(m.Output.EarBack > 0.9f);
        Run(m, 4f, new Senses());
        Assert.False(m.IsAnnoyed);
    }

    [Fact]
    public void LongPetting_Kneads()
    {
        var m = New();
        Run(m, 4f, new Senses { PetHeld = true });
        Assert.Equal(Activity.Petted, m.State);
        Assert.True(m.Output.KneadBlend > 0.9f);
    }

    [Fact]
    public void PointerWigglingInFrontOfFace_GetsSwatted()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        bool swatted = false;
        for (int i = 0; i < (int)(5 / Dt) && !swatted; i++)
        {
            var c = new Vector2(30f * MathF.Sin(i * 0.9f), 10f);
            m.Update(Dt, new Senses { Cursor = c });
            if (m.Output.Paw is { InFront: true, Lift: > 1f }) swatted = true;
        }
        Assert.True(swatted);
    }

    [Fact]
    public void PointerResting_NearFace_TiltsHeadCuriously()
    {
        var m = New(sleepy: 1000, asleep: 2000);
        Run(m, 2f, new Senses { Cursor = new Vector2(100, -20) });
        Assert.True(MathF.Abs(m.Output.TiltBias) > 0.15f);
        Assert.True(m.Output.EarPerk > 0.9f);
    }

    [Fact]
    public void DisabledSleep_NeverSleeps()
    {
        var m = New(sleepy: 0, asleep: 0);
        Idle(m, 300f);
        Assert.NotEqual(Activity.Sleepy, m.State);
        Assert.NotEqual(Activity.Asleep, m.State);
    }
}

public class ParticlesTests
{
    [Fact]
    public void ParticlesExpire_AndCountIsBounded()
    {
        var p = new Particles(seed: 1);
        for (int i = 0; i < 600; i++) { p.Emit(ParticleKind.Heart, 0.5f); p.Update(1f / 60); }
        Assert.True(p.Count <= Particles.MaxParticles);
        for (int i = 0; i < 600; i++) p.Update(1f / 60);
        Assert.Equal(0, p.Count);
    }

    [Fact]
    public void Particles_RiseAndFade()
    {
        var p = new Particles(seed: 2);
        p.Spawn(ParticleKind.Z, new(0, 0));
        p.Update(0.5f);
        var q = p.Items[0];
        Assert.True(q.Position.Y < 0f);
        Assert.InRange(q.Alpha, 0f, 1f);
    }
}
