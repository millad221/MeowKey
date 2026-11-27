namespace MeowKey.Core.Cat;

public sealed record Breed(string Id, string NameFa, string NameEn, CatAppearance Look);

/// <summary>Breed presets (shape + a typical coat) and localized names of coats and accessories.</summary>
public static class Breeds
{
    private static RgbaColor H(string hex) => RgbaColor.FromHex(hex);

    private static CatAppearance Base => CatAppearance.Default;

    public static IReadOnlyList<Breed> All { get; } =
    [
        new("domestic", "خانگی", "Domestic", Base),

        new("british", "بریتیش شورت‌هر", "British Shorthair", Base with
        {
            BreedId = "british", Coat = CoatKind.Solid,
            Fur = H("#8E9AAA"), PatternColor = H("#76818F"), Belly = H("#A9B3C0"), Iris = H("#E9A23B"),
            InnerEar = H("#D9A7A5"), Nose = H("#8E7F86"), Outline = H("#2F3440"),
            HeadWidth = 1.1f, HeadRoundness = 2.0f, CheekPuff = 1.9f, EarSize = 0.8f, EarSharpness = 0.8f, EyeSize = 1.1f, BodyWidth = 1.1f,
        }),

        new("siamese", "سیامی", "Siamese", Base with
        {
            BreedId = "siamese", Coat = CoatKind.Point,
            Fur = H("#F4E9D8"), PatternColor = H("#5B4233"), Belly = H("#FBF5EC"), Iris = H("#6FA8DC"),
            InnerEar = H("#C99A8E"), Nose = H("#5B4233"), Outline = H("#3A2A22"),
            HeadWidth = 0.92f, HeadRoundness = 2.3f, CheekPuff = 0.5f, EarSize = 1.25f, EarSharpness = 1.35f, EyeSize = 0.95f, BodyWidth = 0.93f, TailFluff = 0.8f,
        }),

        new("sphynx", "اسفینکس", "Sphynx", Base with
        {
            BreedId = "sphynx", Coat = CoatKind.Solid, Hairless = true,
            Fur = H("#EBC6B5"), PatternColor = H("#D7A592"), Belly = H("#F2D6C9"), Iris = H("#B7CF4E"),
            InnerEar = H("#E8A79A"), Nose = H("#D98C86"), Outline = H("#5A3A33"),
            HeadWidth = 0.95f, CheekPuff = 0.6f, EarSize = 1.4f, EarSharpness = 1.1f, EyeSize = 1.08f, TailFluff = 0.6f,
        }),

        new("scottish", "اسکاتیش فولد", "Scottish Fold", Base with
        {
            BreedId = "scottish", Coat = CoatKind.Mackerel,
            Fur = H("#B9B2AA"), PatternColor = H("#6E665F"), Belly = H("#EEEAE5"), Iris = H("#E3A341"),
            InnerEar = H("#E2B1A8"), Nose = H("#C98B86"), Outline = H("#3B3531"),
            HeadWidth = 1.05f, HeadRoundness = 2.0f, CheekPuff = 1.5f, EarFold = 1f, EyeSize = 1.15f,
        }),

        new("bengal", "بنگال", "Bengal", Base with
        {
            BreedId = "bengal", Coat = CoatKind.Spotted,
            Fur = H("#E9B45E"), PatternColor = H("#5A3A20"), Belly = H("#FFF0D6"), Iris = H("#8CC152"),
            InnerEar = H("#F0B49E"), Nose = H("#D9826E"), Outline = H("#40281A"),
            HeadWidth = 0.95f, CheekPuff = 0.8f, EarSize = 0.95f, BodyWidth = 0.97f,
        }),

        new("persian", "پرشین", "Persian", Base with
        {
            BreedId = "persian", Coat = CoatKind.Solid,
            Fur = H("#FBF7F1"), PatternColor = H("#E5DCCF"), Belly = H("#FFFFFF"), Iris = H("#E6923A"),
            InnerEar = H("#F6C1B8"), Nose = H("#F0A0A0"), Outline = H("#5B4A44"),
            HeadWidth = 1.12f, HeadRoundness = 2.0f, CheekPuff = 1.6f, EarSize = 0.72f, EarSharpness = 0.8f, EyeSize = 1.12f,
            MuzzleSize = 0.82f, NoseLift = 4f, FurLength = 1f, TailFluff = 1.6f, BodyWidth = 1.08f,
        }),

        new("mainecoon", "مین‌کون", "Maine Coon", Base with
        {
            BreedId = "mainecoon", Coat = CoatKind.Mackerel,
            Fur = H("#A47A54"), PatternColor = H("#4B3424"), Belly = H("#F4E9DC"), Iris = H("#D9B23C"),
            InnerEar = H("#E5AE9C"), Nose = H("#B9786A"), Outline = H("#33241A"),
            HeadWidth = 1.04f, EarSize = 1.2f, EarSharpness = 1.2f, EarTufts = 1f, FurLength = 0.8f, TailFluff = 1.7f, BodyWidth = 1.1f,
        }),

        new("ragdoll", "راگدال", "Ragdoll", Base with
        {
            BreedId = "ragdoll", Coat = CoatKind.Point,
            Fur = H("#F6F0E7"), PatternColor = H("#7A6252"), Belly = H("#FFFFFF"), Iris = H("#5D9BE0"),
            InnerEar = H("#D8A79C"), Nose = H("#B98880"), Outline = H("#3E322B"),
            HeadWidth = 1.05f, CheekPuff = 1.2f, FurLength = 0.8f, TailFluff = 1.5f, EyeSize = 1.08f,
        }),

        new("norwegian", "نروژی جنگلی", "Norwegian Forest", Base with
        {
            BreedId = "norwegian", Coat = CoatKind.Mackerel,
            Fur = H("#BDB8B0"), PatternColor = H("#55514C"), Belly = H("#FBFAF7"), Iris = H("#7FB35A"),
            InnerEar = H("#E2B3AA"), Nose = H("#C48E88"), Outline = H("#33302C"),
            EarSize = 1.1f, EarSharpness = 1.1f, EarTufts = 0.7f, FurLength = 0.9f, TailFluff = 1.7f, BodyWidth = 1.06f,
        }),

        new("angora", "آنگورا", "Turkish Angora", Base with
        {
            BreedId = "angora", Coat = CoatKind.Solid,
            Fur = H("#FFFFFF"), PatternColor = H("#ECE7E0"), Belly = H("#FFFFFF"), Iris = H("#5AA6E6"), IrisRight = H("#E7B23D"),
            InnerEar = H("#F7C2BB"), Nose = H("#F2A3A3"), Outline = H("#5E5550"),
            HeadWidth = 0.96f, EarSize = 1.12f, EarSharpness = 1.15f, FurLength = 0.7f, TailFluff = 1.5f, BodyWidth = 0.94f,
        }),

        new("manx", "مانکس", "Manx", Base with
        {
            BreedId = "manx", Coat = CoatKind.Tortie,
            Fur = H("#3A2E2A"), PatternColor = H("#D9883F"), Belly = H("#5A4A42"), Iris = H("#E39A36"),
            InnerEar = H("#C98F86"), Nose = H("#8A5A52"), Outline = H("#1F1714"),
            HeadRoundness = 2.0f, CheekPuff = 1.4f, TailLength = 0f, BodyWidth = 1.05f,
        }),
    ];

