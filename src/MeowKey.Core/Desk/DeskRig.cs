using System.Numerics;
using MeowKey.Core.Animation;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Desk;

public enum MouseButton : byte { Left, Right, Middle }

/// <summary>Per-frame desk state consumed by the renderer.</summary>
public struct DeskPose
{
    public Vector2 LeftPaw, RightPaw;
    /// <summary>0..1: paw raised (anticipation before a key press, actions).</summary>
    public float LeftLift, RightLift;
    /// <summary>0..1: paw pressing down.</summary>
    public float LeftPress, RightPress;
    /// <summary>The paw is in front of the face (grooming, swatting): draw it after the head.</summary>
    public bool LeftInFront, RightInFront;
    /// <summary>Mini mouse displacement from its rest position (scene units).</summary>
    public Vector2 MouseOffset;
    /// <summary>0..1: how much the mouse paw is holding the mouse.</summary>
    public float MouseHold;
    public bool MouseLeftDown, MouseRightDown, MouseMiddleDown;
    public float WheelAngle;
    /// <summary>Where the cat's attention is (last pressed key), with blend weight 0..1.</summary>
    public Vector2 Attention;
    public float AttentionWeight;
}

/// <summary>A key's letter popping up out of the keyboard after a press.</summary>
public readonly record struct KeyPop(string Label, Vector2 Origin, float Age, float Side);

/// <summary>
/// Turns keyboard/mouse events into paw, key and mouse motion. Events only set targets; springs
/// produce the motion, so fast typing and mid-flight retargeting stay smooth. Behaviours can
/// also borrow a paw (grooming, swatting) or blend in kneading/stretching.
/// </summary>
public sealed class DeskRig
{
    public const float MaxJiggle = 3f;
    private const float JiggleScale = 0.015f;
    /// <summary>While the mouse was used this recently the user types one-handed.</summary>
    public const float MouseHoldTime = 1.5f;
    private const float PawReturnDelay = 0.45f;
    private const float GlowFadePerSecond = 3f;
    public const float PopLife = 0.8f;
    private const int MaxPops = 8;

    private sealed class Paw
    {
        public Spring2 Pos;
        public Spring Lift = new(0f, 14f, 0.9f);
        public Spring Press = new(0f, 18f, 0.7f);
        public float SinceUse = 10f;
        public float Anticipate;
        public float LiftAmount = 1f;
        public ushort HeldKey;
        public Vector2 KeyTarget;
        /// <summary>Seconds the paw has been down on its key.</summary>
        public float Contact;
        public Vector2? Action;
        public float ActionLift;
        public bool ActionInFront;
    }

    private readonly Paw _left = new(), _right = new();
    private readonly Rng _rng;
    private readonly Dictionary<ushort, ushort> _realToShown = new();
    private readonly Dictionary<ushort, float> _glow = new();
    private readonly HashSet<ushort> _shownDown = new();
    private readonly List<ushort> _scratch = new();
    private readonly List<KeyPop> _pops = new();

    private SceneLayout _layout;
    private Vector2 _jiggle;
    // Soft and a little slow: the mini mouse glides after the pointer and settles gently.
    private Spring2 _mouseShown = new(Vector2.Zero, 3.2f, 1f);
    private Spring _hold = new(0f, 6f);
    private Spring _wheel = new(0f, 8f, 0.8f);
    private Spring _engage = new(0f, 3f, 0.9f);
    private float _sinceKey = 10f;
    private float _wheelTarget;
    private float _mouseSince = 10f;
    private bool _btnL, _btnR, _btnM;
    private Vector2 _attention;
    private float _attentionAge = 10f;
    private float _time;
    private DeskPose _pose;

    public DeskRig(SceneLayout layout, uint seed)
    {
        _layout = layout;
        _rng = new Rng(seed);
        // Slightly under-damped: a paw overshoots a hair and settles, which reads as soft and alive.
        _left.Pos = new Spring2(layout.PawRestLeft, 9.5f, 0.62f);
        _right.Pos = new Spring2(layout.PawRestRight, 9.5f, 0.62f);
        Update(0f);
    }

    public SceneLayout Layout
    {
        get => _layout;
        set
        {
            _layout = value;
            _left.Pos.Snap(value.PawRestLeft);
            _right.Pos.Snap(value.PawRestRight);
        }
    }

