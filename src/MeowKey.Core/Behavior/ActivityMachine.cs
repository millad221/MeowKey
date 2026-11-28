using System.Numerics;
using MeowKey.Core.Desk;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Behavior;

public enum Activity : byte { Active, Idle, Daydream, Grooming, Sleepy, Asleep, Waking, Petted }

/// <summary>What the cat perceives this frame.</summary>
public struct Senses
{
    /// <summary>Any keyboard/mouse input this frame.</summary>
    public bool Input;
    /// <summary>The user is holding the cat's head.</summary>
    public bool PetHeld;
    public int KeysPressed;
    public int Clicks;
    /// <summary>Pointer relative to the head centre (scene/design units); null if unknown.</summary>
    public Vector2? Cursor;
}

/// <summary>A paw the cat wants to use for a behaviour; target is relative to the head centre.</summary>
public readonly record struct PawRequest(Hand Hand, Vector2 Target, float Lift, bool InFront);

/// <summary>What the current mood asks of the rig. Values are targets; the rig springs most of them.</summary>
public struct ActivityOutput
{
    public float LidFloor;
    /// <summary>Apply <see cref="LidFloor"/> directly (scripted blinks/yawns) instead of easing to it.</summary>
    public bool LidDirect;
    public float HeadDroop;
    public float HeadLift;
    public float TiltBias;
    public Vector2? Gaze;
    public float BreathRate;
    public float SleepBlend;
    public float HeadShake;
    public float Happy;
    public float MouthOpen;
    public float Tongue;
    public float EarBack;
    public float EarPerk;
    public float DilationBoost;
    public float TailBase;
    public float TailCurl;
    /// <summary>Tail sway amplitude multiplier (1 = calm).</summary>
    public float TailSway;
    /// <summary>Tail sway speed multiplier (1 = calm).</summary>
    public float TailSpeed;
    public float TailPuff;
    /// <summary>Washing its body rather than its face: head down and turned to the flank.</summary>
    public float LickBody;
    public float KneadBlend;
    public float StretchBlend;
    public float Snore;
    /// <summary>0..1: frightened (ears flat, fur and tail puffed, leaning away, maybe a hiss).</summary>
    public float Fear;
    /// <summary>Which way to lean away from the fright (-1 or +1).</summary>
    public float FearSide;
    /// <summary>Its name was just called: looks at you, happy and a little coy.</summary>
    public bool Called;
    public PawRequest? Paw;

    public static ActivityOutput Calm => new() { BreathRate = 1f, TailSway = 1f, TailSpeed = 1f };
}

/// <summary>
/// The cat's mood and spontaneous behaviour over time: Active → Idle → (Daydream / Grooming) →
/// Sleepy (yawns) → Asleep (snores) → Waking (stretch, head shake); Petted (purr, knead). Layered on
/// top: curious head tilt, paw swats at a nearby pointer, startle on a sudden click, excitement
/// from fast typing, annoyance at frantic clicking, and slow affectionate blinks.
/// </summary>
public sealed class ActivityMachine
{
    private const float IdleAfter = 3f;
    private const float DaydreamAfter = 12f;
    private const float GroomAfter = 8f;
    private const float PetThreshold = 0.15f;
    private const float KneadAfter = 2.5f;
    private const float StretchTime = 2.8f, ShakeTime = 0.6f;
    private const float YawnTime = 1.8f;
    private const float GroomTime = 8.6f;
    private const float SwatTime = 0.45f;
    private const float StartleTime = 0.7f;
    private const float SlowBlinkTime = 1.6f;

    private readonly Rng _rng;
    private float _idle, _stateTime, _petTime, _daydreamLeft;
    private bool _meow, _deepSleep, _hiss;
    private float _yawn = -1f, _nextYawn;
    private float _swat = -1f, _swatCooldown;
    private Vector2 _swatTarget;
    private Hand _swatHand;
    private float _startle = -1f;
    private float _slowBlink = -1f, _slowBlinkCooldown = 5f;
    private float _curiousTime, _tiltSide = 1f;
    private Vector2? _lastCursor;
    private float _cursorSpeed;
    private readonly Queue<float> _keyTimes = new();
    private readonly Queue<float> _clickTimes = new();
    private float _annoyed;
    private float _excitement;
    private float _clock;
    private Hand _groomHand;

