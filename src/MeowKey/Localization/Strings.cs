using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowKey.Localization;

/// <summary>One translation: a code ("en"), a display name, text direction and the strings.</summary>
internal sealed class LanguageFile
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Rtl { get; set; }
    public Dictionary<string, string> Strings { get; set; } = new();
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(LanguageFile))]
internal sealed partial class LanguageJsonContext : JsonSerializerContext;

/// <summary>
/// UI text. English is the default and the fallback for any missing key. Built-in languages are
/// embedded in the exe; more can be added without rebuilding by dropping a JSON file into a
/// "languages" folder next to the exe or in %AppData%\MeowKey\languages.
/// </summary>
internal static class Strings
{
    public const string DefaultLanguage = "en";

    private static readonly Dictionary<string, LanguageFile> Languages = Load();
    private static LanguageFile _current = Languages[DefaultLanguage];
    private static readonly LanguageFile English = Languages[DefaultLanguage];

    public static IEnumerable<LanguageFile> Available => Languages.Values.OrderBy(l => l.Code == DefaultLanguage ? "" : l.Name);

    public static bool Exists(string? code) => code is not null && Languages.ContainsKey(code);

    public static string Language
    {
        get => _current.Code;
        set => _current = value is not null && Languages.TryGetValue(value, out var l) ? l : English;
    }

    public static bool Rtl => _current.Rtl;

    public static string T(string key) =>
        _current.Strings.TryGetValue(key, out var v) ? v
        : English.Strings.TryGetValue(key, out var e) ? e
        : key;

    /// <summary>A catalog name (breed, coat, accessory) with a fallback when no translation exists.</summary>
    public static string T(string key, string fallback)
    {
        var v = T(key);
        return v == key ? fallback : v;
    }

    private static Dictionary<string, LanguageFile> Load()
    {
        var result = new Dictionary<string, LanguageFile>(StringComparer.OrdinalIgnoreCase);
        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = asm.GetManifestResourceStream(name);
            if (stream is not null && Parse(stream) is { } lang) result[lang.Code] = lang;
        }

        foreach (var dir in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "languages"),
            Path.Combine(Core.Settings.SettingsStore.DefaultDirectory, "languages"),
        })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
            {
                try
                {
                    using var stream = File.OpenRead(file);
                    if (Parse(stream) is { } lang)
                    {
                        // A file for a built-in language only overrides the keys it contains.
                        if (result.TryGetValue(lang.Code, out var existing))
                            foreach (var (k, v) in lang.Strings) existing.Strings[k] = v;
                        else
                            result[lang.Code] = lang;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        if (!result.ContainsKey(DefaultLanguage))
            result[DefaultLanguage] = new LanguageFile { Code = DefaultLanguage, Name = "English" };
        return result;
    }

    private static LanguageFile? Parse(Stream stream)
    {
        try
        {
            var lang = JsonSerializer.Deserialize(stream, LanguageJsonContext.Default.LanguageFile);
            if (lang is null || string.IsNullOrWhiteSpace(lang.Code)) return null;
            lang.Code = lang.Code.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(lang.Name)) lang.Name = lang.Code;
            return lang;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
