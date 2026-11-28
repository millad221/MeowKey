using System.Numerics;
using MeowKey.Core.Behavior;
using MeowKey.Core.Cat;
using MeowKey.Core.Roam;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>The roaming cat: sitting it is the desk cat with its paws on the ground; on the move it is drawn from the side.</summary>
internal sealed partial class CatRenderer
{
    private const float SideLookShift = 1.5f;

    private ID2D1Geometry _sideTorso = null!, _sideHatches = null!, _sideBristle = null!;
    private List<(ID2D1Geometry g, Mark m)> _sideMarks = null!;
    private RgbaColor _farLeg;

    private void CreateRoamResources(RgbaColor baseColor)
    {
        float fur = _look.Hairless ? 0f : Math.Clamp(_look.FurLength, 0f, 1f);
        _sideTorso = Geo(RoamFigure.TorsoPath(fur));
        _sideHatches = Geo(RoamFigure.TorsoHatches());
        _sideBristle = Geo(RoamFigure.TorsoBristle());
        _sideMarks = CoatPattern.SideMarks(_look, _marks).Select(m => (Geo(m.Path), m)).ToList();
        _farLeg = _darkCat ? baseColor.Mix(new RgbaColor(1, 1, 1), 0.1f) : baseColor.Darker(0.12f);
    }

    /// <param name="world">Roam units (feet at the origin) → target pixels.</param>
    /// <param name="paws">The sitting cat's front paws; null keeps them resting.</param>
    public void DrawRoam(in CatPose cat, in RoamPose rp, Matrix3x2 world, Particles? particles, RoamPaws? paws = null)
    {
        // Turning (side ↔ front, or left ↔ right) cross-fades the views, a little narrower mid-turn,
        // instead of flipping the picture: it reads as the cat turning round, not a card flipping.
        float front = Ease((rp.Front - 0.15f) / 0.7f);
        float right = Ease((rp.Face + 0.45f) / 0.9f);
        float side = 1f - front;
        float squeeze = 0.82f + 0.18f * MathF.Abs(2f * front - 1f);
        float reverse = 0.82f + 0.18f * MathF.Abs(2f * right - 1f);
        var c = cat;
        var p = rp;
        bool frontLeads = front >= 0.5f, rightLeads = right >= 0.5f;

        void Faded(float alpha, Action draw)
        {
            if (alpha <= 0.004f) return;
            if (alpha >= 0.996f) { draw(); return; }
            var ctx = _gpu.Ctx;
            var saved = ctx.Transform;
            ctx.Transform = Matrix3x2.Identity;
            ctx.PushLayer(new LayerParameters1
            {
                ContentBounds = LayerBounds, MaskAntialiasMode = AntialiasMode.PerPrimitive,
                MaskTransform = Matrix3x2.Identity, Opacity = alpha, LayerOptions = LayerOptions1.None,
            }, null!);
            ctx.Transform = saved;
            draw();
            ctx.PopLayer();
        }

        Faded(side * right, () => DrawSide(c, p, squeeze * reverse, world, !frontLeads && rightLeads ? particles : null));
        Faded(side * (1f - right), () => DrawSide(c, p, -squeeze * reverse, world, !frontLeads && !rightLeads ? particles : null));
        Faded(front, () => DrawFrontSit(c, p, Matrix3x2.CreateScale(squeeze, 1f) * world, world, frontLeads ? particles : null, paws));
    }

    private static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    private void DrawFrontSit(in CatPose cat, in RoamPose rp, Matrix3x2 w, Matrix3x2 plain, Particles? particles, RoamPaws? paws)
    {
        var pose = cat;
        pose.BodyLean *= 0.4f;
        pose.BodyShift = Vector2.Zero;
        // Carried: the body hangs a little longer under the head. Straining in the litter box:
        // hunched a little lower, with a tremble.
        float strain = rp.Strain;
        var catWorld = Matrix3x2.CreateTranslation(-RoamFigure.FrontFeet)
                     * Matrix3x2.CreateScale(1f, 1f + 0.08f * rp.Held, new Vector2(0f, -150f))
                     * Matrix3x2.CreateScale(1f + 0.03f * strain, 1f - 0.07f * strain, Vector2.Zero)
                     * Matrix3x2.CreateTranslation(0.9f * strain * MathF.Sin(rp.Chew * 47f), 0f) * w;

        float held = rp.Held;
        void Arm(float sd, in CatPose pose, bool overFace = false)
        {
            // sd = +1 is the screen's right, which is the cat's left paw.
            bool left = sd > 0f;
            var rest = left ? RoamPaws.RestLeft : RoamPaws.RestRight;
            var at = paws is null ? rest : left ? paws.Left : paws.Right;
            float lift = paws is null ? 0f : left ? paws.LeftLift : paws.RightLift;
            var shoulder = BodyPoint(new Vector2(128f + sd * 27f, 140f), pose);
            var paw = Vector2.Lerp(at, new Vector2(128f + sd * 44f, 206f), held);
            float ext = Vector2.Distance(shoulder, paw) / 85f;
            float bend = Math.Clamp((1.1f - ext) * 3f + 2f * lift, 0.3f, 3f) * sd;
            DrawArm(shoulder, paw, lift, 0f, bend, catWorld, overFace);
        }
        bool leftFront = paws?.LeftInFront == true, rightFront = paws?.RightInFront == true;

        DrawBack(pose, catWorld);
        if (!rightFront) Arm(-1f, pose);
        if (!leftFront) Arm(1f, pose);
        DrawNeck(pose, catWorld);
        DrawHead(pose, catWorld);
        // A paw at work (licked, washing the face, swatting) goes over the face.
        if (rightFront) Arm(-1f, pose, true);
        if (leftFront) Arm(1f, pose, true);
        if (particles is not null) DrawParticles(particles, Matrix3x2.CreateTranslation(-RoamFigure.FrontFeet) * plain);
    }