    // Fright: only now and then, and less each time it happens again soon (the cat gets used to it).
    private const float FearTime = 2.8f, CallTime = 3.4f, WaveTime = 1.8f, UppiesTime = 1.4f;
    private float _fear = -1f, _fearPeak, _fearCooldown, _fearSide = 1f;
    private readonly Queue<float> _scares = new();
    private float _called = -1f, _wave = -1f, _uppies = -1f, _lastGroom = -60f;
    private float? _prevCursorDist;

    public ActivityMachine(uint seed) => _rng = new Rng(seed);

    public float SleepyDelay { get; set; } = 30f;
    public float AsleepDelay { get; set; } = 120f;

    /// <summary>The mouse hand is busy; behaviours use the other paw.</summary>
    public Hand MouseHand { get; set; } = Hand.Right;

    public Activity State { get; private set; } = Activity.Active;
    public ActivityOutput Output { get; private set; } = ActivityOutput.Calm;
    public bool IsAsleep => State == Activity.Asleep;
    public bool IsPurring => State == Activity.Petted;
    public bool IsSnoring => State == Activity.Asleep && _stateTime > 6f;
    public float StateTime => _stateTime;
    /// <summary>0..1 from typing speed.</summary>
    public float Excitement => _excitement;
    public bool IsAnnoyed => _annoyed > 0f;
    public bool IsScared => _fear >= 0f;
    public bool IsCalled => _called >= 0f;

    /// <summary>Can be frightened at all (setting).</summary>
    public bool CanBeScared { get; set; } = true;
    /// <summary>How easily it is frightened (1 = normal).</summary>
    public float Timidity { get; set; } = 1f;

    /// <summary>
    /// Something sudden happened (a loud bang, a big quick movement in front of the camera).
    /// Whether the cat is frightened depends on how strong it was, on its mood (never while being
    /// petted, more easily when woken), and on how often it happened lately: each recent fright
    /// halves the chance, and after one there is a calm spell.
    /// </summary>
    /// <returns>True if the cat got frightened.</returns>
    /// <param name="force">Skip the rules (to show the user what a fright looks like).</param>
    public bool Scare(float strength, float fromSide = 0f, bool force = false)
    {
        while (_scares.Count > 0 && _clock - _scares.Peek() > 300f) _scares.Dequeue();
        if (!force && (!CanBeScared || _fearCooldown > 0f || State == Activity.Petted || _petTime > 0f)) return false;
        float habituation = MathF.Pow(0.5f, _scares.Count);
        float mood = State switch
        {
            Activity.Asleep or Activity.Sleepy => 1f,     // woken with a start
            Activity.Daydream => 0.9f,
            _ when _excitement > 0.5f => 0.45f,           // too busy playing to care
            _ => 0.7f,
        };
        _scares.Enqueue(_clock);
        if (!force && !_rng.Chance(Math.Clamp(strength, 0f, 1f) * habituation * mood * Timidity)) return false;

        _fear = 0f;
        _fearPeak = Math.Clamp(strength, 0.45f, 1f);
        _fearCooldown = 20f;
        _fearSide = fromSide != 0f ? -MathF.Sign(fromSide) : _rng.Chance(0.5f) ? 1f : -1f;
        _hiss = _fearPeak > 0.65f;
        _idle = 0f;
        if (State is Activity.Sleepy or Activity.Asleep)
        {
            _deepSleep = false;
            Enter(Activity.Waking);
        }
        else if (State is not Activity.Active) Enter(Activity.Active);
        return true;
    }

    /// <summary>Someone called its name: it looks up at you, pleased, and answers.</summary>
    public void HearName()
    {
        _idle = 0f;
        if (State is Activity.Sleepy or Activity.Asleep)
        {
            _deepSleep = State == Activity.Asleep;
            Enter(Activity.Waking);
        }
        else if (State is not (Activity.Active or Activity.Petted)) Enter(Activity.Active);
        _called = 0f;
        _meow = true;
    }

