using System.Numerics;
using MeowKey.Core.Animation;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Roam;

public enum RoamState : byte { Sit, Walk, Crouch, Air, Land, Lie, Held, Stretch }

/// <summary>
/// Something the cat does in place. Demand: paws at an empty bowl to say it wants more. Angry:
/// glares at a dirty litter box.
/// </summary>
public enum RoamAct : byte { None, Eat, Drink, Litter, Play, Scratch, Demand, Angry }

/// <summary>What the roaming cat perceives this frame (screen pixels).</summary>
public struct RoamSenses
{
    public Vector2? Cursor;
    public bool CursorMoved;
    public bool Asleep;
    public bool Sleepy;
    /// <summary>Busy with something in place (grooming): stays seated.</summary>
    public bool Busy;
    public bool Petted;
    /// <summary>Chasing the pointer is allowed.</summary>
    public bool Follow;
    /// <summary>Somewhere the cat has to go (a bowl, the litter box, back to its desk). Overrides everything but sleep.</summary>
    public Vector2? Goal;
    /// <summary>How close to <see cref="Goal"/> counts as there (design units).</summary>
    public float GoalNear;
    /// <summary>Doing something on the spot; the cat holds still.</summary>
    public RoamAct Act;
    /// <summary>Screen x to face while acting.</summary>
    public float FaceX;
    /// <summary>0..1 frightened: stops, turns side-on and arches its back.</summary>
    public float Fear;
    /// <summary>Sit facing the viewer (as at its desk) instead of side-on.</summary>
    public bool FaceViewer;
    /// <summary>Washing its flank: sits side-on with its head turned back over the body.</summary>
    public bool Lick;
    /// <summary>Playing with the rope on its back, paws in the air.</summary>
    public bool PlayLie;
    /// <summary>Stroked at the base of the tail: the rear comes up to meet the hand.</summary>
    public bool RumpPet;
    /// <summary>Straining in the litter box (number two).</summary>
    public bool Strain;
}

/// <summary>Blends the renderer needs to draw the roaming cat. All smoothed by springs.</summary>
public struct RoamPose
{
    public RoamState State;
    /// <summary>0 = side view, 1 = sitting and facing the viewer. The drawing swaps at 0.5.</summary>
    public float Front;
    /// <summary>Side facing as a horizontal scale: +1 right, -1 left, passing 0 while turning around.</summary>
    public float Face;
    /// <summary>Gait cycle position, 0..1.</summary>
    public float GaitPhase;
    /// <summary>0 = walk, 1 = run.</summary>
    public float Run;
    /// <summary>0 = standing still, 1 = full stride.</summary>
    public float Move;
    public float Crouch;
    public float Lie;
    /// <summary>Radians, positive = nose up.</summary>
    public float Pitch;
    /// <summary>Legs stretched out for flight.</summary>
    public float Air;
    /// <summary>Coming down: the front paws reach for the landing.</summary>
    public float Falling;
    /// <summary>Landing squash (positive = squashed).</summary>
    public float Squash;
    /// <summary>Dangling while carried.</summary>
    public float Held;
    /// <summary>Head down to a bowl (eating or drinking).</summary>
    public float Dip;
    /// <summary>Running clock for chewing and lapping.</summary>
    public float Chew;
    /// <summary>Sitting in the litter box.</summary>
    public float Litter;
    /// <summary>Frightened: back arched, legs stiff, side-on.</summary>
    public float Arch;
    /// <summary>Sitting side-on: hindquarters down, front legs straight, head free to turn.</summary>
    public float Sit;
    /// <summary>Up on its hind legs, front paws on a scratching post.</summary>
    public float Scratch;
    /// <summary>Waking stretch, first part: front legs reaching far forward, chest down, rear up.</summary>
    public float Bow;
    /// <summary>Waking stretch, second part: body forward, one hind leg stretched out behind.</summary>
    public float HindStretch;
    /// <summary>Head turned back, licking its flank.</summary>
    public float Lick;
    /// <summary>On its back with the rope, front paws clutching and hind legs kicking.</summary>
    public float Roll;
    /// <summary>Pawing at a bowl.</summary>
    public float Tap;
    /// <summary>Rear raised into a hand stroking the base of the tail.</summary>
    public float RumpUp;
    /// <summary>Straining in the litter box.</summary>
    public float Strain;
}

