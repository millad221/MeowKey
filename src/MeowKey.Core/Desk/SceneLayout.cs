using System.Numerics;
using MeowKey.Core.Cat;

namespace MeowKey.Core.Desk;

public enum HitPart : byte { None, Head, Body, Rump }

public readonly record struct RectF(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public Vector2 Center => new(X + W / 2f, Y + H / 2f);
    public bool Contains(Vector2 p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
}

/// <summary>Four corners of a key cap (top-left, top-right, bottom-right, bottom-left on screen).</summary>
public readonly record struct Quad(Vector2 A, Vector2 B, Vector2 C, Vector2 D)
{
    public Vector2 Center => (A + B + C + D) / 4f;
    public float MinX => MathF.Min(MathF.Min(A.X, B.X), MathF.Min(C.X, D.X));
    public float MaxX => MathF.Max(MathF.Max(A.X, B.X), MathF.Max(C.X, D.X));

    /// <summary>Shrinks toward the centre by <paramref name="by"/> units.</summary>
    public Quad Inset(float by)
    {
        var c = Center;
        Vector2 In(Vector2 p) { var d = c - p; float l = d.Length(); return l < 1e-4f ? p : p + d / l * by; }
        return new Quad(In(A), In(B), In(C), In(D));
    }

    public Quad Offset(Vector2 v) => new(A + v, B + v, C + v, D + v);
}

/// <summary>
/// Geometry of the desk scene in scene units (y down). The cat sits behind the desk facing the
/// viewer, so its keyboard faces the cat: the space bar is nearest the cat (top) and the cat's
/// left-hand keys are on the screen's right. The keyboard is drawn in perspective (wider at the
/// front). A right-handed cat keeps its mouse on its right — the screen's left.
/// </summary>
public sealed class SceneLayout
{
    public const float Width = 300f;
    public const float Height = 262f;

    // A low, flat keyboard: shallow top face, thin front edge.
    private const float KbFarY = 210f, KbNearY = 240f;
    private const float KbFarW = 148f, KbNearW = 162f;
    private const float KbPad = 4f;
    public const float KbThickness = 6f;

    public SceneLayout(bool leftHanded = false)
    {
        LeftHanded = leftHanded;
        float catCx = Width / 2f;
        CatOffset = new Vector2(catCx - CatShapes.DesignSize / 2f, 4f);

        // The keyboard sits a little toward the side away from the mouse.
        float side = leftHanded ? -1f : 1f;           // +1: mouse on screen-left, keyboard shifted right
        KbCenterX = catCx + side * 10f;
        float kbHalf = KbNearW / 2f;
        Keyboard = new RectF(KbCenterX - kbHalf, KbFarY, KbNearW, KbNearY - KbFarY + KbThickness);

        float mouseCx = leftHanded ? Keyboard.Right + 19f : Keyboard.X - 19f;
        MousePad = new RectF(mouseCx - 24f, 200f, 48f, 50f);
        MouseRest = new Vector2(mouseCx, 228f);
        float left = MathF.Min(Keyboard.X, MousePad.X) - 6f, right = MathF.Max(Keyboard.Right, MousePad.Right) + 6f;
        Desk = new RectF(left, 198f, right - left, 58f);

        // Cat's own left/right: its left shoulder is on the screen's right.
        ShoulderLeft = new Vector2(catCx + 27f, CatOffset.Y + 144f);
        ShoulderRight = new Vector2(catCx - 27f, CatOffset.Y + 144f);
        PawRestLeft = KeyCenter(KeyboardLayout.Find(0x21)!.Value) + new Vector2(0, 1f);   // F
        PawRestRight = KeyCenter(KeyboardLayout.Find(0x24)!.Value) + new Vector2(0, 1f);  // J
        HeadCenter = CatOffset + new Vector2(CatShapes.DesignSize / 2f, 86f);
    }

    public bool LeftHanded { get; }
    public float KbCenterX { get; }
    public Vector2 CatOffset { get; }
    public RectF Desk { get; }
    /// <summary>Bounding box of the keyboard (top face + front edge).</summary>
    public RectF Keyboard { get; }
    public RectF MousePad { get; }
    public Vector2 MouseRest { get; }
    public Vector2 ShoulderLeft { get; }
    public Vector2 ShoulderRight { get; }
    public Vector2 PawRestLeft { get; }
    public Vector2 PawRestRight { get; }
    public Vector2 HeadCenter { get; }

    /// <summary>Which of the cat's hands works the mouse.</summary>
    public Hand MouseHand => LeftHanded ? Hand.Left : Hand.Right;

    /// <summary>How far the mini mouse can travel from its rest position: only a little, like a real
    /// hand that nudges the mouse while the pointer crosses the whole screen.</summary>
    public Vector2 MouseRange => new(6f, 4f);

    /// <summary>Half-width and half-height of the mini mouse.</summary>
    public static Vector2 MouseSize => new(12f, 16f);

    /// <summary>Where the paw rests on the mouse: on its back edge, so the buttons stay visible.</summary>
    public Vector2 MousePalm(Vector2 mouseCenter) => mouseCenter + new Vector2(0, -MouseSize.Y + 1f);

    /// <summary>
    /// Maps keyboard-plane coordinates to the screen: u across (0 = screen left), t front-to-back
    /// (0 = back edge near the cat, 1 = front edge near the viewer).
    /// </summary>
    public Vector2 Project(float u, float t)
    {
        float y = KbFarY + KbPad * 0.6f + t * (KbNearY - KbFarY - KbPad * 1.2f);
        float w = KbFarW + (KbNearW - KbFarW) * t - KbPad * 2f;
        return new Vector2(KbCenterX + (u - 0.5f) * w, y);
    }

    /// <summary>The keyboard's top face outline.</summary>
    public Quad KeyboardTop => new(
        new(KbCenterX - KbFarW / 2f, KbFarY), new(KbCenterX + KbFarW / 2f, KbFarY),
        new(KbCenterX + KbNearW / 2f, KbNearY), new(KbCenterX - KbNearW / 2f, KbNearY));

    /// <summary>A key cap. Rotated 180° for the viewer: the cat's row 0 (farthest from it) is at the front.</summary>
    public Quad KeyQuad(KeyDef k)
    {
        float u0 = 1f - (k.Col + k.Width) / KeyboardLayout.RowUnits;
        float u1 = 1f - k.Col / KeyboardLayout.RowUnits;
        float t0 = (KeyboardLayout.Rows - 1 - k.Row) / (float)KeyboardLayout.Rows;
        float t1 = (KeyboardLayout.Rows - k.Row) / (float)KeyboardLayout.Rows;
        return new Quad(Project(u0, t0), Project(u1, t0), Project(u1, t1), Project(u0, t1));
    }

    public Vector2 KeyCenter(KeyDef k) => KeyQuad(k).Center;

    /// <summary>Which part of the scene is under a point (for petting, dragging, click-through).</summary>
    public HitPart HitTest(Vector2 p)
    {
        var hd = (p - (HeadCenter + new Vector2(0, -8f))) / new Vector2(60f, 58f);
        if (hd.LengthSquared() <= 1f) return HitPart.Head;

        var bd = (p - (CatOffset + new Vector2(128f, 180f))) / new Vector2(56f, 62f);
        // The haunches either side, low down, where the tail starts.
        if (bd.LengthSquared() <= 1f) return bd.Y > 0.2f && MathF.Abs(bd.X) > 0.45f ? HitPart.Rump : HitPart.Body;
        if (Desk.Contains(p)) return HitPart.Body;
        return HitPart.None;
    }
}