    /// <summary>Washes itself now (after eating, after a nap), unless it's busy being petted or asleep.</summary>
    public void Groom()
    {
        if (State is Activity.Asleep or Activity.Sleepy or Activity.Petted) return;
        Enter(Activity.Grooming);
    }

    /// <summary>A hand waved at it (camera): it waves a paw back.</summary>
    public void SeeWave()
    {
        if (State is Activity.Asleep or Activity.Sleepy || _wave >= 0f) return;
        _idle = 0f;
        if (State is not (Activity.Active or Activity.Petted)) Enter(Activity.Active);
        _wave = 0f;
    }

    /// <summary>A hand lifted it up (camera): a happy stretch upwards.</summary>
    public void Uppies()
    {
        if (State is Activity.Asleep or Activity.Sleepy) return;
        _idle = 0f;
        _uppies = 0f;
    }

    /// <summary>True once after a big fright (play a hiss).</summary>
    public bool TakeHiss()
    {
        bool h = _hiss;
        _hiss = false;
        return h;
    }

    /// <summary>True once after the cat woke up (play a meow).</summary>
    public bool TakeMeow()
    {
        bool m = _meow;
        _meow = false;
        return m;
    }

    private void Enter(Activity s)
    {
        if (State == s) return;
        State = s;
        _stateTime = 0f;
        if (s == Activity.Sleepy) _nextYawn = 1f;
        if (s == Activity.Grooming)
        {
            _groomHand = MouseHand == Hand.Left ? Hand.Right : Hand.Left;
            _lastGroom = _clock;
        }
    }

    public void Update(float dt, bool input, bool petHeld) =>
        Update(dt, new Senses { Input = input, PetHeld = petHeld });

    public void Update(float dt, in Senses s)
    {
        _clock += dt;
        _stateTime += dt;
        _petTime = s.PetHeld ? _petTime + dt : 0f;
        TrackRates(dt, s);

        if (s.Input)
        {
            bool wasIdleLong = _idle > 6f;
            _idle = 0f;
            if (State is Activity.Sleepy or Activity.Asleep)
            {
                _deepSleep = State == Activity.Asleep;
                Enter(Activity.Waking);
                _meow = true;
            }
            // Just moving the mouse doesn't interrupt a wash; typing or clicking does.
            else if (State is Activity.Idle or Activity.Daydream || State == Activity.Grooming && (s.KeysPressed > 0 || s.Clicks > 0))
            {
                if (s.Clicks > 0 && wasIdleLong) _startle = 0f; // a sudden click out of the blue
                Enter(Activity.Active);
            }
        }
        else
        {
            _idle += dt;
        }

        if (_petTime >= PetThreshold)
        {
            Enter(Activity.Petted);
            _idle = 0f;
        }
        else if (State == Activity.Petted && !s.PetHeld)
        {
            Enter(Activity.Active);
            if (_slowBlinkCooldown <= 0f) { _slowBlink = 0f; _slowBlinkCooldown = 8f; } // content after petting
        }

        switch (State)
        {
            case Activity.Waking when _stateTime >= (_deepSleep ? StretchTime : 0f) + ShakeTime:
                Enter(Activity.Active);
                break;
            case Activity.Active:
                if (ShouldBeSleepy()) Enter(Activity.Sleepy);
                else if (_idle > IdleAfter) Enter(Activity.Idle);
                // Now and then a wash even while you work (not while you type fast).
                else if (_clock - _lastGroom > 45f && _excitement < 0.3f && _keyTimes.Count == 0 && _rng.Chance(dt / 50f)) Enter(Activity.Grooming);
                break;
            case Activity.Idle:
                if (ShouldBeSleepy()) Enter(Activity.Sleepy);
                else if (_idle > DaydreamAfter && _rng.Chance(0.05f * dt))
                {
                    Enter(Activity.Daydream);
                    _daydreamLeft = _rng.Range(4f, 8f);
                }
                else if (_idle > GroomAfter && _clock - _lastGroom > 20f && _rng.Chance(0.08f * dt)) Enter(Activity.Grooming);
                else if (_idle > 20f && _yawn < 0f && _rng.Chance(0.012f * dt)) _yawn = 0f;
                break;
            case Activity.Daydream:
                _daydreamLeft -= dt;
                if (ShouldBeSleepy()) Enter(Activity.Sleepy);
                else if (_daydreamLeft <= 0f) Enter(Activity.Idle);
                break;
            case Activity.Grooming when _stateTime >= GroomTime:
                Enter(Activity.Idle);
                break;
            case Activity.Sleepy:
                if (AsleepDelay > 0 && _idle >= AsleepDelay) Enter(Activity.Asleep);
                else
                {
                    _nextYawn -= dt;
                    if (_nextYawn <= 0f && _yawn < 0f) { _yawn = 0f; _nextYawn = _rng.Range(10f, 18f); }
                }
                break;
        }

        UpdateActions(dt, s);
        Output = Compose();
    }

