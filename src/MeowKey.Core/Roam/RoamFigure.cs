using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;

namespace MeowKey.Core.Roam;

public struct SideLeg
{
    public Vector2 Top;
    public Vector2 Paw;
    /// <summary>Bow of the leg (design units, + toward the nose).</summary>
    public float Bend;
    public bool Front;
}

/// <summary>Where every part of the side-view cat is this frame (design units, feet at the origin, nose toward +x).</summary>
public struct SideFigure
{
    public Vector2 Torso;
    /// <summary>Scale of the canonical torso (<see cref="RoamFigure.TorsoRx"/> × <see cref="RoamFigure.TorsoRy"/>).</summary>
    public Vector2 TorsoScale;
    /// <summary>Screen rotation of the torso (radians, y down: negative lifts the nose).</summary>
    public float TorsoAngle;
    /// <summary>Where the head's pivot (its chin end) sits.</summary>
    public Vector2 Neck;
    public float HeadTilt;
    public Vector2 TailBase;
    public SideLeg FrontNear, FrontFar, HindNear, HindFar;
}

/// <summary>
/// The roaming cat's skeleton. Sitting, it reuses the front-facing desk cat with its paws on the
/// ground; walking, running, jumping and sleeping, it is seen from the side: a soft bean of a
/// torso on four tapering legs, with the same big head turned toward where it is going.
/// </summary>
public static class RoamFigure
{
    public const float TorsoRx = 51f, TorsoRy = 28f;
    /// <summary>The head is drawn a bit smaller from the side so the body reads as long.</summary>
    public const float SideHeadScale = 0.8f;
    /// <summary>The whole side view is drawn this much larger, so it matches the cat seen from the front.</summary>
    public const float SideScale = 1.28f;
    /// <summary>The point of the front-facing design that rests on the ground.</summary>
    public static readonly Vector2 FrontFeet = new(128f, 241f);

    /// <summary>The side-view torso: a soft bean, chest a little deeper than the rump, centred on the origin.</summary>
    public static PathData TorsoPath(float fur)
    {
        var pts = new List<Vector2>
        {
            new(51, -2), new(47, -16), new(35, -26), new(14, -28), new(-10, -27), new(-32, -25), new(-47, -17),
            new(-52, -2), new(-48, 14), new(-35, 24), new(-12, 27), new(12, 28), new(33, 25), new(46, 14),
        };
        return PathData.SmoothClosed(CatShapes.Fluff(pts, Vector2.Zero, 3.5f * fur, q => q.Y > 6f).ToArray());
    }

    /// <summary>A few tapered fur strokes on the haunch and behind the shoulder (torso frame).</summary>
    public static PathData TorsoHatches() => new PathData()
        .Append(PathData.Hatch(new(-37f, -3f), new(-34f, 9f), new(-26f, 20f), 2.7f))
        .Append(PathData.Hatch(new(-26f, -8f), new(-22f, 4f), new(-14f, 16f), 2.3f))
        .Append(PathData.Hatch(new(26f, 1f), new(28f, 11f), new(32f, 21f), 2.3f));

