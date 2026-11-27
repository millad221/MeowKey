using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Desk;

namespace MeowKey.Rendering;

/// <summary>
/// Draws the full desk scene in depth order: cat body → desk → arms → neck accessories → head →
/// any paw that is in front of the face (grooming, swatting) → popping key letters → particles.
/// </summary>
internal sealed class SceneRenderer : IDisposable
{
    public SceneRenderer(GpuContext gpu, CatAppearance cat, DeskTheme desk)
    {
        Cat = new CatRenderer(gpu, cat);
        Desk = new DeskRenderer(gpu, desk);
    }

    public CatRenderer Cat { get; }
    public DeskRenderer Desk { get; }

    /// <summary>Builds cached static layers for this scale. Call outside BeginDraw/EndDraw.</summary>
    public void Prepare(SceneLayout layout, Matrix3x2 world) => Desk.Prepare(layout, world.M11);

    /// <param name="world">Scene units → target pixels.</param>
    public void Draw(in CatPose cat, DeskRig desk, SceneLayout layout, Matrix3x2 world, float time,
                     Core.Behavior.Particles? particles = null)
    {
        var catWorld = Matrix3x2.CreateTranslation(layout.CatOffset) * world;
        var d = desk.Pose;

        Cat.DrawBack(cat, catWorld);
        Desk.Draw(layout, desk, world, time);

        // The mouse arm goes last among the arms so it rests on top of the mouse.
        bool mouseIsLeft = layout.MouseHand == Hand.Left;
        var pose = cat;
        void Arm(Hand h)
        {
            // Shoulders ride on the leaning body; legs stay nearly straight columns, bowing a little
            // only when the paw is lifted or tucked close.
            bool left = h == Hand.Left;               // the cat's left = the screen's right
            var shoulderScene = left ? layout.ShoulderLeft : layout.ShoulderRight;
            var shoulder = layout.CatOffset + Cat.BodyPoint(shoulderScene - layout.CatOffset, pose);
            var paw = left ? d.LeftPaw : d.RightPaw;
            float lift = left ? d.LeftLift : d.RightLift, press = left ? d.LeftPress : d.RightPress;
            float extension = Vector2.Distance(shoulder, paw) / 85f;
            float bend = Math.Clamp((1.1f - extension) * 3f + 2f * lift, 0.3f, 3f) * (left ? 1f : -1f);
            Cat.DrawArm(shoulder, paw, lift, press, bend, world, InFront(h));
        }
        var first = mouseIsLeft ? Hand.Right : Hand.Left;
        var second = mouseIsLeft ? Hand.Left : Hand.Right;
        bool InFront(Hand h) => h == Hand.Left ? d.LeftInFront : d.RightInFront;

        if (!InFront(first)) Arm(first);
        if (!InFront(second)) Arm(second);
        Cat.DrawNeck(cat, catWorld);
        Cat.DrawHead(cat, catWorld);
        if (InFront(first)) Arm(first);
        if (InFront(second)) Arm(second);
        Desk.DrawPops(desk, world);
        if (particles is not null) Cat.DrawParticles(particles, catWorld);
    }

    public void Dispose()
    {
        Cat.Dispose();
        Desk.Dispose();
    }
}