    private bool ShouldBeSleepy() => SleepyDelay > 0 && _idle >= SleepyDelay;

    private void TrackRates(float dt, in Senses s)
    {
        for (int i = 0; i < s.KeysPressed; i++) _keyTimes.Enqueue(_clock);
        for (int i = 0; i < s.Clicks; i++) _clickTimes.Enqueue(_clock);
        while (_keyTimes.Count > 0 && _clock - _keyTimes.Peek() > 2f) _keyTimes.Dequeue();
        while (_clickTimes.Count > 0 && _clock - _clickTimes.Peek() > 1.5f) _clickTimes.Dequeue();

        float keysPerSecond = _keyTimes.Count / 2f;
        float targetExcite = Math.Clamp((keysPerSecond - 5f) / 5f, 0f, 1f);
        _excitement += (targetExcite - _excitement) * MathF.Min(1f, dt * (targetExcite > _excitement ? 4f : 1f));
        if (_clickTimes.Count >= 5) _annoyed = 2f;
        _annoyed = MathF.Max(0f, _annoyed - dt);

        if (s.Cursor is { } c)
        {
            if (_lastCursor is { } last && dt > 0) _cursorSpeed = Vector2.Distance(c, last) / dt;
            _lastCursor = c;
        }
        else
        {
            _lastCursor = null;
            _cursorSpeed = 0f;
        }
    }

    private void UpdateActions(float dt, in Senses s)
    {
        _swatCooldown -= dt;
        _fearCooldown -= dt;
        if (_fear >= 0f)
        {
            // Petting calms a frightened cat quickly.
            _fear += s.PetHeld ? dt * 3f : dt;
            if (_fear > FearTime) _fear = -1f;
        }
        if (_called >= 0f) { _called += dt; if (_called > CallTime) _called = -1f; }
        if (_wave >= 0f) { _wave += dt; if (_wave > WaveTime) _wave = -1f; }
        if (_uppies >= 0f) { _uppies += dt; if (_uppies > UppiesTime) _uppies = -1f; }
        _slowBlinkCooldown -= dt;
        if (_yawn >= 0f) { _yawn += dt; if (_yawn > YawnTime) _yawn = -1f; }
        if (_swat >= 0f) { _swat += dt; if (_swat > SwatTime) _swat = -1f; }
        if (_startle >= 0f) { _startle += dt; if (_startle > StartleTime) _startle = -1f; }
        if (_slowBlink >= 0f) { _slowBlink += dt; if (_slowBlink > SlowBlinkTime) _slowBlink = -1f; }

        bool awake = State is Activity.Active or Activity.Idle or Activity.Daydream;
        if (s.Cursor is { } c && awake)
        {
            float dist = c.Length();
            // The pointer dashing straight at its face can make it jump.
            if (_prevCursorDist is { } pd && dt > 0f && (pd - dist) / dt > 2400f && dist < 110f) Scare(0.6f, c.X);
            _prevCursorDist = dist;
            // Curious: the pointer rests near the face.
            if (dist < 220f && _cursorSpeed < 40f) _curiousTime += dt;
            else
            {
                if (_curiousTime > 0.7f) _tiltSide = -_tiltSide;
                _curiousTime = 0f;
            }
            // Swat: the pointer wiggles right in front of the face.
            if (dist < 75f && _cursorSpeed > 90f && _swat < 0f && _swatCooldown <= 0f && _rng.Chance(dt * 3f))
            {
                _swat = 0f;
                _swatCooldown = 2.5f;
                _swatTarget = c;
                _swatHand = c.X > 0 ? Hand.Left : Hand.Right; // the cat's left paw is on the screen's right
                if (_swatHand == MouseHand && s.Input) _swatHand = _swatHand == Hand.Left ? Hand.Right : Hand.Left;
            }
            // A pointer that lingers calmly earns a slow, trusting blink.
            if (_curiousTime > 2.5f && _slowBlink < 0f && _slowBlinkCooldown <= 0f && _rng.Chance(dt * 0.5f))
            {
                _slowBlink = 0f;
                _slowBlinkCooldown = 12f;
            }
        }
        else
        {
            _curiousTime = 0f;
        }
    }