    public static Breed ById(string? id) => All.FirstOrDefault(b => b.Id == id) ?? All[0];

    public static IReadOnlyList<(CoatKind kind, string fa, string en)> Coats { get; } =
    [
        (CoatKind.Solid, "یکدست", "Solid"),
        (CoatKind.Mackerel, "ببری خط‌دار", "Mackerel tabby"),
        (CoatKind.Spotted, "ببری خال‌دار", "Spotted tabby"),
        (CoatKind.Tuxedo, "تاکسیدو", "Tuxedo"),
        (CoatKind.Calico, "سه‌رنگ", "Calico"),
        (CoatKind.Tortie, "لاک‌پشتی", "Tortoiseshell"),
        (CoatKind.Point, "پوینت (سیامی)", "Colorpoint"),
        (CoatKind.Bicolor, "دورنگ", "Bicolor"),
        (CoatKind.Van, "ون", "Van"),
        (CoatKind.Mitted, "جورابی", "Mitted"),
        (CoatKind.Shaded, "نقره‌ای سایه‌دار", "Silver shaded"),
        (CoatKind.Ticked, "تیکد", "Ticked"),
        (CoatKind.Cream, "کرم", "Cream"),
        (CoatKind.Smoke, "دودی", "Smoke"),
        (CoatKind.WhiteBelly, "شکم سفید", "White belly"),
    ];

    public static IReadOnlyList<(HeadAccessory id, string fa, string en)> HeadItems { get; } =
    [
        (HeadAccessory.None, "هیچ", "None"), (HeadAccessory.Beanie, "کلاه بافتنی", "Beanie"),
        (HeadAccessory.PartyHat, "کلاه تولد", "Party hat"), (HeadAccessory.Crown, "تاج", "Crown"),
        (HeadAccessory.BunnyEars, "گوش خرگوشی", "Bunny ears"), (HeadAccessory.Bow, "روبان", "Bow"),
        (HeadAccessory.Headphones, "هدفون", "Headphones"), (HeadAccessory.Antlers, "شاخ گوزن", "Antlers"),
    ];

    public static IReadOnlyList<(NeckAccessory id, string fa, string en)> NeckItems { get; } =
    [
        (NeckAccessory.None, "هیچ", "None"), (NeckAccessory.CollarBell, "قلاده با زنگوله", "Collar & bell"),
        (NeckAccessory.BowTie, "پاپیون", "Bow tie"), (NeckAccessory.Scarf, "شال‌گردن", "Scarf"),
        (NeckAccessory.Bandana, "دستمال‌گردن", "Bandana"),
    ];

    public static IReadOnlyList<(FaceAccessory id, string fa, string en)> FaceItems { get; } =
    [
        (FaceAccessory.None, "هیچ", "None"), (FaceAccessory.RoundGlasses, "عینک گرد", "Round glasses"),
        (FaceAccessory.Sunglasses, "عینک آفتابی", "Sunglasses"), (FaceAccessory.Monocle, "مونوکل", "Monocle"),
    ];
}