/// <summary>
/// The free-roaming cat: walks and runs along window tops and the taskbar, jumps between them,
/// falls when its ledge goes away, rides a window that is dragged, chases the pointer, wanders,
/// sits and curls up to sleep. Works in screen pixels; sizes and speeds are given in cat design
/// units and converted with the current pixels-per-unit.
/// </summary>
public sealed class RoamRig
{
    public const float WalkSpeed = 72f, RunSpeed = 240f;
    public const float Gravity = 2400f;
    public const float MaxRise = 900f, MaxGap = 650f;
    public const float EdgeMargin = 36f;
    /// <summary>Headroom a ledge needs on screen for the cat to stand on it.</summary>
    public const float Room = 230f;
    private const float Accel = 420f, Decel = 620f;
    private const float CrouchTime = 0.2f, LandTime = 0.24f;
    private const float ChaseNear = 80f;
    /// <summary>Waking from a nap: up, a long front stretch, a hind-leg stretch, then sit.</summary>
    public const float StretchTime = 3.6f;

    private readonly Rng _rng;
    private readonly List<Ledge> _ledges = new();
    private Vector2 _p, _v;
    private float _unit = 0.5f;
    private Ledge? _on;
    private float _facing = 1f;
    private float? _goalX;
    private Hop? _jump;
    private float _speed, _phase;
    private float _stateTime, _decide = 4f, _interest, _giveUp, _replan;
    private bool _chasing, _errand;
    private Spring _front = new(1f, 2.6f), _face = new(1f, 2.6f), _run = new(0f, 2.5f), _move = new(0f, 5f);
    private Spring _crouch = new(0f, 8f), _lie = new(0f, 0.8f), _pitch = new(0f, 4f, 0.8f), _air = new(0f, 5f);
    private Spring _falling = new(0f, 4f), _squash = new(0f, 5f, 0.3f), _held = new(0f, 4f);
    private Spring _dip = new(0f, 3f), _litter = new(0f, 3f), _arch = new(0f, 6f, 0.6f), _sit = new(0f, 2.2f, 0.9f), _scratch = new(0f, 2.4f, 0.85f);
    private Spring _bow = new(0f, 1.8f, 0.95f), _hind = new(0f, 2.2f, 0.9f), _lick = new(0f, 2.4f, 0.9f), _roll = new(0f, 1.8f, 0.9f);
    private Spring _tap = new(0f, 4f, 0.8f), _rump = new(0f, 3f, 0.7f), _strain = new(0f, 3f, 0.8f);
    private bool _faceViewer, _lickNow, _playLie, _rumpPet, _strainNow;
    private float _fearNow;
    private RoamAct _act;
    private float _chew;

    private readonly record struct Hop(Ledge To, float TakeoffX, float LandX);

    public RoamRig(uint seed) => _rng = new Rng(seed ^ 0x5EEDu);

    public RoamState State { get; private set; } = RoamState.Air;
    /// <summary>Where the paws touch the ground (screen pixels).</summary>
    public Vector2 Feet => _p;
    public float Facing => _facing;
    public RoamPose Pose { get; private set; } = new() { Front = 1f, Face = 1f };
    public IReadOnlyList<Ledge> Known => _ledges;
    public bool IsGrounded => _on.HasValue && State is not (RoamState.Air or RoamState.Held);
    /// <summary>The ledge under the paws while grounded.</summary>
    public Ledge? Ground => IsGrounded ? _on : null;

    /// <summary>Standing still within <paramref name="near"/> design units of a spot on the ground.</summary>
    public bool IsAt(Vector2 spot, float near) =>
        IsGrounded && State == RoamState.Sit && MathF.Abs(_p.X - spot.X) <= near * _unit && MathF.Abs(_p.Y - spot.Y) <= 4f;

    public bool NeedsFullRate =>
        _act != RoamAct.None || !_arch.IsSettled(0.01f) || !_sit.IsSettled(0.01f) || !_scratch.IsSettled(0.01f) ||
        !_bow.IsSettled(0.01f) || !_hind.IsSettled(0.01f) || !_lick.IsSettled(0.01f) || !_roll.IsSettled(0.01f) ||
        !_tap.IsSettled(0.01f) || !_rump.IsSettled(0.01f) || !_strain.IsSettled(0.01f) || _lickNow || _rumpPet ||
        State is RoamState.Walk or RoamState.Crouch or RoamState.Air or RoamState.Land or RoamState.Held or RoamState.Stretch
        || !_front.IsSettled(0.01f) || !_face.IsSettled(0.01f) || !_move.IsSettled(0.01f) || !_crouch.IsSettled(0.01f)
        || !_air.IsSettled(0.01f) || !_squash.IsSettled(0.01f) || !_held.IsSettled(0.01f) || !_pitch.IsSettled(0.01f);