    private void DrawSide(in CatPose cat, in RoamPose rp, float sx, Matrix3x2 plain, Particles? particles)
    {
        var ctx = _gpu.Ctx;
        var w = Matrix3x2.CreateScale(sx * RoamFigure.SideScale, RoamFigure.SideScale) * plain;
        var f = RoamFigure.Side(rp, _look.BodyWidth);

        // The tail chain grows toward +x; mirrored, it trails behind the rump.
        DrawTail(cat, Matrix3x2.CreateScale(-1.12f, 1.12f) * Matrix3x2.CreateTranslation(f.TailBase) * w);

        DrawSideLeg(f.HindFar, true, w);
        DrawSideLeg(f.FrontFar, true, w);

        float b = cat.Breath;
        var torsoM = Matrix3x2.CreateScale(f.TorsoScale * new Vector2(1f + 0.01f * b, 1f + 0.03f * b))
                   * Matrix3x2.CreateRotation(f.TorsoAngle) * Matrix3x2.CreateTranslation(f.Torso) * w;
        // Frightened: hackles up along the back.
        if (cat.TailPuff > 0.03f && !_look.Hairless)
        {
            float k = Math.Clamp(cat.TailPuff, 0f, 1f);
            ctx.Transform = Matrix3x2.CreateScale(0.92f + 0.1f * k, 0.9f + 0.14f * k, new Vector2(0f, 8f)) * torsoM;
            ctx.FillGeometry(_sideBristle, B(Slot(_marks.BaseSlot), Math.Clamp(k * 1.6f, 0f, 1f)));
        }
        ctx.Transform = torsoM;
        Part(_sideTorso, _marks.BaseSlot, _sideMarks);
        ctx.FillGeometry(_sideHatches, B(_hatch));

        DrawSideLeg(f.HindNear, false, w);
        DrawSideLeg(f.FrontNear, false, w);

        // The same head, turned toward where the cat is going.
        var head = cat;
        head.BodyLean = 0f;
        head.BodyShift = Vector2.Zero;
        // Walking it looks where it goes; sitting it turns its head toward you or the pointer.
        float look = SideLookShift + (cat.HeadLook.X * MathF.Sign(sx) * 0.8f - SideLookShift) * rp.Sit;
        // Washing its flank it looks back over its body; on its back it watches its paws.
        float lick = rp.Lick * rp.Sit;
        look += (-SideLookShift * 1.1f - look) * lick;
        float lookY = cat.HeadLook.Y * (0.5f + 0.5f * rp.Sit) + 0.7f * lick - 0.5f * rp.Roll;
        head.HeadLook = new Vector2(look, lookY);
        head.HeadOffset = new Vector2(0f, cat.HeadOffset.Y * 0.5f);
        head.HeadTilt = cat.HeadTilt * 0.5f + f.HeadTilt;
        var s = _shapes;
        var toNeck = Matrix3x2.CreateTranslation(-s.HeadPivot) * Matrix3x2.CreateScale(RoamFigure.SideHeadScale);
        DrawHead(head, toNeck * Matrix3x2.CreateTranslation(f.Neck) * w);

        if (particles is not null)
            DrawParticles(particles, toNeck * Matrix3x2.CreateTranslation(new Vector2(f.Neck.X * sx, f.Neck.Y) * RoamFigure.SideScale) * plain);
    }

    private void DrawSideLeg(in SideLeg l, bool far, Matrix3x2 w)
    {
        var ctx = _gpu.Ctx;
        ctx.Transform = w;
        var paw = l.Paw + new Vector2(0f, -4.5f);
        float rTop = l.Front ? 12f : 15.5f;
        var baseColor = Slot(_marks.BaseSlot);
        using (var leg = D2DPath.ToGeometry(_gpu.Factory, PathData.Limb(l.Top, paw, l.Bend, rTop, 5.2f, 1.6f, 0f)))
        {
            ctx.FillGeometry(leg, B(far ? _farLeg : baseColor));
            CoatPattern.ArmMarks(_marks, l.Top, paw, _frameMarks);
            FrameMarks(leg);
        }
        var pawColor = Slot(_marks.PawSlot);
        var c = pawColor == baseColor ? (far ? _farLeg : _armTone) : far ? pawColor.Darker(0.1f) : pawColor;
        ctx.FillEllipse(new Ellipse(paw + new Vector2(2f, 1.6f), 7f, 4.6f), B(c));
    }
}
