using System.Numerics;

namespace MeowKey.Core.Cat;

public enum AccSlot : byte { Main, Dark, Gold, White, Black, Lens, Brown, Pink }

/// <summary>One shape of an accessory. Filled parts get the cat's outline; stroke parts are lines.</summary>
public readonly record struct AccPart(PathData Path, AccSlot Slot, bool Stroke = false, float Width = 2.2f, float Alpha = 1f);

/// <summary>Accessory geometry, grouped by the frame it moves with and its depth.</summary>
public sealed class AccessoryShapes
{
    /// <summary>Behind the head (antlers).</summary>
    public List<AccPart> HeadBack { get; } = new();
    /// <summary>On top of the head (hats, bows, headphones).</summary>
    public List<AccPart> HeadFront { get; } = new();
    /// <summary>On the face, moving with the eyes (glasses).</summary>
    public List<AccPart> Face { get; } = new();
    /// <summary>Around the neck (moves with the body).</summary>
    public List<AccPart> Neck { get; } = new();
    /// <summary>A bell hanging here swings like a pendulum.</summary>
    public Vector2? BellAnchor { get; set; }
}

public static class Accessories
{
    private const float Cx = CatShapes.DesignSize / 2f;

    public static RgbaColor Resolve(CatAppearance a, AccSlot slot) => slot switch
    {
        AccSlot.Main => a.AccessoryColor,
        AccSlot.Dark => a.AccessoryColor.Darker(0.35f),
        AccSlot.Gold => RgbaColor.FromHex("#F2C14E"),
        AccSlot.White => RgbaColor.FromHex("#FFFFFF"),
        AccSlot.Black => RgbaColor.FromHex("#1E1E24"),
        AccSlot.Lens => RgbaColor.FromHex("#BFE3FF"),
        AccSlot.Brown => RgbaColor.FromHex("#9C6B3F"),
        _ => RgbaColor.FromHex("#F7B7C8"),
    };

    private static Vector2 V(float x, float y) => new(Cx + x, y);

    private static void Map(List<AccPart> parts, Matrix3x2 m)
    {
        for (int i = 0; i < parts.Count; i++) parts[i] = parts[i] with { Path = parts[i].Path.Transformed(m) };
    }

    private static PathData Lobe(Vector2 knot, Vector2 dir, float len, float half)
    {
        var n = new Vector2(-dir.Y, dir.X);
        return CatShapes.RoundedPolygon(new[] { knot, knot + dir * len + n * half, knot + dir * len - n * half },
                                        new[] { 2f, 4f, 4f }, bulge: 0.12f);
    }

