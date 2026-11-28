using System.Numerics;
using MeowKey.Core.Animation;
using MeowKey.Core.Behavior;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Cat;

/// <summary>
/// Idle motion + mood (<see cref="ActivityOutput"/>) + springs → <see cref="CatPose"/>.
/// Behaviour code only sets targets; springs make every transition smooth.
/// </summary>
public sealed class CatRig
{
    public const float MaxDt = 1f / 20f;
    private const float BreathPeriod = 3.6f;

    private readonly BlinkController _blink;
    private readonly EarTwitch _ears;
    private readonly TailChain _tail = new();
    private readonly Particles _particles;
    private Spring2 _pupil = new(Vector2.Zero, 7f, 0.8f);
    private Spring2 _look = new(Vector2.Zero, 2.2f, 0.95f);
    private Spring _dilation = new(0.3f, 3f);
    private Spring _earL = new(0f, 9f, 0.35f);
    private Spring _earR = new(0f, 9f, 0.35f);
    private Spring _lidFloor = new(0f, 1.6f);
    private Spring _droop = new(0f, 0.9f);
    private Spring _lift = new(0f, 4f, 0.7f);
    private Spring _tiltBias = new(0f, 1.2f);
    private Spring _happy = new(0f, 5f);
    private Spring _mouth = new(0f, 7f);
    private Spring _tongue = new(0f, 10f);
    private Spring _earBack = new(0f, 5f, 0.6f);
    private Spring _earPerk = new(0f, 4f);
    private Spring _tailBase = new(0f, 1.2f);
    private Spring _tailCurl = new(0f, 1.2f);
    private Spring _tailLift = new(0f, 2.2f, 0.8f);
    private Spring _tailCurlBias = new(0f, 2.2f, 0.8f);
    private Spring _puff = new(0f, 5f);
    private Spring _snore = new(0f, 1f);
    private Spring2 _swing = new(Vector2.Zero, 2.6f, 0.3f);
    private Spring _bell = new(0f, 1.3f, 0.18f);
    private Spring2 _bob = new(Vector2.Zero, 7f, 0.55f);
    private Spring _lean = new(0f, 2.4f, 0.65f);
    private Spring2 _shift = new(Vector2.Zero, 3f, 0.65f);
    private float _leanTarget;
    private Vector2 _shiftTarget;
    private ActivityOutput _mood = ActivityOutput.Calm;
    private float _time, _breathPhase, _shakeTime, _tailPhase;
    private CatPose _pose;

    public CatRig(uint seed)
    {
        var rng = new Rng(seed);
        _blink = new BlinkController(rng);
        _ears = new EarTwitch(new Rng(seed * 31 + 7));
        _particles = new Particles(seed * 17 + 3);
        _pose.Tail = _tail;
    }

    public CatPose Pose => _pose;

    /// <summary>Extra tail angle at the root (radians, negative = up), e.g. held high while walking.</summary>
    public float TailLift { get; set; }

    /// <summary>Extra bend at every tail joint (radians).</summary>
    public float TailCurlBias { get; set; }

    /// <summary>Floating Zs and hearts; positions are relative to the emitter origins in <see cref="CatShapes"/>.</summary>
    public Particles Particles => _particles;

    /// <summary>
    /// True while something moves fast enough to need every vsync. Otherwise only slow motion
    /// remains and the app may render less often.
    /// </summary>
    public bool NeedsFullRate =>
        _blink.IsBusy
        || !_pupil.IsSettled(0.01f) || !_look.IsSettled(0.01f) || !_dilation.IsSettled(0.01f)
        || !_earL.IsSettled(0.01f) || !_earR.IsSettled(0.01f)
        || !_lidFloor.IsSettled(0.01f) || !_happy.IsSettled(0.01f)
        || !_mouth.IsSettled(0.01f) || !_tongue.IsSettled(0.01f) || _mood.Tongue > 0f
        || !_earBack.IsSettled(0.01f) || !_earPerk.IsSettled(0.01f) || !_lift.IsSettled(0.05f)
        || !_puff.IsSettled(0.01f) || !_swing.IsSettled(0.05f) || !_bell.IsSettled(0.01f) || !_bob.IsSettled(0.02f)
        || _mood.HeadShake > 0f || _mood.TailSpeed > 1.5f || _mood.Paw.HasValue || _mood.LidDirect;

    /// <summary>Sets the current mood; it takes effect smoothly over the next updates.</summary>
    public void Apply(in ActivityOutput mood)
    {
        if (mood.HeadShake > 0f && _mood.HeadShake <= 0f) _shakeTime = 0f;
        _mood = mood;
    }

    /// <summary>The window is being dragged at this velocity (design units/s): the head lags and swings.</summary>
    public void Nudge(Vector2 velocity)
    {
        var v = Vector2.Clamp(velocity, new Vector2(-3000), new Vector2(3000));
        _swing.Velocity -= v * 0.03f;
    }

