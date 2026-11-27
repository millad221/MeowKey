namespace MeowKey.Core.Cat;

public enum CoatKind : byte
{
    Solid, Mackerel, Spotted, Tuxedo, Calico, Tortie, Point, Bicolor, Van, Mitted, Shaded, Ticked, Cream, Smoke, WhiteBelly,
}

public enum MarkPart : byte { Head, Body }

/// <summary>
/// A marking traced from a photo of the user's own cat: closed loops in part-relative units
/// (-1..1 across the head or the torso), filled together so holes stay holes.
/// </summary>
public sealed record PhotoMark(MarkPart Part, RgbaColor Color, System.Numerics.Vector2[][] Loops);

public enum HeadAccessory : byte { None, Beanie, PartyHat, Crown, BunnyEars, Bow, Headphones, Antlers }
public enum NeckAccessory : byte { None, CollarBell, BowTie, Scarf, Bandana }
public enum FaceAccessory : byte { None, RoundGlasses, Sunglasses, Monocle }

/// <summary>
/// Everything that makes one cat look different from another: body shape (breed), coat pattern
/// and colors, eyes and accessories.
/// </summary>
public sealed record CatAppearance
{
    public string BreedId { get; init; } = "domestic";

    // ---- Coat -------------------------------------------------------------------------
    public CoatKind Coat { get; init; } = CoatKind.WhiteBelly;
    public RgbaColor Fur { get; init; }
    /// <summary>Stripes, spots, points, patches.</summary>
    public RgbaColor PatternColor { get; init; }
    /// <summary>Second patch color (calico, tortie).</summary>
    public RgbaColor Secondary { get; init; }
    /// <summary>White areas (bib, socks, blaze).</summary>
    public RgbaColor White { get; init; }
    /// <summary>Muzzle and chest.</summary>
    public RgbaColor Belly { get; init; }
    public int PatternSeed { get; init; } = 1;

    // ---- Face -------------------------------------------------------------------------
    public RgbaColor InnerEar { get; init; }
    public RgbaColor Nose { get; init; }
    public RgbaColor Iris { get; init; }
    /// <summary>Different right eye (odd-eyed cats); null = same as <see cref="Iris"/>.</summary>
    public RgbaColor? IrisRight { get; init; }
    public RgbaColor Pupil { get; init; }
    public RgbaColor Outline { get; init; }
    public RgbaColor PawPad { get; init; }
    public RgbaColor Blush { get; init; }

    // ---- Shape (1 = default proportions) ------------------------------------------------
    public float HeadWidth { get; init; } = 1f;
    /// <summary>Superellipse exponent of the head: 2 = ellipse, higher = squarer.</summary>
    public float HeadRoundness { get; init; } = 2.0f;
    public float CheekPuff { get; init; } = 1f;
    public float EarSize { get; init; } = 1f;
    /// <summary>Higher = pointier ear tips.</summary>
    public float EarSharpness { get; init; } = 1f;
    /// <summary>0..1: folded ears (Scottish Fold).</summary>
    public float EarFold { get; init; }
    /// <summary>0..1: lynx tips on the ears.</summary>
    public float EarTufts { get; init; }
    public float EyeSize { get; init; } = 1f;
    public float MuzzleSize { get; init; } = 1f;
    /// <summary>Raises the nose (flat-faced breeds), design units.</summary>
    public float NoseLift { get; init; }
    public float BodyWidth { get; init; } = 1f;
    /// <summary>0..1: long fur tufts on cheeks, body and a chest ruff.</summary>
    public float FurLength { get; init; }
    public bool Hairless { get; init; }
    public float TailFluff { get; init; } = 1f;
    /// <summary>0 = no tail (Manx) .. 1 = full tail.</summary>
    public float TailLength { get; init; } = 1f;

    // ---- Accessories ---------------------------------------------------------------------
    public HeadAccessory Head { get; init; }
    public NeckAccessory Neck { get; init; }
    public FaceAccessory Face { get; init; }
    public RgbaColor AccessoryColor { get; init; } = RgbaColor.FromHex("#E8505B");

    // ---- From a photo ----------------------------------------------------------------------
    /// <summary>The real cat's own markings, traced from its photo; they replace the coat's generic head and chest marks.</summary>
    public IReadOnlyList<PhotoMark>? PhotoMarks { get; init; }

    public RgbaColor IrisRightOrLeft => IrisRight ?? Iris;

    public static CatAppearance Default { get; } = new()
    {
        Fur = RgbaColor.FromHex("#F4A95E"),
        PatternColor = RgbaColor.FromHex("#D27A36"),
        Secondary = RgbaColor.FromHex("#3B302B"),
        White = RgbaColor.FromHex("#FFF8EE"),
        Belly = RgbaColor.FromHex("#FFF3E2"),
        InnerEar = RgbaColor.FromHex("#F9B9AA"),
        Nose = RgbaColor.FromHex("#EE8A86"),
        Iris = RgbaColor.FromHex("#86C25F"),
        Pupil = RgbaColor.FromHex("#2A1B16"),
        Outline = RgbaColor.FromHex("#4B2E22"),
        PawPad = RgbaColor.FromHex("#F4A3A3"),
        Blush = RgbaColor.FromHex("#FF9C8C"),
    };
}