    /// <summary>Drops the cat at a point; it falls onto whatever is below.</summary>
    public void Place(Vector2 feet, float unit)
    {
        _p = feet;
        _unit = unit;
        _v = Vector2.Zero;
        _on = null;
        _jump = null;
        _goalX = null;
        _speed = 0f;
        Enter(RoamState.Air);
    }

    /// <summary>
    /// Puts the cat sitting (facing you) on the surface right under a point — as when it gets up
    /// from its desk — instead of dropping it. Falls back to <see cref="Place"/> if nothing is close.
    /// </summary>
    public void PlaceSitting(Vector2 feet, float unit, IEnumerable<Ledge> ledges)
    {
        SetLedges(ledges);
        Place(feet, unit);
        Ledge? best = null;
        foreach (var l in _ledges)
            if (l.Covers(feet.X) && MathF.Abs(l.Y - feet.Y) <= 24f * unit && (best is null || MathF.Abs(l.Y - feet.Y) < MathF.Abs(best.Value.Y - feet.Y)))
                best = l;
        if (best is not { } b) return;
        _p = new Vector2(feet.X, b.Y);
        _on = b;
        Enter(RoamState.Sit);
        _faceViewer = true;
        _front.Snap(1f);
        _air.Snap(0f);
        _falling.Snap(0f);
        _decide = _rng.Range(4f, 8f);
        Animate(0f);
    }

    /// <summary>Replaces the known surfaces (rescanned a few times a second).</summary>
    public void SetLedges(IEnumerable<Ledge> ledges)
    {
        _ledges.Clear();
        _ledges.AddRange(ledges);
        if (IsGrounded)
        {
            if (FindSupport(_on!.Value.Owner) is { } l) _on = l;
            else Fall();
        }
        if (_jump is { } j)
        {
            int k = Match(j.To);
            if (k < 0) { _jump = null; _goalX = null; }
            else _jump = j with { To = _ledges[k] };
        }
    }

    /// <summary>A window moved by <paramref name="delta"/>: its ledges move, and so does a cat standing on it.</summary>
    public void Carry(nint owner, Vector2 delta)
    {
        if (owner == 0 || delta == Vector2.Zero) return;
        for (int i = 0; i < _ledges.Count; i++)
            if (_ledges[i].Owner == owner) _ledges[i] = _ledges[i].Shifted(delta.X, delta.Y);
        if (IsGrounded && _on!.Value.Owner == owner)
        {
            _on = _on.Value.Shifted(delta.X, delta.Y);
            _p += delta;
            if (_goalX is { } g) _goalX = g + delta.X;
        }
        if (_jump is { } j && j.To.Owner == owner) _jump = j with { To = j.To.Shifted(delta.X, delta.Y), LandX = j.LandX + delta.X };
    }

    /// <summary>The user is carrying the cat; call every frame while dragging.</summary>
    public void Hold(Vector2 feet, float dt)
    {
        if (State != RoamState.Held)
        {
            Enter(RoamState.Held);
            _on = null;
            _jump = null;
            _goalX = null;
            _speed = 0f;
            _v = Vector2.Zero;
        }
        else if (dt > 0f)
        {
            _v = Vector2.Lerp(_v, (feet - _p) / dt, 0.35f);
        }
        _p = feet;
    }

    /// <summary>Let go: the cat keeps the throw's momentum and falls.</summary>
    public void Release()
    {
        if (State != RoamState.Held) return;
        float max = 2600f * _unit;
        if (_v.Length() > max) _v = Vector2.Normalize(_v) * max;
        Enter(RoamState.Air);
    }