    /// <summary>
    /// Where the paws are pulling the body: the cat leans and shifts its weight toward the working
    /// paw (typing, the mouse) instead of sitting like a statue.
    /// </summary>
    public void SetBodyInfluence(float lean, Vector2 shift)
    {
        // A frightened cat turns its body away and crouches.
        lean += 0.28f * _mood.Fear * _mood.FearSide;
        shift += new Vector2(5f * _mood.Fear * _mood.FearSide, 4f * _mood.Fear);
        // Stretching on waking: the chest goes down toward the paws.
        shift += new Vector2(0f, 7f * _mood.StretchBlend);
        _leanTarget = Math.Clamp(lean, -0.4f, 0.4f);
        _shiftTarget = Vector2.Clamp(shift, new Vector2(-8f), new Vector2(8f));
    }

    /// <summary>
    /// A key was pressed: the head gives a small nod and leans toward the typing paw.
    /// </summary>
    /// <param name="side">+1 for a paw on the screen's right, -1 for the left.</param>
    public void TypingBob(float side)
    {
        _bob.Velocity += new Vector2(side * 6f, 16f);
        if (_bob.Velocity.Length() > 60f) _bob.Velocity = Vector2.Normalize(_bob.Velocity) * 60f;
        // The whole body gives with the strike, and the ears flop a little after the nod.
        _shift.Velocity += new Vector2(side * 14f, 22f);
        if (_shift.Velocity.Length() > 45f) _shift.Velocity = Vector2.Normalize(_shift.Velocity) * 45f;
        _earL.Velocity -= 3.5f;
        _earR.Velocity += 3.5f;
    }

    /// <param name="cursorDelta">Pointer minus head centre in design units; null if unknown.</param>
    /// <param name="attentionDelta">Something else worth looking at (e.g. the key just pressed).</param>
    /// <param name="attentionWeight">0 = follow the pointer, 1 = look at the attention point.</param>
    public void Update(float dt, Vector2? cursorDelta, Vector2 attentionDelta, float attentionWeight)
    {
        if (attentionWeight > 0f)
        {
            float w = Math.Clamp(attentionWeight, 0f, 1f);
            cursorDelta = cursorDelta is { } c ? Vector2.Lerp(c, attentionDelta, w) : attentionDelta;
        }
        Update(dt, cursorDelta);
    }