    public static SideFigure Side(in RoamPose p, float bodyWidth)
    {
        float bw = Math.Clamp(bodyWidth, 0.7f, 1.4f);
        float mv = p.Move, run = p.Run, ph = p.GaitPhase;
        float lie = p.Lie, cr = p.Crouch + 0.35f * p.Dip, sq = p.Squash, air = p.Air, fall = p.Falling, dip = p.Dip, arch = p.Arch;
        float sit = p.Sit * (1f - lie);
        float scr = p.Scratch, chew = p.Chew;
        const float tau = MathF.Tau;

        // A walk dips twice per cycle; a run rises and falls once, with a stretch.
        float bob = mv * ((1f - run) * 1.8f * (0.5f - 0.5f * MathF.Cos(2f * tau * ph))
                          + run * 4.5f * (0.5f + 0.5f * MathF.Sin(tau * ph)));
        float cy = -60f + bob + 15f * cr + 31f * lie + 10f * sq - 10f * arch;
        // Sitting side-on: the body tips up around its rump, which comes down to the ground.
        cy += 18f * sit - 14f * scr;
        float stretch = run * mv * 0.07f * MathF.Sin(tau * ph) + 0.1f * air * (1f - fall);
        // Frightened: an arched back (a taller, shorter body) on stiff legs.
        var scale = new Vector2(bw * (1f + stretch + 0.06f * lie + 0.06f * sq - 0.1f * arch - 0.18f * sit - 0.15f * scr), 1f - 0.1f * lie - 0.1f * sq + 0.22f * arch);
        // Eating or drinking: the front end goes down to the bowl.
        float angle = -(0.6f * p.Pitch + run * mv * 0.06f * MathF.Cos(tau * ph)) + 0.06f * cr + 0.16f * dip - 0.95f * sit - 1.15f * scr;
        var torso = new Vector2(-6f * sit, cy);
        var rot = Matrix3x2.CreateRotation(angle);
        Vector2 At(float lx, float ly) => torso + Vector2.Transform(new Vector2(lx * scale.X, ly * scale.Y), rot);

        var f = new SideFigure
        {
            Torso = torso,
            TorsoScale = scale,
            TorsoAngle = angle,
            Neck = At(38f, -14f) + new Vector2(8f, 12f) * lie + new Vector2(4f, 4f) * sit + new Vector2(4f, 14f) * arch + new Vector2(14f, 24f + 2.5f * MathF.Sin(p.Chew * 9f)) * dip,
            HeadTilt = -0.4f * angle * (1f - sit) * (1f - scr) - 0.1f * scr + 0.16f * lie - 0.05f * cr + 0.3f * dip + 0.12f * arch,
            TailBase = At(-46f + 8f * lie, -9f + 15f * lie),
        };

        // Gait: a lateral-sequence walk blending into a trot as the cat speeds up.
        float stride = 64f + 52f * run, duty = 0.62f - 0.22f * run;
        float reach = stride * duty * 0.5f * mv, lift = (8f + 3f * run) * mv;
        var shoulder = At(30f, 8f);
        var hip = At(-31f, 6f);
        float frontX = 30f * bw, hindX = -30f * bw;

        (Vector2 paw, float up) Foot(float offset, float baseX)
        {
            float u = (ph + offset) % 1f;
            if (u < 0f) u += 1f;
            if (u < duty)
            {
                float s = u / duty;
                return (new Vector2(baseX + reach * (1f - 2f * s), 0f), 0f);
            }
            float w = (u - duty) / (1f - duty);
            float e = w * w * (3f - 2f * w);
            float h = MathF.Sin(MathF.PI * w);
            return (new Vector2(baseX + reach * (2f * e - 1f), -lift * h), h * mv);
        }

        SideLeg Leg(bool front, bool near, float offset)
        {
            var top = front ? shoulder : hip;
            var (paw, up) = Foot(offset, front ? frontX : hindX);

            // In the air the legs stretch out, then the front paws reach down for the landing.
            var flyUp = front ? new Vector2(58f, cy + 22f) : new Vector2(-72f, cy + 40f);
            var flyDown = front ? new Vector2(36f, -2f) : new Vector2(-42f, -12f);
            paw = Vector2.Lerp(paw, Vector2.Lerp(flyUp, flyDown, fall), air);
            // Curled up asleep: front paws tucked forward, hind legs folded under.
            var tuck = front ? new Vector2(near ? 46f : 40f, -3f) : new Vector2(-12f, -3f);
            paw = Vector2.Lerp(paw, tuck, lie);
            paw.X += (front ? 7f : -7f) * arch;
            // Sitting: front paws together under the chest, hind legs folded under the haunch.
            if (front) paw = Vector2.Lerp(paw, new Vector2(near ? 26f : 22f, 0f), sit);
            else paw = Vector2.Lerp(paw, new Vector2(near ? 6f : 2f, -1f), sit);
            // Scratching: up on the hind legs, front paws pulling down the post in turn.
            if (front) paw = Vector2.Lerp(paw, new Vector2(44f, -92f + 12f * MathF.Sin(chew * 7f + (near ? 0f : MathF.PI))), scr);
            else paw = Vector2.Lerp(paw, new Vector2(near ? -2f : -6f, 0f), scr);

            if (!near)
            {
                top += new Vector2(4f, -3f);
                paw += new Vector2(3f, -2f);
            }
            float rest = 52f;
            float squeeze = Math.Clamp(1f - Vector2.Distance(top, paw) / rest, 0f, 1f);
            float bend = (front ? (2f + 5f * up) * (1f - sit) : -(3f + 4f * up) * (1f - sit) + 6f * sit) * (1f - 0.7f * scr);
            bend = Math.Clamp(bend * (1f + 1.5f * squeeze), -9f, 9f);
            return new SideLeg { Top = top, Paw = paw, Bend = bend, Front = front };
        }

        float fo = 0.25f + 0.25f * run;
        f.HindNear = Leg(false, true, 0f);
        f.FrontNear = Leg(true, true, fo);
        f.HindFar = Leg(false, false, 0.5f);
        f.FrontFar = Leg(true, false, fo + 0.5f);
        return f;
    }