    public void Update(float dt, float unit, in RoamSenses s)
    {
        dt = Math.Clamp(dt, 0f, 0.05f);
        if (unit > 0f) _unit = unit;
        _stateTime += dt;
        _interest = s.CursorMoved ? 2.5f : _interest - dt;
        _act = IsGrounded && State == RoamState.Sit ? s.Act : RoamAct.None;
        _faceViewer = s.FaceViewer;
        _lickNow = s.Lick;
        _playLie = s.PlayLie;
        _rumpPet = s.RumpPet;
        _strainNow = s.Strain;
        _fearNow = IsGrounded && State is RoamState.Sit or RoamState.Walk ? s.Fear : 0f;
        _chew += dt;
        _giveUp -= dt;
        _replan -= dt;

        switch (State)
        {
            case RoamState.Air:
                Fly(dt);
                break;
            case RoamState.Crouch when _stateTime >= CrouchTime:
                Launch();
                break;
            case RoamState.Land when _stateTime >= LandTime:
                Enter(_goalX.HasValue ? RoamState.Walk : RoamState.Sit);
                break;
            case RoamState.Lie when !s.Asleep:
                // A real nap ends in a good stretch; a moment's lie-down doesn't.
                Enter(_lie.Value > 0.6f ? RoamState.Stretch : RoamState.Sit);
                _decide = _rng.Range(2f, 5f);
                break;
            case RoamState.Stretch when s.Asleep:
                Enter(RoamState.Lie);
                break;
            case RoamState.Stretch when _stateTime >= StretchTime:
                Enter(RoamState.Sit);
                break;
            case RoamState.Sit:
            case RoamState.Walk:
                Think(dt, s);
                if (State == RoamState.Walk) Walk(dt);
                break;
        }
        Animate(dt);
    }

    // ======================================================================================
    // Decisions
    // ======================================================================================

    private void Think(float dt, in RoamSenses s)
    {
        if (s.Fear > 0.3f)
        {
            // Frozen to the spot.
            if (State == RoamState.Walk) { Stop(); Enter(RoamState.Sit); }
            return;
        }
        if (s.Act != RoamAct.None && State == RoamState.Sit)
        {
            _facing = s.FaceX >= _p.X ? 1f : -1f;
            return;
        }
        if (s.Goal is { } goal && !s.Asleep)
        {
            // Errands are walked, not raced (unless they're far away).
            _chasing = false;
            _errand = true;
            if (_replan <= 0f)
            {
                _replan = 0.25f;
                Approach(goal, MathF.Max(4f, s.GoalNear), toward: false);
            }
            return;
        }
        if (s.Asleep)
        {
            Stop();
            Enter(RoamState.Lie);
            return;
        }
        if (s.Petted || s.Sleepy || s.Busy)
        {
            if (State == RoamState.Walk) { Stop(); Enter(RoamState.Sit); }
            return;
        }

        if (s.Follow && s.Cursor is { } c && _interest > 0f && _giveUp <= 0f)
        {
            _chasing = true;
            if (_replan <= 0f)
            {
                _replan = 0.25f;
                Chase(c);
            }
            return;
        }
        _chasing = false;
        _errand = false;

        if (State == RoamState.Sit)
        {
            _decide -= dt;
            if (_decide <= 0f)
            {
                Wander();
                _decide = _rng.Range(5f, 14f);
            }
        }
    }

    private void Chase(Vector2 cursor) => Approach(cursor, ChaseNear, toward: true);

    /// <param name="near">Close enough (design units).</param>
    /// <param name="toward">Stop short of the target, as when coming up to the pointer.</param>
    private void Approach(Vector2 target, float near, bool toward)
    {
        var cur = _on!.Value;
        int k = LedgeUnder(target - new Vector2(0f, 2f));
        var to = k >= 0 ? _ledges[k] : cur;
        if (Same(to, cur))
        {
            _jump = null;
            float dx = target.X - _p.X;
            if (MathF.Abs(dx) < near * _unit)
            {
                if (State == RoamState.Walk && _goalX is { } g && MathF.Abs(g - _p.X) > near * _unit) _goalX = null;
                if (_goalX is null && State == RoamState.Walk) Enter(RoamState.Sit);
                return;
            }
            float x = toward ? target.X - MathF.Sign(dx) * near * 0.5f * _unit : target.X;
            GoTo(Inside(x, cur));
            return;
        }
        var cursor = target;
        if (!PlanTo(to, cursor.X))
        {
            // Out of reach: come as close as possible underneath and wait there.
            _giveUp = 4f;
            _jump = null;
            float x = Inside(cursor.X, cur);
            if (MathF.Abs(x - _p.X) > ChaseNear * _unit) GoTo(x);
        }
    }