    private ActivityOutput Compose()
    {
        var o = ActivityOutput.Calm;
        float t = _stateTime;
        switch (State)
        {
            case Activity.Daydream:
                o.LidFloor = 0.08f;
                o.Gaze = new Vector2(0, -30f);
                o.BreathRate = 0.9f;
                o.EarPerk = 0.6f;
                o.TailSway = 0.5f;
                break;
            case Activity.Sleepy:
                o.LidFloor = 0.55f;
                o.HeadDroop = 6f;
                o.TiltBias = 0.06f;
                o.Gaze = new Vector2(0, 60f);
                o.BreathRate = 0.8f;
                o.TailSway = 0.5f;
                break;
            case Activity.Asleep:
                o.LidFloor = 1f;
                o.HeadDroop = 20f;
                o.TiltBias = 0.1f;
                o.Gaze = new Vector2(0, 60f);
                o.BreathRate = 0.55f;
                o.SleepBlend = 1f;
                o.TailBase = 0.55f;   // tail lies on the desk
                o.TailCurl = 0.18f;
                o.TailSway = 0.15f;
                o.TailSpeed = 0.5f;
                o.Snore = IsSnoring ? 1f : 0f;
                break;
            case Activity.Waking:
                if (_deepSleep && t < StretchTime)
                {
                    // Big stretch: paws reach forward, eyes shut, mouth wide.
                    float u = t / StretchTime;
                    float bell = MathF.Sin(MathF.PI * u);
                    o.StretchBlend = bell;
                    o.LidFloor = 1f;
                    o.LidDirect = true;
                    o.MouthOpen = Math.Clamp(MathF.Sin(MathF.PI * Math.Clamp((u - 0.15f) / 0.75f, 0f, 1f)) * 1.1f, 0f, 1f);
                    o.HeadLift = 4f * bell;
                    o.EarBack = 0.5f * bell;
                    o.TailBase = -0.6f * bell;
                }
                else
                {
                    float shakeT = _deepSleep ? t - StretchTime : t;
                    o.HeadShake = 0.16f * MathF.Max(0f, 1f - shakeT / ShakeTime);
                }
                break;
            case Activity.Petted:
                o.LidFloor = 1f;
                o.TiltBias = 0.12f;
                o.Happy = 1f;
                o.BreathRate = 0.9f;
                o.TailBase = -0.5f;   // happy tail up
                o.TailCurl = -0.32f;
                o.TailSway = 0.6f;
                o.KneadBlend = _petTime > KneadAfter ? Math.Clamp((_petTime - KneadAfter) * 2f, 0f, 1f) : 0f;
                break;
            case Activity.Grooming:
                Groom(ref o, t);
                break;
        }

        // ---- Overlays -------------------------------------------------------------------
        if (_curiousTime > 0.7f && State is Activity.Active or Activity.Idle)
        {
            float k = Math.Clamp((_curiousTime - 0.7f) * 3f, 0f, 1f);
            o.TiltBias += 0.2f * _tiltSide * k;
            o.EarPerk = MathF.Max(o.EarPerk, k);
            o.DilationBoost = MathF.Max(o.DilationBoost, 0.3f * k);
        }

        if (_excitement > 0.01f)
        {
            o.TailSway *= 1f + 1.5f * _excitement;
            o.TailSpeed *= 1f + 2.5f * _excitement;
            o.EarPerk = MathF.Max(o.EarPerk, _excitement);
            o.DilationBoost = MathF.Max(o.DilationBoost, 0.4f * _excitement);
        }

        if (_annoyed > 0f && State is not (Activity.Asleep or Activity.Sleepy))
        {
            float k = MathF.Min(1f, _annoyed);
            o.EarBack = MathF.Max(o.EarBack, k);
            o.EarPerk = 0f;
            o.TailSway = MathF.Max(o.TailSway, 1f + 2.5f * k);
            o.TailSpeed = MathF.Max(o.TailSpeed, 1f + 4f * k);
            o.LidFloor = MathF.Max(o.LidFloor, 0.35f * k);
        }

        if (_startle >= 0f)
        {
            float k = MathF.Sin(MathF.PI * Math.Clamp(_startle / StartleTime, 0f, 1f));
            o.EarBack = MathF.Max(o.EarBack, k);
            o.DilationBoost = 1f;
            o.HeadLift = MathF.Max(o.HeadLift, 5f * k);
            o.TailPuff = MathF.Max(o.TailPuff, 0.6f * k);
            o.LidFloor = 0f;
        }

        if (_yawn >= 0f)
        {
            float u = _yawn / YawnTime;
            float open = u < 0.2f ? Ease(u / 0.2f) : u < 0.65f ? 1f : 1f - Ease((u - 0.65f) / 0.35f);
            o.MouthOpen = MathF.Max(o.MouthOpen, open);
            o.LidFloor = MathF.Max(o.LidFloor, open);
            o.LidDirect = true;
            o.HeadLift = MathF.Max(o.HeadLift, 3.5f * open);
            o.EarBack = MathF.Max(o.EarBack, 0.4f * open);
        }

        if (_slowBlink >= 0f)
        {
            float u = _slowBlink / SlowBlinkTime;
            float close = u < 0.3f ? Ease(u / 0.3f) : u < 0.55f ? 1f : 1f - Ease((u - 0.55f) / 0.45f);
            o.LidFloor = MathF.Max(o.LidFloor, close);
            o.LidDirect = true;
        }

        if (_called >= 0f)
        {
            // Looks straight at you with perked ears, then closes its eyes happily and tilts its head.
            float u = _called;
            o.Gaze = Vector2.Zero;
            o.EarPerk = 1f;
            o.DilationBoost = MathF.Max(o.DilationBoost, u < 0.6f ? 0.8f : 0.4f);
            o.Called = true;
            o.TailBase = MathF.Min(o.TailBase, -0.5f);
            o.TailCurl = MathF.Min(o.TailCurl, -0.3f);
            o.TailSway = MathF.Max(o.TailSway, 1.2f);
            if (u > 0.7f && u < 2.6f)
            {
                o.Happy = 1f;
                o.LidFloor = MathF.Max(o.LidFloor, 1f);
                o.TiltBias += 0.2f * _tiltSide;
            }
            o.HeadLift = MathF.Max(o.HeadLift, u < 0.5f ? 4f * MathF.Sin(MathF.PI * u / 0.5f) : 0f);
        }

        if (_wave >= 0f)
        {
            float u = _wave;
            var hand = MouseHand == Hand.Left ? Hand.Right : Hand.Left;
            float side = hand == Hand.Left ? 1f : -1f;
            o.Paw = new PawRequest(hand, new Vector2(side * (68f + 10f * MathF.Sin(u * 13f)), -22f), 1.5f, InFront: true);
            o.Gaze = Vector2.Zero;
            o.EarPerk = 1f;
            o.Happy = MathF.Max(o.Happy, u > 0.4f ? 0.6f : 0f);
            o.TiltBias += 0.1f * side;
        }

        if (_uppies >= 0f)
        {
            float bell = MathF.Sin(MathF.PI * Math.Clamp(_uppies / UppiesTime, 0f, 1f));
            o.StretchBlend = MathF.Max(o.StretchBlend, bell);
            o.HeadLift = MathF.Max(o.HeadLift, 5f * bell);
            o.Happy = MathF.Max(o.Happy, bell);
            o.LidFloor = MathF.Max(o.LidFloor, bell);
            o.LidDirect = true;
        }

        if (_fear >= 0f)
        {
            // Quick to bristle, slow to settle.
            float u = _fear;
            float env = u < 0.12f ? u / 0.12f : u < 1.3f ? 1f : 1f - (u - 1.3f) / (FearTime - 1.3f);
            float f = Math.Clamp(env, 0f, 1f) * _fearPeak;
            o.Fear = f;
            o.FearSide = _fearSide;
            o.EarBack = MathF.Max(o.EarBack, f);
            o.EarPerk = 0f;
            o.DilationBoost = 1f;
            o.TailPuff = MathF.Max(o.TailPuff, f);
            o.TailBase = MathF.Min(o.TailBase, -0.6f * f);
            o.TailSway = MathF.Max(o.TailSway, 1f + 2f * f);
            o.TailSpeed = MathF.Max(o.TailSpeed, 1f + 3f * f);
            o.LidFloor = 0f;
            o.LidDirect = false;
            o.Happy = 0f;
            o.HeadDroop = MathF.Max(o.HeadDroop, 4f * f);
            if (_fearPeak > 0.7f && u > 0.1f && u < 1.1f) o.MouthOpen = MathF.Max(o.MouthOpen, 0.55f * f); // hiss
            o.Paw = null;
        }

        if (_swat >= 0f)
        {
            float u = _swat / SwatTime;
            var reach = _swatTarget;
            if (reach.Length() > 60f) reach = Vector2.Normalize(reach) * 60f;
            o.Paw = new PawRequest(_swatHand, u < 0.6f ? reach : reach * 0.3f + new Vector2(0, 60), 1.3f, InFront: true);
            o.DilationBoost = 1f;
            o.EarPerk = 1f;
        }

        return o;
    }