    /// <param name="cursorDelta">Pointer minus head centre in design units; null if unknown.</param>
    public void Update(float dt, Vector2? cursorDelta)
    {
        dt = Math.Clamp(dt, 0f, MaxDt);
        _time += dt;
        float t = _time;
        var m = _mood;

        _blink.Update(dt);
        _ears.Update(dt);

        if (m.Gaze is { } g) cursorDelta = g;
        if (cursorDelta is { } d)
        {
            var gaze = EyeTracking.Compute(d);
            _pupil.Target = gaze.pupil;
            _dilation.Target = MathF.Max(gaze.dilation, m.DilationBoost);
            _look.Target = gaze.headLook;
        }
        else
        {
            _pupil.Target = Vector2.Zero;
            _dilation.Target = MathF.Max(0.3f, m.DilationBoost);
            _look.Target = Vector2.Zero;
        }
        _pupil.Step(dt);
        _dilation.Step(dt);
        _look.Step(dt);

        _earL.Target = _ears.Left;
        _earR.Target = _ears.Right;
        _earL.Step(dt);
        _earR.Step(dt);

        if (m.LidDirect)
        {
            _lidFloor.Snap(Math.Clamp(m.LidFloor, 0f, 1f));
        }
        else
        {
            _lidFloor.Target = m.LidFloor;
            // Waking/petting opens/closes the eyes faster than drifting off to sleep.
            _lidFloor.Frequency = m.LidFloor < _lidFloor.Value || m.Happy > 0 ? 4f : 1.2f;
            _lidFloor.Step(dt);
        }

        Step(ref _droop, m.HeadDroop, dt);
        Step(ref _lift, m.HeadLift, dt);
        Step(ref _tiltBias, m.TiltBias, dt);
        Step(ref _happy, m.Happy, dt);
        Step(ref _mouth, m.MouthOpen, dt);
        Step(ref _tongue, m.Tongue, dt);
        Step(ref _earBack, m.EarBack, dt);
        Step(ref _earPerk, m.EarPerk, dt);
        Step(ref _tailBase, m.TailBase, dt);
        Step(ref _tailCurl, m.TailCurl, dt);
        Step(ref _tailLift, TailLift, dt);
        Step(ref _tailCurlBias, TailCurlBias, dt);
        Step(ref _puff, m.TailPuff, dt);
        Step(ref _snore, m.Snore, dt);
        _bob.Step(dt);
        if (_bob.Value.Length() > 3f) _bob.Value = Vector2.Normalize(_bob.Value) * 3f;
        // Weight shifts toward the working paw, plus a slow, restless sway of its own.
        float awake = 1f - Math.Clamp(_droop.Value / 20f, 0f, 1f) * 0.7f;
        _lean.Target = _leanTarget + 0.02f * awake * Noise.Smooth(t * 0.17f, 31);
        _lean.Step(dt);
        _shift.Target = _shiftTarget + new Vector2(1.4f * awake * Noise.Smooth(t * 0.13f, 32), 0);
        _shift.Step(dt);
        _swing.Step(dt);
        if (_swing.Value.Length() > 14f) _swing.Value = Vector2.Normalize(_swing.Value) * 14f;

        // The bell lags behind body motion like a pendulum.
        _bell.Target = Math.Clamp(-_swing.Value.X * 0.08f - _swing.Velocity.X * 0.004f, -0.9f, 0.9f);
        _bell.Step(dt);

        _shakeTime += dt;
        float shake = m.HeadShake * MathF.Sin(_shakeTime * 2f * MathF.PI * 5.5f);

        // Slow organic motion driven by noise, never perfectly periodic.
        float rate = m.BreathRate > 0 ? m.BreathRate : 1f;
        _breathPhase += dt * 2f * MathF.PI / BreathPeriod * rate;
        float breathPhase = _breathPhase + 0.35f * Noise.Smooth(t * 0.2f, 21);
        _tailPhase += dt * 0.22f * MathF.Max(0.1f, m.TailSpeed);
        float sway = 0.32f * MathF.Max(0f, m.TailSway) * Noise.Smooth(_tailPhase, 11)
                     + (m.TailSpeed > 1.5f ? 0.1f * m.TailSway * MathF.Sin(_tailPhase * 9f) : 0f); // flicks
        _tail.BaseAngle = -0.25f + _tailBase.Value + _tailLift.Value + sway + _swing.Value.X * 0.02f;
        _tail.Curl = -0.24f + _tailCurl.Value + _tailCurlBias.Value + 0.08f * Noise.Smooth(t * 0.37f, 12);
        _tail.Update(dt);

        if (m.SleepBlend > 0.5f) _particles.Emit(ParticleKind.Z, 1.3f);
        if (m.Happy > 0.5f) _particles.Emit(ParticleKind.Heart, 0.35f);
        _particles.Update(dt);

        var look = _look.Value;
        float sleepy = Math.Clamp(_droop.Value / 20f, 0f, 1f);
        _pose.Breath = 0.5f + 0.5f * MathF.Sin(breathPhase);
        _pose.BodyLean = _lean.Value;
        _pose.BodyShift = _shift.Value;
        _pose.HeadLook = look;
        _pose.HeadOffset = new Vector2(look.X * 4f, look.Y * 3f + _droop.Value - _lift.Value) + _swing.Value + _bob.Value;
        _pose.HeadTilt = Math.Clamp(0.045f * Noise.Smooth(t * 0.13f, 5) + look.X * 0.09f + _tiltBias.Value + shake
                                    - _swing.Value.X * 0.01f + _bob.Value.X * 0.012f, -0.4f, 0.4f);
        _pose.Pupil = _pupil.Value;
        _pose.PupilDilation = Math.Clamp(_dilation.Value, 0f, 1f);
        _pose.LidClosure = MathF.Max(_blink.Closure, Math.Clamp(_lidFloor.Value, 0f, 1f));
        _pose.Happy = Math.Clamp(_happy.Value, 0f, 1f);
        _pose.MouthOpen = Math.Clamp(_mouth.Value, 0f, 1f);
        _pose.Tongue = Math.Clamp(_tongue.Value, 0f, 1f);
        _pose.TailPuff = Math.Clamp(_puff.Value, 0f, 1f);
        // Snore bubble swells on the exhale.
        _pose.SnoreBubble = Math.Clamp(_snore.Value, 0f, 1f) * (1f - _pose.Breath);
        _pose.BellAngle = Math.Clamp(_bell.Value, -1.1f, 1.1f);
        // Ears: twitch, lean with the head, relax when sleepy, flatten when annoyed/startled, perk when curious.
        float back = Math.Clamp(_earBack.Value, 0f, 1f), perk = Math.Clamp(_earPerk.Value, 0f, 1f);
        _pose.EarLeft = _earL.Value + look.X * 0.12f - 0.12f * sleepy - 0.75f * back + 0.12f * perk;
        _pose.EarRight = _earR.Value + look.X * 0.12f + 0.12f * sleepy + 0.75f * back - 0.12f * perk;
    }

    private static void Step(ref Spring s, float target, float dt)
    {
        s.Target = target;
        s.Step(dt);
    }
}
