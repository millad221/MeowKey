using System.Numerics;
using MeowKey.Core.Audio;
using MeowKey.Core.Behavior;
using MeowKey.Core.Vision;

namespace MeowKey.Core.Tests;

public class FearTests
{
    private const float Dt = 1f / 60;

    private static ActivityMachine Awake(uint seed = 3)
    {
        var m = new ActivityMachine(seed);
        for (int i = 0; i < 60; i++) m.Update(Dt, input: true, petHeld: false);
        return m;
    }

    [Fact]
    public void AStrongScare_PuffsTheTail_FlattensTheEars_AndPasses()
    {
        var m = Awake();
        int tries = 0;
        while (!m.Scare(1f) && tries++ < 20) for (int i = 0; i < 25 * 60; i++) m.Update(Dt, false, false);
        Assert.True(m.IsScared);
        for (int i = 0; i < 20; i++) m.Update(Dt, false, false);
        var o = m.Output;
        Assert.True(o.Fear > 0.4f && o.TailPuff > 0.4f && o.EarBack > 0.4f);
        for (int i = 0; i < 4 * 60; i++) m.Update(Dt, false, false);
        Assert.False(m.IsScared);
        Assert.Equal(0f, m.Output.Fear);
    }

    [Fact]
    public void RightAfterAFright_ThereIsACalmSpell()
    {
        var m = Awake();
        int tries = 0;
        while (!m.Scare(1f) && tries++ < 20) for (int i = 0; i < 25 * 60; i++) m.Update(Dt, false, false);
        for (int i = 0; i < 4 * 60; i++) m.Update(Dt, false, false);
        Assert.False(m.Scare(1f));
    }

    [Fact]
    public void RepeatedScares_LoseTheirEffect()
    {
        int frightened = 0;
        for (uint seed = 0; seed < 40; seed++)
        {
            var m = Awake(seed);
            for (int k = 0; k < 8; k++)
            {
                if (m.Scare(1f) && k >= 4) frightened++;
                for (int i = 0; i < 25 * 60; i++) m.Update(Dt, false, false);
            }
        }
        // Late scares (the 5th to 8th in a row) almost never work any more.
        Assert.True(frightened < 8, $"{frightened}");
    }

    [Fact]
    public void NoFright_WhileBeingPetted_OrWhenTurnedOff()
    {
        var m = Awake();
        for (int i = 0; i < 60; i++) m.Update(Dt, true, true);
        for (int k = 0; k < 10; k++) Assert.False(m.Scare(1f));
        var off = Awake();
        off.CanBeScared = false;
        for (int k = 0; k < 10; k++) Assert.False(off.Scare(1f));
    }

    [Fact]
    public void HearingItsName_WakesIt_LooksAtYou_AndAnswers()
    {
        var m = new ActivityMachine(1) { SleepyDelay = 1, AsleepDelay = 2 };
        for (int i = 0; i < 4 * 60; i++) m.Update(Dt, false, false);
        Assert.True(m.IsAsleep);
        m.HearName();
        Assert.True(m.TakeMeow());
        for (int i = 0; i < 90; i++) m.Update(Dt, false, false);
        Assert.False(m.IsAsleep);
        Assert.True(m.Output.Called);
        Assert.Equal(Vector2.Zero, m.Output.Gaze);
        Assert.True(m.Output.Happy > 0.5f);
    }

    [Fact]
    public void AWave_IsAnsweredWithARaisedPaw()
    {
        var m = Awake();
        m.SeeWave();
        m.Update(Dt, false, false);
        Assert.NotNull(m.Output.Paw);
        Assert.True(m.Output.Paw!.Value.InFront);
    }
}