    /// <summary>Licks a paw, washes the face with it, then licks its flank.</summary>
    private void Groom(ref ActivityOutput o, float t)
    {
        float side = _groomHand == Hand.Left ? 1f : -1f;  // cat's left paw is on the screen's right
        if (t >= 5.2f)
        {
            // Head right down on the chest and shoulder; each lick is a long stroke, the head
            // pressing down through the fur with the tongue out against it.
            float s = MathF.Max(0f, MathF.Sin((t - 5.2f) * MathF.Tau * 1.6f));
            o.LickBody = 1f;
            o.Paw = null;
            o.MouthOpen = 0.25f + 0.1f * s;
            o.Tongue = 0.35f + 0.65f * s;
            o.LidFloor = 0.85f;
            o.HeadDroop = 22f;
            o.HeadLift = -5f * s;
            o.TiltBias = 0.36f * side;
            o.Gaze = new Vector2(side * 50f, 100f);
            o.TailSway = 0.6f;
            return;
        }
        if (t < 2.4f)
        {
            // The paw is raised to the mouth; with each lick the head comes down onto it and the
            // paw rises to meet the tongue.
            float s = MathF.Max(0f, MathF.Sin(t * MathF.Tau * 2.2f));
            o.Paw = new PawRequest(_groomHand, new Vector2(side * 6f, 44f - 4f * s), 1.2f, InFront: true);
            o.MouthOpen = 0.25f + 0.15f * s;
            o.Tongue = 0.3f + 0.7f * s;
            o.LidFloor = 0.6f;
            o.HeadDroop = 5f;
            o.HeadLift = -4f * s;
            o.TiltBias = 0.16f * side;
            o.Gaze = new Vector2(side * 14f, 70f);
        }
        else
        {
            float w = (t - 2.4f) * 5.5f;
            o.Paw = new PawRequest(_groomHand, new Vector2(side * (34f + 9f * MathF.Cos(w)), 4f + 13f * MathF.Sin(w)), 1f, InFront: true);
            o.LidFloor = 0.85f;
            o.TiltBias = 0.2f * side;
            o.EarBack = 0.3f;
        }
        o.TailSway = 0.6f;
    }

    private static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