    /// <summary>Real pointer position, normalized to -1..1 over the screen; the mini mouse mirrors it.</summary>
    public Vector2 Pointer { get; set; }

    /// <summary>0..1: paws gather in front while the cat sleeps.</summary>
    public float SleepBlend { get; set; }
    /// <summary>0..1: paws knead (making biscuits) while petted for a long time.</summary>
    public float KneadBlend { get; set; }
    /// <summary>0..1: paws reach forward (stretching after a nap).</summary>
    public float StretchBlend { get; set; }

    /// <summary>Privacy mode: show a random key on the same side instead of the real one.</summary>
    public bool Privacy { get; set; }

    /// <summary>Pop the pressed key's letter up out of the keyboard (never in privacy mode).</summary>
    public bool ShowKeyPops { get; set; } = true;

    /// <summary>Letters currently popping up, oldest first.</summary>
    public IReadOnlyList<KeyPop> KeyPops => _pops;

    public ushort LastShownKey { get; private set; }
    public float SecondsSinceInput { get; private set; }
    public DeskPose Pose => _pose;
    public IReadOnlyDictionary<ushort, float> Glows => _glow;
    public float KeyGlow(ushort shownCode) => _glow.GetValueOrDefault(shownCode);
    public bool IsKeyDown(ushort shownCode) => _shownDown.Contains(shownCode);

    /// <summary>True while anything is still moving (frame pacing hint).</summary>
    public bool IsAnimating =>
        _glow.Count > 0 || _pops.Count > 0 || KneadBlend > 0.01f || StretchBlend > 0.01f
        || _left.Anticipate > 0 || _right.Anticipate > 0 || _left.Action.HasValue || _right.Action.HasValue
        || !_left.Pos.IsSettled(0.4f) || !_right.Pos.IsSettled(0.4f)
        || !_left.Press.IsSettled(0.01f) || !_right.Press.IsSettled(0.01f)
        || !_left.Lift.IsSettled(0.01f) || !_right.Lift.IsSettled(0.01f)
        || !_mouseShown.IsSettled(0.02f) || _jiggle.LengthSquared() > 0.0004f
        || !_hold.IsSettled(0.01f) || !_wheel.IsSettled(0.01f) || !_engage.IsSettled(0.01f);

    /// <summary>True when the paw is free for a behaviour (not typing, not on the mouse).</summary>
    public bool IsPawFree(Hand hand)
    {
        var p = PawFor(hand);
        bool onMouse = hand == _layout.MouseHand && _hold.Target > 0.5f;
        return p.HeldKey == 0 && p.SinceUse > PawReturnDelay && !onMouse;
    }

    /// <summary>A behaviour borrows a paw: move it to <paramref name="target"/> (scene units).</summary>
    public void SetPawAction(Hand hand, Vector2 target, float lift, bool inFront)
    {
        var p = PawFor(hand);
        p.Action = target;
        p.ActionLift = lift;
        p.ActionInFront = inFront;
    }

    public void ClearPawAction(Hand hand) => PawFor(hand).Action = null;

    private Paw PawFor(Hand h) => h == Hand.Left ? _left : _right;
    private Paw MousePaw => PawFor(_layout.MouseHand);
    private bool MouseActive => _mouseSince < MouseHoldTime;

    /// <summary>The user is typing with one hand because the other is on the mouse.</summary>
    public bool OneHanded => MouseActive;

    /// <summary>Raised on every new key press with the paw that pressed it.</summary>
    public event Action<Hand>? Struck;

    /// <summary>Keys per second over the last second (0 when idle).</summary>
    public float TypingSpeed => _strikes.Count;

    private readonly Queue<float> _strikes = new();