    private void Wander()
    {
        var cur = _on!.Value;
        float m = EdgeMargin * _unit;
        float r = _rng.NextFloat();
        if (r < 0.55f && cur.Width > 2f * m + 120f * _unit)
        {
            float x = _p.X;
            for (int i = 0; i < 6 && MathF.Abs(x - _p.X) < 90f * _unit; i++) x = _rng.Range(cur.X0 + m, cur.X1 - m);
            GoTo(x);
        }
        else if (r < 0.8f)
        {
            var options = new List<Ledge>();
            foreach (var l in _ledges)
                if (!Same(l, cur) && CanHop(cur, l)) options.Add(l);
            if (options.Count == 0) return;
            var to = options[(int)(_rng.NextFloat() * options.Count) % options.Count];
            PlanTo(to, _rng.Range(to.X0 + m, MathF.Max(to.X0 + m, to.X1 - m)));
        }
    }

    private void GoTo(float x)
    {
        _goalX = x;
        if (State == RoamState.Sit) Enter(RoamState.Walk);
    }

    private void Stop()
    {
        _goalX = null;
        _jump = null;
        _speed = 0f;
    }

    /// <summary>Heads for a ledge, one hop at a time. False when it can't be reached.</summary>
    private bool PlanTo(Ledge to, float goalX)
    {
        var cur = _on!.Value;
        var path = FindPath(cur, to);
        if (path is null || path.Count < 2) return false;
        var next = path[1];
        float want = path.Count == 2 ? goalX : (path[2].X0 + path[2].X1) / 2f;
        float land = Inside(want, next);
        float take = Inside(land, cur);

        // Hop up from the side rather than straight up, approaching from where the cat already is.
        float minHop = 50f * _unit;
        if (MathF.Abs(land - take) < minHop)
        {
            float side = _p.X <= land ? -1f : 1f;
            float t2 = Inside(land + side * minHop * 1.4f, cur);
            if (MathF.Abs(land - t2) < minHop) t2 = Inside(land - side * minHop * 1.4f, cur);
            if (MathF.Abs(land - t2) > MathF.Abs(land - take)) take = t2;
        }
        float maxDx = MaxGap * _unit;
        if (MathF.Abs(land - take) > maxDx) land = Inside(take + MathF.Sign(land - take) * maxDx, next);

        _jump = new Hop(next, take, land);
        GoTo(take);
        return true;
    }

