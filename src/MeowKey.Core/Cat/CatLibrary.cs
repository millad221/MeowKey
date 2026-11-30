using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowKey.Core.Cat;

public sealed record CatEntry(string Id, string NameFa, string NameEn, bool IsPreset, CatAppearance Look);

/// <summary>
/// Breed presets plus the user's saved cats (one JSON file each in %AppData%\MeowKey\cats,
/// shareable). Saved ids are "my:&lt;file name&gt;".
/// </summary>
public sealed class CatLibrary
{
    public const string SavedPrefix = "my:";
    private readonly string _dir;

    public CatLibrary(string dir) => _dir = dir;

    public IReadOnlyList<CatEntry> List()
    {
        var list = Breeds.All.Select(b => new CatEntry(b.Id, b.NameFa, b.NameEn, true, b.Look)).ToList();
        if (!Directory.Exists(_dir)) return list;
        var saved = new List<CatEntry>();
        foreach (var f in Directory.EnumerateFiles(_dir, "*.json"))
        {
            var file = Read(f);
            if (file is null) continue;
            string id = SavedPrefix + Path.GetFileNameWithoutExtension(f);
            saved.Add(new CatEntry(id, file.Name, file.Name, false, file.ToAppearance()));
        }
        list.AddRange(saved.OrderBy(e => e.NameEn, StringComparer.CurrentCultureIgnoreCase));
        return list;
    }

    public CatAppearance Resolve(string? id)
    {
        if (id is not null && id.StartsWith(SavedPrefix, StringComparison.Ordinal))
        {
            var f = Read(Path.Combine(_dir, id[SavedPrefix.Length..] + ".json"));
            if (f is not null) return f.ToAppearance();
        }
        return Breeds.ById(id).Look;
    }

    /// <summary>Saves (or overwrites) a cat under a display name; returns its id.</summary>
    public string Save(string name, CatAppearance look)
    {
        name = string.IsNullOrWhiteSpace(name) ? "cat" : name.Trim();
        Directory.CreateDirectory(_dir);
        string file = FileName(name);
        var path = Path.Combine(_dir, file + ".json");
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(CatFile.From(name, look), CatJsonContext.Default.CatFile));
        File.Move(tmp, path, overwrite: true);
        return SavedPrefix + file;
    }

    public bool Delete(string id)
    {
        if (!id.StartsWith(SavedPrefix, StringComparison.Ordinal)) return false;
        var path = Path.Combine(_dir, id[SavedPrefix.Length..] + ".json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Characters no file name may contain on Windows, macOS or Linux (the same everywhere, so saved cats move between them).</summary>
    private const string Forbidden = "<>:\"/\\|?*";

    /// <summary>Safe file name that keeps letters of any script (Persian names stay readable).</summary>
    internal static string FileName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name)
            sb.Append(Forbidden.Contains(c) || char.IsControl(c) ? '_' : c);
        var s = sb.ToString().Trim().TrimEnd('.');
        if (s.Length > 60) s = s[..60];
        return s.Length == 0 ? "cat" : s;
    }

    private static CatFile? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), CatJsonContext.Default.CatFile) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }
}

internal sealed class PhotoMarkFile
{
    public MarkPart Part { get; set; }
    public string Color { get; set; } = "";
    public List<float[]> Loops { get; set; } = new();
}