    public static AccessoryShapes Build(CatAppearance a, CatShapes s)
    {
        var r = new AccessoryShapes();
        switch (a.Head)
        {
            case HeadAccessory.Beanie:
                r.HeadFront.Add(new(PathData.SmoothClosed(new[] { V(-63, 70), V(-58, 50), V(-40, 35), V(0, 28), V(40, 35), V(58, 50), V(63, 70), V(0, 74) }, 0.45f), AccSlot.Main));
                r.HeadFront.Add(new(PathData.Capsule(V(-62, 68), V(62, 68), 7.5f, 7.5f), AccSlot.Dark));
                for (int i = -2; i <= 2; i++)
                    r.HeadFront.Add(new(new PathData().MoveTo(V(i * 22, 62)).LineTo(V(i * 22, 74)), AccSlot.Main, Stroke: true, Width: 2f, Alpha: 0.7f));
                r.HeadFront.Add(new(PathData.Ellipse(V(0, 24), 10, 9), AccSlot.White));
                break;

            case HeadAccessory.PartyHat:
            {
                var cone = CatShapes.RoundedPolygon(new[] { V(6, 54), V(32, 9), V(48, 52) }, new[] { 4f, 3f, 4f }, bulge: 0.02f);
                r.HeadFront.Add(new(cone, AccSlot.Main));
                r.HeadFront.Add(new(new PathData().MoveTo(V(14, 40)).LineTo(V(42, 40)).MoveTo(V(22, 26)).LineTo(V(38, 26)), AccSlot.Gold, Stroke: true, Width: 3f));
                r.HeadFront.Add(new(PathData.Ellipse(V(32, 9), 6, 6), AccSlot.Gold));
                break;
            }

            case HeadAccessory.Crown:
            {
                var pts = new[] { V(-28, 56), V(-28, 30), V(-21, 41), V(-14, 25), V(-7, 41), V(0, 20), V(7, 41), V(14, 25), V(21, 41), V(28, 30), V(28, 56) };
                var radii = Enumerable.Repeat(1.6f, pts.Length).ToArray();
                r.HeadFront.Add(new(CatShapes.RoundedPolygon(pts, radii, bulge: 0f), AccSlot.Gold));
                r.HeadFront.Add(new(PathData.Ellipse(V(0, 47), 4, 4), AccSlot.Main));
                r.HeadFront.Add(new(PathData.Ellipse(V(-15, 49), 3, 3), AccSlot.Lens));
                r.HeadFront.Add(new(PathData.Ellipse(V(15, 49), 3, 3), AccSlot.Lens));
                break;
            }

            case HeadAccessory.BunnyEars:
                foreach (int side in new[] { -1, 1 })
                {
                    var c = V(side * 22, 26);
                    var rot = Matrix3x2.CreateRotation(side * 0.16f, c);
                    r.HeadFront.Add(new(PathData.Ellipse(c, 9.5f, 23).Transformed(rot), AccSlot.White));
                    r.HeadFront.Add(new(PathData.Ellipse(c + new Vector2(0, 2), 5f, 16).Transformed(rot), AccSlot.Pink, Alpha: 0.95f));
                }
                r.HeadFront.Add(new(new PathData().MoveTo(V(-62, 70)).CubicTo(V(-40, 34), V(40, 34), V(62, 70)), AccSlot.Main, Stroke: true, Width: 6f));
                break;

            case HeadAccessory.Bow:
            {
                var k = V(40, 50);
                r.HeadFront.Add(new(Lobe(k, Vector2.Normalize(new Vector2(-1, -0.25f)), 18, 11), AccSlot.Main));
                r.HeadFront.Add(new(Lobe(k, Vector2.Normalize(new Vector2(1, -0.55f)), 18, 11), AccSlot.Main));
                r.HeadFront.Add(new(PathData.Ellipse(k, 5, 5), AccSlot.Dark));
                break;
            }

            case HeadAccessory.Headphones:
                r.HeadFront.Add(new(new PathData().MoveTo(V(-76, 98)).CubicTo(V(-74, 14), V(74, 14), V(76, 98)), AccSlot.Dark, Stroke: true, Width: 7f));
                foreach (int side in new[] { -1, 1 })
                {
                    r.HeadFront.Add(new(PathData.Ellipse(V(side * 77, 104), 11, 18), AccSlot.Main));
                    r.HeadFront.Add(new(PathData.Ellipse(V(side * 77, 104), 5, 10), AccSlot.Dark));
                }
                break;

            case HeadAccessory.Antlers:
                foreach (int side in new[] { -1, 1 })
                {
                    var p = new PathData()
                        .MoveTo(V(side * 28, 52)).CubicTo(V(side * 34, 34), V(side * 46, 22), V(side * 52, 6))
                        .MoveTo(V(side * 37, 32)).LineTo(V(side * 24, 16))
                        .MoveTo(V(side * 46, 20)).LineTo(V(side * 64, 12));
                    r.HeadBack.Add(new(p, AccSlot.Brown, Stroke: true, Width: 6f));
                }
                break;
        }

        switch (a.Neck)
        {
            case NeckAccessory.CollarBell:
                r.Neck.Add(new(PathData.SmoothOpen(new[] { V(-40, 145), V(-20, 152), V(0, 154), V(20, 152), V(40, 145) }), AccSlot.Main, Stroke: true, Width: 7f));
                r.BellAnchor = V(0, 156);
                break;

            case NeckAccessory.BowTie:
            {
                var k = V(0, 157);
                r.Neck.Add(new(Lobe(k, new Vector2(-1, 0), 19, 10), AccSlot.Main));
                r.Neck.Add(new(Lobe(k, new Vector2(1, 0), 19, 10), AccSlot.Main));
                r.Neck.Add(new(PathData.Ellipse(k, 5, 5.5f), AccSlot.Dark));
                break;
            }

            case NeckAccessory.Scarf:
                r.Neck.Add(new(PathData.Capsule(V(22, 150), V(30, 196), 9, 8), AccSlot.Main));
                r.Neck.Add(new(PathData.Capsule(V(-44, 148), V(44, 148), 9, 9), AccSlot.Main));
                for (int i = -1; i <= 1; i++)
                    r.Neck.Add(new(new PathData().MoveTo(V(26 + i * 4, 190)).LineTo(V(27 + i * 4, 200)), AccSlot.Dark, Stroke: true, Width: 1.8f));
                r.Neck.Add(new(new PathData().MoveTo(V(-40, 146)).LineTo(V(40, 146)), AccSlot.Dark, Stroke: true, Width: 2.2f, Alpha: 0.6f));
                break;

            case NeckAccessory.Bandana:
                r.Neck.Add(new(CatShapes.RoundedPolygon(new[] { V(-44, 146), V(44, 146), V(0, 186) }, new[] { 4f, 4f, 6f }, bulge: 0.04f), AccSlot.Main));
                foreach (var d in new[] { V(-20, 154), V(4, 158), V(20, 152), V(-6, 170), V(8, 176) })
                    r.Neck.Add(new(PathData.Ellipse(d, 2.6f, 2.6f), AccSlot.White, Alpha: 0.9f));
                break;
        }

        // Head items are authored on a reference head (centre 128,98; radii 73×56) and neck items on a
        // reference collar line (y 146); map both onto this cat's head and neck.
        var headMap = Matrix3x2.CreateTranslation(-Cx, -98f) * Matrix3x2.CreateScale(s.HeadRx / 73f, s.HeadRy / 56f)
                      * Matrix3x2.CreateTranslation(s.HeadCenter);
        var neckMap = Matrix3x2.CreateTranslation(-Cx, -146f) * Matrix3x2.CreateScale(0.7f, 0.78f)
                      * Matrix3x2.CreateTranslation(Cx, s.HeadPivot.Y + 4f);
        Map(r.HeadFront, headMap);
        Map(r.HeadBack, headMap);
        Map(r.Neck, neckMap);
        if (r.BellAnchor is { } bell) r.BellAnchor = Vector2.Transform(bell, neckMap);

        float erx = s.EyeRx, ery = s.EyeRy;
        switch (a.Face)
        {
            case FaceAccessory.RoundGlasses:
                foreach (var e in new[] { s.EyeLeft, s.EyeRight })
                {
                    r.Face.Add(new(PathData.Ellipse(e, erx + 7, erx + 7), AccSlot.Lens, Alpha: 0.18f));
                    r.Face.Add(new(PathData.Ellipse(e, erx + 7, erx + 7), AccSlot.Black, Stroke: true, Width: 2.6f));
                }
                var bridge = (s.EyeLeft + s.EyeRight) / 2f + new Vector2(0, -7f);
                r.Face.Add(new(new PathData().MoveTo(s.EyeLeft + new Vector2(erx + 7, -2)).CubicTo(bridge + new Vector2(-8, 0), bridge + new Vector2(8, 0), s.EyeRight + new Vector2(-erx - 7, -2)),
                               AccSlot.Black, Stroke: true, Width: 2.6f));
                break;

            case FaceAccessory.Sunglasses:
                foreach (var e in new[] { s.EyeLeft, s.EyeRight })
                {
                    var lens = CatShapes.RoundedPolygon(new[] { e + new Vector2(-erx - 8, -ery + 2), e + new Vector2(erx + 8, -ery + 2), e + new Vector2(erx + 5, ery + 2), e + new Vector2(-erx - 5, ery + 2) },
                                                        new[] { 4f, 4f, 9f, 9f }, bulge: 0.05f);
                    r.Face.Add(new(lens, AccSlot.Black, Alpha: 0.95f));
                    r.Face.Add(new(new PathData().MoveTo(e + new Vector2(-erx * 0.6f, -ery * 0.3f)).LineTo(e + new Vector2(-erx * 0.1f, -ery * 0.6f)),
                                   AccSlot.White, Stroke: true, Width: 2f, Alpha: 0.7f));
                }
                r.Face.Add(new(new PathData().MoveTo(s.EyeLeft + new Vector2(erx + 6, -ery + 4)).LineTo(s.EyeRight + new Vector2(-erx - 6, -ery + 4)),
                               AccSlot.Black, Stroke: true, Width: 3f));
                break;

            case FaceAccessory.Monocle:
            {
                var e = s.EyeRight;
                r.Face.Add(new(PathData.Ellipse(e, erx + 7, erx + 7), AccSlot.Lens, Alpha: 0.15f));
                r.Face.Add(new(PathData.Ellipse(e, erx + 7, erx + 7), AccSlot.Gold, Stroke: true, Width: 2.6f));
                var start = e + new Vector2(erx * 0.5f, erx + 6);
                r.Face.Add(new(new PathData().MoveTo(start).CubicTo(start + new Vector2(4, 16), start + new Vector2(18, 18), start + new Vector2(22, 40)),
                               AccSlot.Gold, Stroke: true, Width: 1.4f));
                break;
            }
        }
        return r;
    }
}