    private List<Ledge>? FindPath(Ledge from, Ledge to)
    {
        int start = Match(from), goal = Match(to);
        if (start < 0 || goal < 0) return null;
        if (start == goal) return [from];
        var prev = new int[_ledges.Count];
        Array.Fill(prev, -2);
        prev[start] = -1;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int a = queue.Dequeue();
            if (a == goal) break;
            for (int b = 0; b < _ledges.Count; b++)
            {
                if (prev[b] != -2 || !CanHop(_ledges[a], _ledges[b])) continue;
                prev[b] = a;
                queue.Enqueue(b);
            }
        }
        if (prev[goal] == -2) return null;
        var path = new List<Ledge>();
        for (int k = goal; k >= 0; k = prev[k]) path.Add(_ledges[k]);
        path.Reverse();
        return path;
    }

    /// <summary>Whether one jump gets from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public bool CanHop(Ledge a, Ledge b)
    {
        if (Same(a, b)) return false;
        if (a.Y - b.Y > MaxRise * _unit) return false;
        float gap = MathF.Max(0f, MathF.Max(a.X0, b.X0) - MathF.Min(a.X1, b.X1));
        return gap <= MaxGap * _unit * 0.9f;
    }

    /// <summary>The first surface at or below a point (the floor if nothing is under it).</summary>
    private int LedgeUnder(Vector2 p)
    {
        int best = -1;
        for (int i = 0; i < _ledges.Count; i++)
        {
            var l = _ledges[i];
            if (!l.Covers(p.X) || l.Y < p.Y - 8f * _unit) continue;
            if (best < 0 || l.Y < _ledges[best].Y) best = i;
        }
        if (best >= 0) return best;
        float bestDist = float.MaxValue;
        for (int i = 0; i < _ledges.Count; i++)
        {
            var l = _ledges[i];
            if (!l.IsFloor) continue;
            float d = l.Covers(p.X) ? 0f : MathF.Min(MathF.Abs(p.X - l.X0), MathF.Abs(p.X - l.X1));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    // ======================================================================================
    // Motion
    // ======================================================================================

    private void Walk(float dt)
    {
        if (_goalX is not { } gx || _on is not { } cur)
        {
            Enter(RoamState.Sit);
            return;
        }
        float dx = gx - _p.X;
        float dir = dx >= 0f ? 1f : -1f;
        if (MathF.Abs(dx) <= 3f * _unit && _speed < 30f)
        {
            Arrive();
            return;
        }
        if (dir != _facing && _speed < 20f) _facing = dir;

        bool ready = _front.Value < 0.3f && MathF.Abs(_face.Value - _facing) < 0.5f;
        float dist = MathF.Abs(dx) / _unit;
        float cruise = (_chasing && dist > 260f) || dist > (_errand ? 1100f : 700f) ? RunSpeed : WalkSpeed;
        if (dir != _facing) cruise = 0f;
        float target = ready ? MathF.Min(cruise, MathF.Sqrt(2f * Decel * dist)) : 0f;
        float rate = target > _speed ? Accel : Decel;
        _speed = _speed < target ? MathF.Min(target, _speed + rate * dt) : MathF.Max(target, _speed - rate * dt);

        float step = _speed * _unit * dt * _facing;
        if (dir == _facing && MathF.Abs(step) > MathF.Abs(dx)) step = dx;
        float nx = _p.X + step;
        float lo = Inside(float.MinValue, cur), hi = Inside(float.MaxValue, cur);
        if (nx < lo || nx > hi)
        {
            _p.X = Math.Clamp(nx, lo, hi);
            _speed = 0f;
            Arrive();
            return;
        }
        _p.X = nx;
        _p.Y = cur.Y;
        float stride = 64f + 52f * _run.Value;
        _phase = (_phase + _speed / stride * dt) % 1f;
    }

    private void Arrive()
    {
        _goalX = null;
        _speed = 0f;
        if (_jump is { } j && MathF.Abs(_p.X - j.TakeoffX) <= 8f * _unit)
        {
            _facing = j.LandX >= _p.X ? 1f : -1f;
            Enter(RoamState.Crouch);
            return;
        }
        _jump = null;
        Enter(RoamState.Sit);
    }

    private void Launch()
    {
        if (_jump is not { } j)
        {
            Enter(RoamState.Sit);
            return;
        }
        _jump = null;
        float g = Gravity * _unit;
        var land = new Vector2(j.LandX, j.To.Y);
        float dx = land.X - _p.X;
        float apex = MathF.Min(_p.Y, land.Y) - (36f + 0.2f * MathF.Abs(dx) / _unit) * _unit;
        float vy = -MathF.Sqrt(2f * g * (_p.Y - apex));
        float t = -vy / g + MathF.Sqrt(2f * (land.Y - apex) / g);
        _v = new Vector2(dx / t, vy);
        _on = null;
        Enter(RoamState.Air);
    }

    private void Fall()
    {
        _on = null;
        _jump = null;
        _goalX = null;
        _v = new Vector2(_facing * _speed * _unit * 0.5f, 0f);
        _speed = 0f;
        Enter(RoamState.Air);
    }

    private void Fly(float dt)
    {
        var prev = _p;
        _v.Y += Gravity * _unit * dt;
        _p += _v * dt;
        if (MathF.Abs(_v.X) > 30f * _unit) _facing = _v.X > 0f ? 1f : -1f;

        if (Walls() is { } w)
        {
            if (_p.X < w.lo) { _p.X = w.lo; _v.X = -_v.X * 0.3f; }
            if (_p.X > w.hi) { _p.X = w.hi; _v.X = -_v.X * 0.3f; }
        }
        if (_v.Y <= 0f) return;

        int best = -1;
        for (int i = 0; i < _ledges.Count; i++)
        {
            var l = _ledges[i];
            if (prev.Y > l.Y + 0.5f || _p.Y < l.Y || !l.Covers(_p.X, 4f * _unit)) continue;
            if (best < 0 || l.Y < _ledges[best].Y) best = i;
        }
        if (best >= 0)
        {
            Land(_ledges[best]);
            return;
        }

        // Fell past everything (e.g. between monitors): land on the nearest floor.
        float lowest = float.MinValue;
        foreach (var l in _ledges) if (l.IsFloor) lowest = MathF.Max(lowest, l.Y);
        if (lowest > float.MinValue && _p.Y > lowest + 200f * _unit)
        {
            int f = LedgeUnder(new Vector2(_p.X, lowest));
            if (f >= 0)
            {
                var floor = _ledges[f];
                _p = new Vector2(Inside(_p.X, floor), floor.Y);
                Land(floor);
            }
        }
    }

    private void Land(Ledge l)
    {
        float impact = _v.Y / _unit;
        _p.Y = l.Y;
        _on = l;
        _v = Vector2.Zero;
        _squash.Velocity += Math.Clamp(impact * 0.004f, 0.5f, 7f);
        Enter(RoamState.Land);
        if (_jump is null)
        {
            float x = Inside(_p.X, l);
            if (MathF.Abs(x - _p.X) > 1f) _goalX = x;
        }
    }

    private void Animate(float dt)
    {
        bool eating = _act is RoamAct.Eat or RoamAct.Drink;
        // Sitting is side-on, the way a cat sits down after walking; it only turns to face you when
        // carried, in the litter box, or back at its desk.
        // Stroked at the base of the tail it stands side-on, so its rear can come up into the hand.
        bool sideAct = _act is RoamAct.Scratch or RoamAct.Demand or RoamAct.Angry || _act == RoamAct.Play && _playLie || _lickNow || _rumpPet;
        bool front = State == RoamState.Held
                     || State == RoamState.Sit && (_act is RoamAct.Litter || _act == RoamAct.Play && !_playLie || _faceViewer && !sideAct) && _fearNow < 0.3f;
        bool sitting = State == RoamState.Sit;
        _scratch.Target = _act == RoamAct.Scratch ? 1f : 0f;
        _sit.Target = sitting && !front && !eating && !(sideAct && !_lickNow) && !_rumpPet && _fearNow < 0.3f && _front.Value < 0.5f ? 1f : 0f;
        // The waking stretch: front legs out first, then a hind leg.
        float st = State == RoamState.Stretch ? _stateTime : -1f;
        _bow.Target = st >= 0.45f && st < 2.0f ? 1f : 0f;
        _hind.Target = st >= 2.0f && st < 3.05f ? 1f : 0f;
        _lick.Target = _lickNow && sitting && !front ? 1f : 0f;
        _roll.Target = sitting && _act == RoamAct.Play && _playLie ? 1f : 0f;
        _tap.Target = sitting && _act == RoamAct.Demand ? 1f : 0f;
        _rump.Target = _rumpPet && sitting ? 1f : 0f;
        _strain.Target = _act == RoamAct.Litter && _strainNow ? 1f : 0f;
        _arch.Target = _fearNow;
        _dip.Target = eating ? 1f : 0f;
        _litter.Target = _act == RoamAct.Litter ? 1f : 0f;
        _front.Target = front ? 1f : 0f;
        _face.Target = _facing;
        _move.Target = State == RoamState.Walk ? Math.Clamp(_speed / WalkSpeed, 0f, 1f) : 0f;
        _run.Target = Math.Clamp((_speed - WalkSpeed) / (RunSpeed - WalkSpeed) * 1.5f, 0f, 1f);
        // Turning between sitting (front) and walking (side) dips a little, like getting up or settling down.
        float turning = 1f - MathF.Abs(2f * Math.Clamp(_front.Value, 0f, 1f) - 1f);
        _crouch.Target = State == RoamState.Crouch ? 1f : State == RoamState.Land ? 0.3f
                       : _act == RoamAct.Angry && sitting ? 0.45f : 0.35f * turning;
        _lie.Target = State == RoamState.Lie && _front.Value < 0.3f ? 1f : 0f;
        _air.Target = State == RoamState.Air ? 1f : 0f;
        _falling.Target = State == RoamState.Air && _v.Y > 0f ? 1f : 0f;
        _pitch.Target = State == RoamState.Air
            ? Math.Clamp(-MathF.Atan2(_v.Y, MathF.Abs(_v.X) + 60f * _unit) * 0.32f, -0.35f, 0.35f)
            : 0f;
        _held.Target = State == RoamState.Held ? 1f : 0f;
        _squash.Target = 0f;

        _front.Step(dt); _face.Step(dt); _move.Step(dt); _run.Step(dt); _crouch.Step(dt); _lie.Step(dt);
        _air.Step(dt); _falling.Step(dt); _pitch.Step(dt); _held.Step(dt); _squash.Step(dt);
        _dip.Step(dt); _litter.Step(dt); _arch.Step(dt); _sit.Step(dt); _scratch.Step(dt);
        _bow.Step(dt); _hind.Step(dt); _lick.Step(dt); _roll.Step(dt); _tap.Step(dt); _rump.Step(dt); _strain.Step(dt);

        Pose = new RoamPose
        {
            State = State,
            // Turning round passes through facing you, so the picture never flips.
            Front = Math.Clamp(MathF.Max(_front.Value, 0.95f * (1f - MathF.Abs(Math.Clamp(_face.Value, -1f, 1f)))), 0f, 1f),
            Face = Math.Clamp(_face.Value, -1f, 1f),
            GaitPhase = _phase,
            Run = Math.Clamp(_run.Value, 0f, 1f),
            Move = Math.Clamp(_move.Value, 0f, 1.2f),
            Crouch = Math.Clamp(_crouch.Value, 0f, 1.2f),
            Lie = Math.Clamp(_lie.Value, 0f, 1f),
            Pitch = _pitch.Value,
            Air = Math.Clamp(_air.Value, 0f, 1f),
            Falling = Math.Clamp(_falling.Value, 0f, 1f),
            Squash = Math.Clamp(_squash.Value, -0.6f, 1f),
            Held = Math.Clamp(_held.Value, 0f, 1f),
            Dip = Math.Clamp(_dip.Value, 0f, 1f),
            Chew = _chew,
            Litter = Math.Clamp(_litter.Value, 0f, 1f),
            Arch = Math.Clamp(_arch.Value, 0f, 1.2f),
            Sit = Math.Clamp(_sit.Value, 0f, 1f),
            Scratch = Math.Clamp(_scratch.Value, 0f, 1f),
            Bow = Math.Clamp(_bow.Value, 0f, 1f),
            HindStretch = Math.Clamp(_hind.Value, 0f, 1f),
            Lick = Math.Clamp(_lick.Value, 0f, 1f),
            Roll = Math.Clamp(_roll.Value, 0f, 1f),
            Tap = Math.Clamp(_tap.Value, 0f, 1f),
            RumpUp = Math.Clamp(_rump.Value, 0f, 1.2f),
            Strain = Math.Clamp(_strain.Value, 0f, 1f),
        };
    }

    private void Enter(RoamState s)
    {
        if (State == s) return;
        State = s;
        _stateTime = 0f;
    }

    // ======================================================================================
    // Ledge helpers
    // ======================================================================================

    private static bool Same(Ledge a, Ledge b) =>
        a.Owner == b.Owner && MathF.Abs(a.Y - b.Y) < 1.5f && a.X0 < b.X1 && b.X0 < a.X1;

    private int Match(Ledge l)
    {
        for (int i = 0; i < _ledges.Count; i++)
            if (Same(_ledges[i], l)) return i;
        return -1;
    }

    /// <summary>The ledge still under the paws after a rescan, if any.</summary>
    private Ledge? FindSupport(nint owner)
    {
        float slack = EdgeMargin * _unit * 0.5f;
        foreach (var l in _ledges)
            if (l.Owner == owner && MathF.Abs(l.Y - _p.Y) <= 3f && l.Covers(_p.X, -slack)) return l;
        foreach (var l in _ledges)
            if (MathF.Abs(l.Y - _p.Y) <= 1.5f && l.Covers(_p.X, -slack)) return l;
        return null;
    }

    /// <summary>Clamps x to where the paws can stand on a ledge.</summary>
    private float Inside(float x, Ledge l)
    {
        float m = EdgeMargin * _unit;
        if (l.Width <= 2f * m) return (l.X0 + l.X1) / 2f;
        return Math.Clamp(x, l.X0 + m, l.X1 - m);
    }

    private (float lo, float hi)? Walls()
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var l in _ledges)
        {
            if (!l.IsFloor) continue;
            lo = MathF.Min(lo, l.X0 + EdgeMargin * _unit);
            hi = MathF.Max(hi, l.X1 - EdgeMargin * _unit);
        }
        return lo < hi ? (lo, hi) : null;
    }
}