    /// <returns>False for auto-repeat of a held key or unknown keys.</returns>
    public bool OnKeyDown(ushort code)
    {
        if (_realToShown.ContainsKey(code)) return false;
        var key = KeyboardLayout.Find(code);
        if (key is null) return false;
        SecondsSinceInput = 0f;
        _sinceKey = 0f;

        var k = key.Value;
        if (Privacy)
        {
            var pool = KeyboardLayout.CodesFor(k.Hand == Hand.Right ? Hand.Right : Hand.Left);
            k = KeyboardLayout.Find(pool[(int)(_rng.NextUInt() % (uint)pool.Length)])!.Value;
        }
        _realToShown[code] = k.Code;
        _shownDown.Add(k.Code);
        _glow[k.Code] = 1f;
        LastShownKey = k.Code;
        // Keys that only stand in for one missing from the mini keyboard (digits, F-keys) show no letter.
        if (ShowKeyPops && !Privacy && k.Code == code && k.Label.Length > 0)
        {
            if (_pops.Count == MaxPops) _pops.RemoveAt(0);
            var c = _layout.KeyCenter(k);
            _pops.Add(new KeyPop(k.Label, c, 0f, c.X < _layout.KbCenterX ? -1f : 1f));
        }

        // Two hands on the keyboard: touch-typing sides. One hand on the mouse: the free paw types
        // everything and the mouse paw stays on the mouse.
        Hand hand = k.Hand;
        Hand mouseHand = _layout.MouseHand;
        Hand other = mouseHand == Hand.Left ? Hand.Right : Hand.Left;
        if (OneHanded)
            hand = other;
        else if (hand == Hand.Either)
            hand = _left.SinceUse >= _right.SinceUse ? Hand.Left : Hand.Right;

        var paw = PawFor(hand);
        paw.Action = null; // typing always wins over a behaviour
        var quad = _layout.KeyQuad(k);
        var target = quad.Center + new Vector2(0, 0.5f);
        if (quad.MaxX - quad.MinX > 30f)
        {
            // Wide keys (space): press near where the paw already is.
            target.X = Math.Clamp(paw.Pos.Value.X, quad.MinX + 8f, quad.MaxX - 8f);
        }

        // Lift: higher for a long reach, flatter when typing fast (fingers just tap).
        float dist = Vector2.Distance(paw.Pos.Value, target);
        float speed = Math.Clamp(TypingSpeed / 8f, 0f, 1f);
        paw.LiftAmount = Math.Clamp(dist / 14f, 0.25f, 1f) * (1f - 0.6f * speed);
        paw.Pos.Target = target;
        paw.Anticipate = (dist > 4f ? 0.025f : 0.012f) * (1f - 0.4f * speed);
        paw.HeldKey = k.Code;
        paw.KeyTarget = target;
        paw.Contact = 0f;
        paw.SinceUse = 0f;
        _strikes.Enqueue(_time);

        // The other paw reacts a little too, like a hand that's part of the same body.
        var otherPaw = PawFor(hand == Hand.Left ? Hand.Right : Hand.Left);
        bool otherOnMouse = otherPaw == MousePaw && _hold.Target > 0.5f;
        if (otherPaw.HeldKey == 0 && otherPaw.Action is null && !otherOnMouse)
            otherPaw.Lift.Velocity += 1.6f * (1f - 0.5f * Math.Clamp(TypingSpeed / 8f, 0f, 1f));
        Struck?.Invoke(hand);

        _attention = quad.Center;
        _attentionAge = 0f;
        return true;
    }

    public void OnKeyUp(ushort code)
    {
        if (!_realToShown.Remove(code, out var shown)) return;
        SecondsSinceInput = 0f;
        if (!_realToShown.ContainsValue(shown)) _shownDown.Remove(shown);
        foreach (var paw in new[] { _left, _right })
            if (paw.HeldKey == shown) { paw.HeldKey = 0; paw.SinceUse = 0f; }
    }

    public void OnMouseMove(int dx, int dy)
    {
        _mouseSince = 0f;
        SecondsSinceInput = 0f;
        _jiggle += new Vector2(dx, dy) * JiggleScale;
        float len = _jiggle.Length();
        if (len > MaxJiggle) _jiggle *= MaxJiggle / len;
    }

    public void OnMouseButton(MouseButton b, bool down)
    {
        _mouseSince = 0f;
        SecondsSinceInput = 0f;
        switch (b)
        {
            case MouseButton.Left: _btnL = down; break;
            case MouseButton.Right: _btnR = down; break;
            default: _btnM = down; break;
        }
    }

    public void OnWheel(int delta)
    {
        _mouseSince = 0f;
        SecondsSinceInput = 0f;
        _wheelTarget += delta / 120f * 0.8f;
    }