    /// <summary>Rough head centre relative to the feet (design units), for aiming the gaze.</summary>
    public static Vector2 HeadCenter(in RoamPose p) =>
        p.Front >= 0.5f ? new Vector2(0f, -150f) : new Vector2((p.Face < 0f ? -1f : 1f) * 40f, -104f + 50f * p.Lie) * SideScale;

    /// <summary>Tail carriage: held high while walking, streaming behind when running, lying flat when asleep.</summary>
    public static (float lift, float curl) Tail(in RoamPose p)
    {
        float side = 1f - p.Front;
        // Held up at a slant behind the back (not straight up, where it would vanish against the body),
        // swaying a little with every step.
        float sway = 0.14f * p.Move * MathF.Sin(MathF.Tau * p.GaitPhase);
        float sit = MathF.Max(p.Sit, p.Scratch) * (1f - p.Lie);
        // Sitting, the tail comes down and curls forward along the ground.
        float lift = side * (0.1f - 0.5f * p.Move * (1f - p.Run) + 0.2f * p.Run * p.Move + 0.5f * p.Air + sway - 0.9f * p.Arch + 0.2f * sit) + 1.15f * p.Lie;
        float curl = side * (0.1f * p.Move + 0.06f * p.Run * p.Move + 0.1f * sit) + 0.04f * p.Lie;
        return (lift, curl);
    }

    /// <summary>What is under a point given in roam units relative to the feet.</summary>
    public static HitPart HitTest(Vector2 q, in RoamPose p, float bodyWidth)
    {
        if (p.Front >= 0.5f)
        {
            if (((q - new Vector2(0f, -150f)) / new Vector2(58f, 56f)).LengthSquared() <= 1f) return HitPart.Head;
            if (((q - new Vector2(0f, -62f)) / new Vector2(56f, 64f)).LengthSquared() <= 1f) return HitPart.Body;
            return HitPart.None;
        }
        if (p.Face < 0f) q.X = -q.X;
        q /= SideScale;
        var f = Side(p, bodyWidth);
        var head = f.Neck + new Vector2(0f, -30f);
        if (((q - head) / new Vector2(46f, 42f)).LengthSquared() <= 1f) return HitPart.Head;
        if (((q - f.Torso) / new Vector2(TorsoRx * f.TorsoScale.X + 6f, TorsoRy + 8f)).LengthSquared() <= 1f) return HitPart.Body;
        if (q.X > -48f && q.X < 48f && q.Y > f.Torso.Y && q.Y < 2f) return HitPart.Body;
        return HitPart.None;
    }
}
