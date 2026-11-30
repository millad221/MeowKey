using System.Text.Json;
using MeowKey.Core.Care;
using System.Text.Json.Serialization;

namespace MeowKey.Core.Settings;

/// <summary>All user preferences, persisted as JSON in %AppData%\MeowKey\settings.json.</summary>
public sealed class AppSettings
{
    public const float MinScale = 0.5f, MaxScale = 2f;
    public const float MinOpacity = 0.3f;

    public int Version { get; set; } = 1;
    /// <summary>Language code of a built-in or added translation ("en" by default).</summary>
    public string Language { get; set; } = "en";
    public float Scale { get; set; } = 0.85f;
    public float Opacity { get; set; } = 1f;
    public bool TopMost { get; set; } = true;
    public bool Hidden { get; set; }
    public bool GreenScreen { get; set; }
    public string GreenColor { get; set; } = "#00B140";
    public bool LeftHanded { get; set; }
    /// <summary>Resource meter (fps / CPU / RAM) above the cat.</summary>
    public bool ShowPerf { get; set; }
    public bool Sounds { get; set; } = true;
    public float Volume { get; set; } = 0.6f;
    /// <summary>Seconds without input before getting sleepy; 0 = never.</summary>
    public float SleepyDelay { get; set; } = 30f;
    /// <summary>Seconds without input before sleeping; 0 = never.</summary>
    public float AsleepDelay { get; set; } = 120f;
    public bool Locked { get; set; }
    public bool Privacy { get; set; }
    /// <summary>Covers its eyes (and stops showing keys) while you type into a password box.</summary>
    public bool PasswordShy { get; set; } = true;
    public string HotkeyLock { get; set; } = "Ctrl+Alt+L";
    public string HotkeyPrivacy { get; set; } = "Ctrl+Alt+P";
    public string HotkeyToggle { get; set; } = "Ctrl+Alt+H";
    public bool Autostart { get; set; }
    public bool RunAsAdmin { get; set; }
    public int? PosX { get; set; }
    public int? PosY { get; set; }
    /// <summary>Breed preset id or saved custom cat name.</summary>
    public string CatId { get; set; } = "domestic";
    public string DeskTheme { get; set; } = "charcoal";
    /// <summary>The colours of the "custom" desk theme.</summary>
    public Desk.CustomKeyboard Keyboard { get; set; } = new();
    /// <summary>classic, square or round key caps.</summary>
    public string KeyShape { get; set; } = "classic";
    /// <summary>Print letters on the mini keyboard's keys.</summary>
    public bool KeyLabels { get; set; }
    /// <summary>Pop each pressed key's letter up out of the keyboard.</summary>
    public bool KeyPops { get; set; } = true;
    /// <summary>The cat leaves its desk and roams the screen: window tops and the taskbar.</summary>
    public bool Roam { get; set; }
    /// <summary>While roaming, the cat chases the mouse pointer.</summary>
    public bool RoamFollow { get; set; } = true;
    /// <summary>The cat gets hungry, thirsty, needs its litter box and wants to be petted.</summary>
    public bool Needs { get; set; } = true;
    /// <summary>How quickly needs come back (1 = normal).</summary>
    public float NeedsPace { get; set; } = 1f;
    /// <summary>Bowls and the litter box on the screen.</summary>
    public List<CareItem> Items { get; set; } = new();
    /// <summary>Food, water, litter and love, 0..1 (kept between runs).</summary>
    public float[] NeedLevels { get; set; } = new float[CatNeeds.Count];
    /// <summary>The cat's name (used when teaching it to recognise its name).</summary>
    public string PetName { get; set; } = "";
    /// <summary>Listen through the microphone: its name being called, sudden bangs.</summary>
    public bool Microphone { get; set; }
    /// <summary>Watch the camera for hand gestures: a wave, petting strokes, lifting, a sudden movement.</summary>
    public bool Camera { get; set; }
    /// <summary>Sudden noises and movements can frighten the cat.</summary>
    public bool Fear { get; set; } = true;
    /// <summary>How easily it is frightened (1 = normal).</summary>
    public float Timidity { get; set; } = 1f;
    /// <summary>Look for a new version on GitHub once a day.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Unix time of the last update check.</summary>
    public long LastUpdateCheck { get; set; }