    public void Update(float dt)
    {
        dt = Math.Clamp(dt, 0f, 1f / 20f);
        _time += dt;
        SecondsSinceInput += dt;
        _mouseSince += dt;
        _attentionAge += dt;
        while (_strikes.Count > 0 && _time - _strikes.Peek() > 1f) _strikes.Dequeue();
        for (int i = _pops.Count - 1; i >= 0; i--)
        {
            var pop = _pops[i] with { Age = _pops[i].Age + dt };
            if (pop.Age >= PopLife) _pops.RemoveAt(i); else _pops[i] = pop;
        }

        // The mini mouse mirrors where the real pointer is, plus a little jiggle from motion.
        if (_mouseSince > 0.1f) _jiggle *= MathF.Exp(-4f * dt);
        if (_jiggle.LengthSquared() < 1e-6f) _jiggle = Vector2.Zero;
        var p = Vector2.Clamp(Pointer, new Vector2(-1), new Vector2(1));
        _mouseShown.Target = p * _layout.MouseRange + _jiggle;
        _mouseShown.Step(dt);
        _wheel.Target = _wheelTarget;
        _wheel.Step(dt);

        var mousePaw = MousePaw;
        bool mousePawFree = mousePaw.HeldKey == 0 && mousePaw.SinceUse > 0.25f && mousePaw.Action is null;
        _hold.Target = MouseActive && mousePawFree && KneadBlend < 0.5f ? 1f : 0f;
        _hold.Step(dt);

        _sinceKey += dt;
        _engage.Target = _sinceKey < 1.4f && SleepBlend < 0.5f && KneadBlend < 0.5f ? 1f : 0f;
        _engage.Step(dt);

        bool anyButton = _btnL || _btnR || _btnM;
        UpdatePaw(_left, Hand.Left, dt, anyButton);
        UpdatePaw(_right, Hand.Right, dt, anyButton);

        _scratch.Clear();
        foreach (var (code, _) in _glow)
            if (!_shownDown.Contains(code)) _scratch.Add(code);
        foreach (var code in _scratch)
        {
            float g = _glow[code] - GlowFadePerSecond * dt;
            if (g <= 0f) _glow.Remove(code); else _glow[code] = g;
        }

        _pose.LeftPaw = _left.Pos.Value;
        _pose.RightPaw = _right.Pos.Value;
        _pose.LeftLift = Math.Clamp(_left.Lift.Value, 0f, 1.5f);
        _pose.RightLift = Math.Clamp(_right.Lift.Value, 0f, 1.5f);
        _pose.LeftPress = Math.Clamp(_left.Press.Value, 0f, 1.2f);
        _pose.RightPress = Math.Clamp(_right.Press.Value, 0f, 1.2f);
        _pose.LeftInFront = _left.Action.HasValue && _left.ActionInFront;
        _pose.RightInFront = _right.Action.HasValue && _right.ActionInFront;
        _pose.MouseOffset = _mouseShown.Value;
        _pose.MouseHold = Math.Clamp(_hold.Value, 0f, 1f);
        _pose.MouseLeftDown = _btnL;
        _pose.MouseRightDown = _btnR;
        _pose.MouseMiddleDown = _btnM;
        _pose.WheelAngle = _wheel.Value;
        _pose.Attention = _attention;
        _pose.AttentionWeight = _attentionAge < 1f ? 1f : MathF.Max(0f, 1f - (_attentionAge - 1f) / 0.5f);

        // Where the paws pull the body: lean and shift toward the working side; rise a touch when
        // paws lift, sink when they press, hunch forward a little when typing fast.
        float restMid = (_layout.PawRestLeft.X + _layout.PawRestRight.X) / 2f;
        float dx = (_pose.LeftPaw.X + _pose.RightPaw.X) / 2f - restMid;
        float lift = (_pose.LeftLift + _pose.RightLift) / 2f, press = (_pose.LeftPress + _pose.RightPress) / 2f;
        float hunch = Math.Clamp(TypingSpeed / 8f, 0f, 1f);
        BodyLeanHint = Math.Clamp(dx * 0.008f, -0.36f, 0.36f);
        BodyShiftHint = new Vector2(Math.Clamp(dx * 0.14f, -7f, 7f), -1.4f * lift + 1.6f * press + 2f * hunch + 2.5f * Engage);
    }

