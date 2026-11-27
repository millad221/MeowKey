using MeowKey.Core.Numerics;

namespace MeowKey.Core.Cat;

/// <summary>Random but believable cats: colors are chosen to match the coat genetics loosely.</summary>
public static class CatRandomizer
{
    private static RgbaColor H(string hex) => RgbaColor.FromHex(hex);

    private static readonly RgbaColor[] Solids =
        [H("#F4A95E"), H("#2E2A2B"), H("#8E9AAA"), H("#FBF7F1"), H("#F3D9B1"), H("#6B4636"), H("#B8A9B5"), H("#A0643C"), H("#5E5A5C")];
    private static readonly (RgbaColor b, RgbaColor p)[] Tabbies =
        [(H("#F4A95E"), H("#C46A2A")), (H("#B08A5E"), H("#4B3424")), (H("#C9C6C0"), H("#4F4B47")), (H("#9AA5B1"), H("#5B6673")), (H("#F2D6AE"), H("#D4A675"))];
    private static readonly RgbaColor[] PointBases = [H("#F4E9D8"), H("#F6F0E7"), H("#FFF7EE")];
    private static readonly RgbaColor[] Points = [H("#5B4233"), H("#6E7B8C"), H("#8A5A44"), H("#A898A6"), H("#D98A4A")];
    private static readonly RgbaColor[] Eyes = [H("#86C25F"), H("#E3B23C"), H("#E3913A"), H("#6FA8DC"), H("#B5A642"), H("#6CC7B8")];
    private static readonly RgbaColor[] Skins = [H("#EBC6B5"), H("#D9B3A6"), H("#C7A9A3"), H("#8F7E7C")];
    private static readonly RgbaColor WhiteFur = H("#FFFDF8");

    private static T Pick<T>(Rng r, IReadOnlyList<T> items) => items[(int)(r.NextUInt() % (uint)items.Count)];

    public static float Luminance(RgbaColor c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    public static CatAppearance Create(Rng r)
    {
        var breed = Pick(r, Breeds.All);
        var look = breed.Look;
        CoatKind coat = look.Hairless
            ? Pick(r, new[] { CoatKind.Solid, CoatKind.Point, CoatKind.Bicolor, CoatKind.Tortie })
            : Pick(r, Breeds.Coats).kind;

        RgbaColor fur = Pick(r, Solids), pattern = fur.Darker(0.3f), secondary = H("#2E2A2B"), white = WhiteFur;
        RgbaColor iris = Pick(r, Eyes);
        RgbaColor? irisRight = null;

        switch (coat)
        {
            case CoatKind.Mackerel or CoatKind.Spotted or CoatKind.Ticked:
                (fur, pattern) = Pick(r, Tabbies);
                break;
            case CoatKind.Cream:
                fur = H("#F5DDB5"); pattern = H("#E0B988");
                break;
            case CoatKind.Point:
                fur = Pick(r, PointBases); pattern = Pick(r, Points);
                iris = r.Chance(0.5f) ? H("#6FA8DC") : H("#5D9BE0");
                break;
            case CoatKind.Calico:
                bool dilute = r.Chance(0.3f);
                fur = dilute ? H("#F3D2A8") : H("#F0994A");
                secondary = dilute ? H("#8E9AAA") : H("#2E2A2B");
                break;
            case CoatKind.Tortie:
                fur = r.Chance(0.7f) ? H("#2E2A2B") : H("#7C8592");
                pattern = r.Chance(0.7f) ? H("#D9883F") : H("#EFC79A");
                break;
            case CoatKind.Tuxedo:
                fur = r.Chance(0.75f) ? H("#2A2627") : H("#6E6A6C");
                break;
            case CoatKind.Van:
                fur = Pick(r, new[] { H("#F0994A"), H("#2E2A2B"), H("#F3D2A8"), H("#8E9AAA") });
                break;
            case CoatKind.Shaded:
                fur = H("#EDEBE7"); pattern = H("#8F8C88"); iris = H("#7FC06A");
                break;
            case CoatKind.Smoke:
                fur = H("#3C3A3E"); pattern = H("#D5D2CF");
                break;
        }

        if (look.Hairless && coat != CoatKind.Point) fur = Pick(r, Skins);
        if (Luminance(fur) > 0.85f && r.Chance(0.25f)) irisRight = Pick(r, Eyes); // odd-eyed white cats

        bool dark = Luminance(fur) < 0.25f;
        var belly = coat == CoatKind.Point ? fur.Mix(white, 0.5f) : fur.Mix(white, dark ? 0.25f : 0.6f);

        var accColors = new[] { H("#E8505B"), H("#4F86F7"), H("#43B581"), H("#F7B731"), H("#A55EEA"), H("#FF7AA2") };

        return look with
        {
            Coat = coat,
            Fur = fur,
            PatternColor = pattern,
            Secondary = secondary,
            White = white,
            Belly = belly,
            Iris = iris,
            IrisRight = irisRight,
            Outline = dark ? H("#141011") : look.Outline,
            Nose = dark ? H("#4A3A3A") : look.Nose,
            PatternSeed = (int)(r.NextUInt() % 100000),
            Head = r.Chance(0.35f) ? (HeadAccessory)(1 + r.NextUInt() % 7) : HeadAccessory.None,
            Neck = r.Chance(0.35f) ? (NeckAccessory)(1 + r.NextUInt() % 4) : NeckAccessory.None,
            Face = r.Chance(0.2f) ? (FaceAccessory)(1 + r.NextUInt() % 3) : FaceAccessory.None,
            AccessoryColor = Pick(r, accColors),
        };
    }
}
