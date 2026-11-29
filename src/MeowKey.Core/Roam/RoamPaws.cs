using System.Numerics;
using MeowKey.Core.Animation;
using MeowKey.Core.Behavior;
using MeowKey.Core.Desk;

namespace MeowKey.Core.Roam;

/// <summary>
/// The sitting roaming cat's front paws (front-view design units): resting on the ground, or
/// borrowed by a behaviour such as grooming (lick the paw, wash the face) or a swat at the pointer.
/// </summary>
public sealed class RoamPaws
{
    /// <summary>Behaviour targets are relative to this point, as on the desk.</summary>
    public static readonly Vector2 HeadRef = new(128f, 86f);
    /// <summary>The cat's left paw rests on the screen's right.</summary>
    public static readonly Vector2 RestLeft = new(145f, 235f), RestRight = new(111f, 235f);

    private Spring2 _left = new(RestLeft, 5.5f, 0.8f), _right = new(RestRight, 5.5f, 0.8f);
    private Spring _leftLift = new(0f, 6f), _rightLift = new(0f, 6f);

    public Vector2 Left => _left.Value;
    public Vector2 Right => _right.Value;
    public float LeftLift => _leftLift.Value;
    public float RightLift => _rightLift.Value;
    /// <summary>Drawn over the face (it stays in front until it is back down).</summary>
    public bool LeftInFront { get; private set; }
    public bool RightInFront { get; private set; }

    public bool IsMoving => !_left.IsSettled(0.2f) || !_right.IsSettled(0.2f);

    /// <param name="sitting">Only a sitting cat (front view) uses its paws.</param>
    /// <param name="other">A second request for the other paw (both paws over the eyes).</param>
    public void Update(float dt, PawRequest? paw, bool sitting, PawRequest? other = null)
    {
        var forLeft = paw is { Hand: Hand.Left } ? paw : other is { Hand: Hand.Left } ? other : null;
        var forRight = paw is { Hand: Hand.Right } ? paw : other is { Hand: Hand.Right } ? other : null;
        Aim(ref _left, ref _leftLift, Hand.Left, RestLeft, forLeft, sitting, out bool leftFront);
        Aim(ref _right, ref _rightLift, Hand.Right, RestRight, forRight, sitting, out bool rightFront);
        LeftInFront = leftFront || LeftInFront && Vector2.Distance(_left.Value, RestLeft) > 24f;
        RightInFront = rightFront || RightInFront && Vector2.Distance(_right.Value, RestRight) > 24f;
        _left.Step(dt);
        _right.Step(dt);
        _leftLift.Step(dt);
        _rightLift.Step(dt);
    }

    private static void Aim(ref Spring2 pos, ref Spring lift, Hand hand, Vector2 rest, PawRequest? paw, bool sitting, out bool inFront)
    {
        if (sitting && paw is { } p && p.Hand == hand)
        {
            pos.Target = HeadRef + p.Target;
            lift.Target = p.Lift;
            inFront = p.InFront;
        }
        else
        {
            pos.Target = rest;
            lift.Target = 0f;
            inFront = false;
        }
    }
}