    /// <summary>How much the paws pull the body sideways (radians of lean).</summary>
    public float BodyLeanHint { get; private set; }

    /// <summary>0..1: the cat is in its typing stance (free paws raised, body crouched).</summary>
    public float Engage => Math.Clamp(_engage.Value, 0f, 1f);

    /// <summary>How much the paws shift the body (design units).</summary>
    public Vector2 BodyShiftHint { get; private set; }

    private void UpdatePaw(Paw p, Hand hand, float dt, bool anyButton)
    {
        p.SinceUse += dt;
        bool isMousePaw = hand == _layout.MouseHand;
        bool onMouse = isMousePaw && _hold.Target > 0.5f;
        float side = hand == Hand.Left ? 1f : -1f; // cat's left is the screen's right
        var rest = hand == Hand.Left ? _layout.PawRestLeft : _layout.PawRestRight;

        // In the typing stance a strike is a quick tap: the paw touches the key and springs back up,
        // even while the real key is still held.
        bool tapping = Engage > 0.5f;
        if (p.HeldKey != 0 && p.Anticipate <= 0f && Vector2.Distance(p.Pos.Value, p.KeyTarget) < 2.5f)
            p.Contact += dt;
        bool onKey = p.HeldKey != 0 && !(tapping && p.Contact > 0.035f);
        // Strikes are quick: a stiffer spring while typing, the usual soft one otherwise.
        p.Pos.Frequency = tapping ? 12.5f : 9.5f;

        float extraLift = 0f, extraPress = 0f;
        if (p.Action is { } action)
        {
            p.Pos.Target = action;
            extraLift = p.ActionLift;
        }
        else if (!onKey && !onMouse && p.SinceUse > (tapping ? 0.06f : PawReturnDelay))
        {
            // Sleeping: paws gather in front, like a pillow for the head.
            var kb = _layout.Keyboard;
            var pillow = new Vector2(_layout.KbCenterX + side * 13f, kb.Y + 8f);
            // Resting paws are never perfectly still: a slow, tiny drift.
            var drift = new Vector2(1.3f * Noise.Smooth(_time * 0.35f, hand == Hand.Left ? 41u : 42u),
                                    0.7f * Noise.Smooth(_time * 0.3f, hand == Hand.Left ? 43u : 44u)) * (1f - SleepBlend);
            var target = Vector2.Lerp(rest + drift, pillow, Math.Clamp(SleepBlend, 0f, 1f));
            // Stretching: both paws slide far forward and apart across the desk, toes spread.
            target = Vector2.Lerp(target, rest + new Vector2(side * 30f, 30f), Math.Clamp(StretchBlend, 0f, 1f));
            p.Pos.Target = target;
            extraLift = 0.2f * StretchBlend;
            if (KneadBlend > 0.01f)
            {
                // Kneading: paws press alternately, about 1.6 times per second.
                float phase = MathF.Sin(_time * MathF.Tau * 1.6f + (hand == Hand.Left ? 0f : MathF.PI));
                extraPress = KneadBlend * MathF.Max(0f, phase);
                extraLift = MathF.Max(extraLift, KneadBlend * MathF.Max(0f, -phase) * 0.6f);
            }
            // Typing: a free paw waits raised over its home key, ready for the next strike.
            float ready = Engage * (1f - Math.Clamp(SleepBlend + StretchBlend + KneadBlend, 0f, 1f));
            p.Pos.Target = Vector2.Lerp(p.Pos.Target, rest + new Vector2(-side * 5f, -16f), ready);
            extraLift = MathF.Max(extraLift, ready);
        }
        if (onMouse && p.Action is null)
            p.Pos.Target = _layout.MousePalm(_layout.MouseRest + _mouseShown.Value); // palm on the back, buttons visible

        if (p.Anticipate > 0f)
        {
            p.Anticipate -= dt;
            p.Lift.Target = p.LiftAmount;
            p.Press.Target = 0f;
        }
        else
        {
            p.Lift.Target = extraLift;
            p.Press.Target = onKey ? 1f : (onMouse && anyButton ? 0.5f : extraPress);
        }

        p.Pos.Step(dt);
        p.Lift.Step(dt);
        p.Press.Step(dt);
    }
}
