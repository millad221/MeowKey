using System.Numerics;

namespace MeowKey.Core.Cat;

/// <summary>Everything the renderer needs to draw one frame. Produced by <see cref="CatRig"/>.</summary>
public struct CatPose
{
    /// <summary>Breathing phase 0 (exhaled) .. 1 (inhaled).</summary>
    public float Breath;
    /// <summary>Whole-body lean in radians around the base (+ = top moves to the screen's right).</summary>
    public float BodyLean;
    /// <summary>Whole-body shift in design units (weight moving between the paws).</summary>
    public Vector2 BodyShift;
    /// <summary>Head translation in design units.</summary>
    public Vector2 HeadOffset;
    /// <summary>Head roll in radians (positive = clockwise).</summary>
    public float HeadTilt;
    /// <summary>Head turn toward the pointer; shifts face features for a parallax "3D" turn.</summary>
    public Vector2 HeadLook;
    /// <summary>Pupil offset within the eye, length ≈ ≤ 1.</summary>
    public Vector2 Pupil;
    /// <summary>0 = narrow pupil, 1 = wide round pupil.</summary>
    public float PupilDilation;
    /// <summary>0 = eyes open, 1 = closed.</summary>
    public float LidClosure;
    /// <summary>0..1: happy closed "^^" eyes.</summary>
    public float Happy;
    public float EarLeft;
    public float EarRight;
    /// <summary>0..1 mouth opening (yawn).</summary>
    public float MouthOpen;
    /// <summary>0..1 tongue out (grooming).</summary>
    public float Tongue;
    /// <summary>0..1 bristled tail (startle).</summary>
    public float TailPuff;
    /// <summary>0..1 size of the snore bubble.</summary>
    public float SnoreBubble;
    /// <summary>Collar bell pendulum angle (radians).</summary>
    public float BellAngle;
    public TailChain Tail;
}