    /// <summary>Clamps every value into its valid range.</summary>
    /// <summary>The desk theme to draw: a preset, or the keyboard the user designed.</summary>
    public Desk.DeskTheme CurrentDeskTheme() =>
        DeskTheme == "custom" ? Desk.DeskTheme.FromCustom(Keyboard) : Desk.DeskTheme.ById(DeskTheme);

    public Desk.KeyShape CurrentKeyShape() => KeyShape switch
    {
        "square" => Desk.KeyShape.Square, "round" => Desk.KeyShape.Round, _ => Desk.KeyShape.Classic,
    };

    public void Sanitize()
    {
        Language = string.IsNullOrWhiteSpace(Language) ? "en" : Language.Trim().ToLowerInvariant();
        Scale = float.IsFinite(Scale) ? Math.Clamp(Scale, MinScale, MaxScale) : 0.85f;
        Opacity = float.IsFinite(Opacity) ? Math.Clamp(Opacity, MinOpacity, 1f) : 1f;
        Volume = float.IsFinite(Volume) ? Math.Clamp(Volume, 0f, 1f) : 0.6f;
        SleepyDelay = float.IsFinite(SleepyDelay) ? Math.Clamp(SleepyDelay, 0f, 3600f) : 30f;
        AsleepDelay = float.IsFinite(AsleepDelay) ? Math.Clamp(AsleepDelay, 0f, 7200f) : 120f;
        if (!Hotkey.TryParse(HotkeyLock, out _)) HotkeyLock = "Ctrl+Alt+L";
        if (!Hotkey.TryParse(HotkeyPrivacy, out _)) HotkeyPrivacy = "Ctrl+Alt+P";
        if (!Hotkey.TryParse(HotkeyToggle, out _)) HotkeyToggle = "Ctrl+Alt+H";
        if (string.IsNullOrWhiteSpace(CatId)) CatId = "domestic";
        if (string.IsNullOrWhiteSpace(DeskTheme)) DeskTheme = "charcoal";
        Keyboard ??= new();
        if (KeyShape is not ("classic" or "square" or "round")) KeyShape = "classic";
        if (string.IsNullOrWhiteSpace(GreenColor)) GreenColor = "#00B140";
        PetName = (PetName ?? "").Trim();
        if (PetName.Length > 24) PetName = PetName[..24];
        Timidity = float.IsFinite(Timidity) ? Math.Clamp(Timidity, 0.2f, 2.5f) : 1f;
        NeedsPace = float.IsFinite(NeedsPace) ? Math.Clamp(NeedsPace, 0.25f, 8f) : 1f;
        Items ??= new();
        Items.RemoveAll(i => i is null || !float.IsFinite(i.X) || !float.IsFinite(i.Y));
        foreach (var i in Items) i.Level = float.IsFinite(i.Level) ? Math.Clamp(i.Level, 0f, 1f) : 1f;
        if (NeedLevels is not { Length: CatNeeds.Count })
        {
            var grown = new float[CatNeeds.Count];
            if (NeedLevels is not null) Array.Copy(NeedLevels, grown, Math.Min(NeedLevels.Length, grown.Length));
            NeedLevels = grown;
        }
        for (int k = 0; k < CatNeeds.Count; k++) NeedLevels[k] = float.IsFinite(NeedLevels[k]) ? Math.Clamp(NeedLevels[k], 0f, 1f) : 0f;
    }

    public AppSettings Clone()
    {
        var c = (AppSettings)MemberwiseClone();
        c.Items = Items.Select(i => new CareItem { Kind = i.Kind, X = i.X, Y = i.Y, Level = i.Level }).ToList();
        c.NeedLevels = (float[])NeedLevels.Clone();
        return c;
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>Loads/saves settings safely: atomic writes, corrupt files backed up, defaults on error.</summary>
public static class SettingsStore
{
    /// <summary>Where settings, stats and saved cats live (can be pointed elsewhere with --data).</summary>
    public static string DefaultDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeowKey");

    public static AppSettings Load(string path)
    {
        AppSettings? s = null;
        try
        {
            if (File.Exists(path))
                s = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { File.Copy(path, path + ".bak", overwrite: true); } catch (IOException) { }
            s = null;
        }
        s ??= new AppSettings();
        s.Sanitize();
        return s;
    }

    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings));
        File.Move(tmp, path, overwrite: true);
    }
}