public class VoiceTests
{
    /// <summary>A made-up "word": a voiced sound whose pitch and brightness follow a pattern.</summary>
    private static float[] Word(float f0Start, float f0End, float formant, float seconds, int seed)
    {
        var rng = new MeowKey.Core.Numerics.Rng((uint)seed);
        int n = (int)(seconds * Dsp.Rate);
        var s = new float[n];
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float f0 = f0Start + (f0End - f0Start) * u;
            ph += 2 * Math.PI * f0 / Dsp.Rate;
            float v = 0f;
            for (int k = 1; k < 20; k++)
            {
                float fk = f0 * k;
                float amp = 1f / (1f + MathF.Pow((fk - formant * (0.7f + 0.6f * u)) / 300f, 2f));
                v += amp * (float)Math.Sin(ph * k);
            }
            s[i] = 0.2f * v * MathF.Sin(MathF.PI * u) + 0.003f * (rng.NextFloat() - 0.5f);
        }
        return s;
    }

    [Fact]
    public void Fft_FindsASineAtItsBin()
    {
        var re = new float[64];
        var im = new float[64];
        for (int i = 0; i < 64; i++) re[i] = MathF.Sin(2 * MathF.PI * 5 * i / 64);
        Dsp.Fft(re, im);
        int peak = 0;
        for (int k = 1; k < 32; k++) if (re[k] * re[k] + im[k] * im[k] > re[peak] * re[peak] + im[peak] * im[peak]) peak = k;
        Assert.Equal(5, peak);
    }

    [Fact]
    public void TheLearnedName_IsRecognised_AndOtherWordsAreNot()
    {
        var examples = new[] { Word(220, 300, 900, 0.62f, 1), Word(225, 305, 880, 0.66f, 2), Word(215, 295, 920, 0.6f, 3) }
            .Select(w => Dsp.Mfcc(w)).ToList();
        var profile = VoiceProfile.Learn(examples, 0.63f);
        Assert.True(profile.IsTrained);

        Assert.True(profile.Matches(Dsp.Mfcc(Word(222, 302, 905, 0.64f, 9)), 0.64f));
        Assert.False(profile.Matches(Dsp.Mfcc(Word(300, 180, 2200, 0.64f, 9)), 0.64f));
        Assert.False(profile.Matches(Dsp.Mfcc(Word(222, 302, 905, 1.6f, 9)), 1.6f)); // far too long
    }

    [Fact]
    public void Listener_FindsWordsBetweenPauses_AndBangs()
    {
        var l = new VoiceListener();
        var heard = new List<Heard>();
        short[] Pcm(float[] s) => s.Select(v => (short)Math.Clamp(v * 32767f, -32767f, 32767f)).ToArray();
        l.Feed(new short[Dsp.Rate], heard);                    // a second of silence
        l.Feed(Pcm(Word(220, 300, 900, 0.6f, 1)), heard);
        l.Feed(new short[Dsp.Rate / 2], heard);
        var word = Assert.Single(heard, h => h.Kind == HeardKind.Word);
        Assert.InRange(word.Seconds, 0.4f, 0.8f);

        heard.Clear();
        l.Feed(new short[Dsp.Rate / 2], heard);
        var bang = new short[800];
        for (int i = 0; i < bang.Length; i++) bang[i] = (short)(i % 2 == 0 ? 25000 : -25000);
        l.Feed(bang, heard);
        Assert.Contains(heard, h => h.Kind == HeardKind.Loud);
    }

    [Fact]
    public void Profile_SurvivesSaveAndLoad()
    {
        var path = Path.Combine(Path.GetTempPath(), "meowkey-voice-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var p = VoiceProfile.Learn([Dsp.Mfcc(Word(220, 300, 900, 0.6f, 1)), Dsp.Mfcc(Word(225, 300, 900, 0.6f, 2))], 0.6f);
            p.Save(path);
            var back = VoiceProfile.Load(path);
            Assert.NotNull(back);
            Assert.True(back!.IsTrained);
            Assert.Equal(p.Example(0).Length, back.Example(0).Length);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public class GestureTests
{
    private const int W = 64, H = 48;

    private static byte[] Frame(Vector2 hand, float radius = 0.12f)
    {
        var f = new byte[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                f[y * W + x] = Vector2.Distance(new Vector2((x + 0.5f) / W, (y + 0.5f) / H), hand) < radius ? (byte)200 : (byte)40;
        return f;
    }

    private static List<Gesture> Run(GestureDetector d, Func<double, Vector2> path, double seconds, double fps = 15, double t0 = 0)
    {
        var seen = new List<Gesture>();
        for (double t = t0; t < t0 + seconds; t += 1 / fps)
        {
            var g = d.Feed(Frame(path(t)), W, H, t);
            if (g != Gesture.None) seen.Add(g);
        }
        return seen;
    }

    [Fact]
    public void AQuickSideToSideMotion_IsAWave()
    {
        var d = new GestureDetector();
        Run(d, _ => new Vector2(0.5f, 0.5f), 1.0);
        var seen = Run(d, t => new Vector2(0.5f + 0.2f * MathF.Sin((float)t * 2 * MathF.PI * 2.5f), 0.4f), 2.0, t0: 1.0);
        Assert.Contains(Gesture.Wave, seen);
        Assert.False(d.Petting);
    }

    [Fact]
    public void SlowStrokes_ArePetting()
    {
        var d = new GestureDetector();
        Run(d, _ => new Vector2(0.5f, 0.5f), 1.0);
        var seen = Run(d, t => new Vector2(0.5f + 0.25f * MathF.Sin((float)t * 2 * MathF.PI * 0.7f), 0.5f), 4.0, t0: 1.0);
        Assert.DoesNotContain(Gesture.Wave, seen);
        Assert.True(d.Petting);
    }

    [Fact]
    public void ASweepUpwards_IsALift()
    {
        var d = new GestureDetector();
        Run(d, _ => new Vector2(0.5f, 0.85f), 1.0);
        var seen = Run(d, t => new Vector2(0.5f, 0.85f - 0.9f * (float)(t - 1.0)), 0.75, t0: 1.0);
        Assert.Contains(Gesture.Lift, seen);
    }

    [Fact]
    public void ABigSuddenChange_AfterStillness_IsAStartle()
    {
        var d = new GestureDetector();
        Run(d, _ => new Vector2(0.5f, 0.5f), 2.0);
        var big = new byte[W * H];
        Array.Fill(big, (byte)230);
        Assert.Equal(Gesture.Startle, d.Feed(big, W, H, 2.05));
    }

    [Fact]
    public void NothingMoving_IsNothing()
    {
        var d = new GestureDetector();
        Assert.Empty(Run(d, _ => new Vector2(0.3f, 0.3f), 3.0));
        Assert.False(d.Petting);
    }
}