/// <summary>On-disk form of a cat (colors as hex strings, enums as names).</summary>
internal sealed class CatFile
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "";
    public string Breed { get; set; } = "domestic";
    public CoatKind Coat { get; set; }
    public Dictionary<string, string> Colors { get; set; } = new();
    public Dictionary<string, float> Shape { get; set; } = new();
    public bool Hairless { get; set; }
    public int PatternSeed { get; set; } = 1;
    public HeadAccessory Head { get; set; }
    public NeckAccessory Neck { get; set; }
    public FaceAccessory Face { get; set; }
    /// <summary>Markings traced from a photo; each loop is a flat list of x, y pairs.</summary>
    public List<PhotoMarkFile>? Marks { get; set; }

    public static CatFile From(string name, CatAppearance a) => new()
    {
        Marks = a.PhotoMarks?.Select(p => new PhotoMarkFile
        {
            Part = p.Part, Color = p.Color.ToHex(),
            Loops = p.Loops.Select(l => l.SelectMany(v => new[] { MathF.Round(v.X, 4), MathF.Round(v.Y, 4) }).ToArray()).ToList(),
        }).ToList(),
        Name = name,
        Breed = a.BreedId,
        Coat = a.Coat,
        Hairless = a.Hairless,
        PatternSeed = a.PatternSeed,
        Head = a.Head,
        Neck = a.Neck,
        Face = a.Face,
        Colors = new()
        {
            ["fur"] = a.Fur.ToHex(), ["pattern"] = a.PatternColor.ToHex(), ["secondary"] = a.Secondary.ToHex(),
            ["white"] = a.White.ToHex(), ["belly"] = a.Belly.ToHex(), ["innerEar"] = a.InnerEar.ToHex(),
            ["nose"] = a.Nose.ToHex(), ["iris"] = a.Iris.ToHex(), ["irisRight"] = a.IrisRight?.ToHex() ?? "",
            ["pupil"] = a.Pupil.ToHex(), ["outline"] = a.Outline.ToHex(), ["pawPad"] = a.PawPad.ToHex(),
            ["blush"] = a.Blush.ToHex(), ["accessory"] = a.AccessoryColor.ToHex(),
        },
        Shape = new()
        {
            ["headWidth"] = a.HeadWidth, ["headRoundness"] = a.HeadRoundness, ["cheekPuff"] = a.CheekPuff,
            ["earSize"] = a.EarSize, ["earSharpness"] = a.EarSharpness, ["earFold"] = a.EarFold, ["earTufts"] = a.EarTufts,
            ["eyeSize"] = a.EyeSize, ["muzzleSize"] = a.MuzzleSize, ["noseLift"] = a.NoseLift, ["bodyWidth"] = a.BodyWidth,
            ["furLength"] = a.FurLength, ["tailFluff"] = a.TailFluff, ["tailLength"] = a.TailLength,
        },
    };

    public CatAppearance ToAppearance()
    {
        var d = Breeds.ById(Breed).Look;
        RgbaColor C(string k, RgbaColor fallback) =>
            Colors.TryGetValue(k, out var h) && !string.IsNullOrEmpty(h) ? RgbaColor.FromHex(h) : fallback;
        float S(string k, float fallback, float min, float max) =>
            Shape.TryGetValue(k, out var v) && float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

        return d with
        {
            BreedId = Breed,
            Coat = Enum.IsDefined(Coat) ? Coat : d.Coat,
            Hairless = Hairless,
            PatternSeed = PatternSeed,
            Head = Enum.IsDefined(Head) ? Head : HeadAccessory.None,
            Neck = Enum.IsDefined(Neck) ? Neck : NeckAccessory.None,
            Face = Enum.IsDefined(Face) ? Face : FaceAccessory.None,
            Fur = C("fur", d.Fur), PatternColor = C("pattern", d.PatternColor), Secondary = C("secondary", d.Secondary),
            White = C("white", d.White), Belly = C("belly", d.Belly), InnerEar = C("innerEar", d.InnerEar),
            Nose = C("nose", d.Nose), Iris = C("iris", d.Iris),
            IrisRight = Colors.TryGetValue("irisRight", out var ir) && !string.IsNullOrEmpty(ir) ? RgbaColor.FromHex(ir) : null,
            Pupil = C("pupil", d.Pupil), Outline = C("outline", d.Outline), PawPad = C("pawPad", d.PawPad),
            Blush = C("blush", d.Blush), AccessoryColor = C("accessory", d.AccessoryColor),
            HeadWidth = S("headWidth", d.HeadWidth, 0.8f, 1.25f), HeadRoundness = S("headRoundness", d.HeadRoundness, 1.8f, 3f),
            CheekPuff = S("cheekPuff", d.CheekPuff, 0f, 2.5f), EarSize = S("earSize", d.EarSize, 0.6f, 1.5f),
            EarSharpness = S("earSharpness", d.EarSharpness, 0.6f, 1.6f), EarFold = S("earFold", d.EarFold, 0f, 1f),
            EarTufts = S("earTufts", d.EarTufts, 0f, 1f), EyeSize = S("eyeSize", d.EyeSize, 0.8f, 1.3f),
            MuzzleSize = S("muzzleSize", d.MuzzleSize, 0.7f, 1.3f), NoseLift = S("noseLift", d.NoseLift, 0f, 8f),
            BodyWidth = S("bodyWidth", d.BodyWidth, 0.85f, 1.2f), FurLength = S("furLength", d.FurLength, 0f, 1f),
            TailFluff = S("tailFluff", d.TailFluff, 0.5f, 1.8f), TailLength = S("tailLength", d.TailLength, 0f, 1f),
            PhotoMarks = Marks?.Where(m => m.Loops is { Count: > 0 } && Enum.IsDefined(m.Part)).Select(m => new PhotoMark(
                m.Part, RgbaColor.FromHex(string.IsNullOrEmpty(m.Color) ? "#000000" : m.Color),
                m.Loops.Where(l => l is { Length: >= 6 }).Select(l =>
                {
                    var pts = new System.Numerics.Vector2[l.Length / 2];
                    for (int i = 0; i < pts.Length; i++)
                        pts[i] = new System.Numerics.Vector2(Math.Clamp(l[2 * i], -2f, 2f), Math.Clamp(l[2 * i + 1], -2f, 2f));
                    return pts;
                }).ToArray())).ToList(),
        };
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(CatFile))]
[JsonSerializable(typeof(PhotoMarkFile))]
internal sealed partial class CatJsonContext : JsonSerializerContext;
