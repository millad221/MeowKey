using MeowKey.Core.Cat;

namespace MeowKey.Core.Desk;

/// <summary>Shape of the key caps: rounded squares, sharp squares, or round typewriter keys.</summary>
public enum KeyShape : byte { Classic, Square, Round }

/// <summary>Colours of the keyboard and mouse.</summary>
public sealed record DeskTheme
{
    public string Id { get; init; } = "charcoal";
    public RgbaColor KeyboardCase { get; init; }
    public RgbaColor Key { get; init; }
    public RgbaColor KeySide { get; init; }
    /// <summary>A couple of highlighted keys (Esc, Enter).</summary>
    public RgbaColor Accent { get; init; }
    public RgbaColor KeyGlow { get; init; }
    public RgbaColor MouseBody { get; init; }
    public RgbaColor Ink { get; init; }
    /// <summary>Animated rainbow key lighting.</summary>
    public bool Rgb { get; init; }

    public static DeskTheme Charcoal { get; } = new()
    {
        Id = "charcoal",
        KeyboardCase = RgbaColor.FromHex("#2B2C30"),
        Key = RgbaColor.FromHex("#F4F1EA"),
        KeySide = RgbaColor.FromHex("#C9C3B7"),
        Accent = RgbaColor.FromHex("#F2A65A"),
        KeyGlow = RgbaColor.FromHex("#FFC86B"),
        MouseBody = RgbaColor.FromHex("#F4F1EA"),
        Ink = RgbaColor.FromHex("#3A3A40"),
    };

    public static DeskTheme Cream { get; } = new()
    {
        Id = "cream",
        KeyboardCase = RgbaColor.FromHex("#E9E1D3"),
        Key = RgbaColor.FromHex("#FFFDF8"),
        KeySide = RgbaColor.FromHex("#D3C9B8"),
        Accent = RgbaColor.FromHex("#E98C7A"),
        KeyGlow = RgbaColor.FromHex("#FFC24D"),
        MouseBody = RgbaColor.FromHex("#FFFDF8"),
        Ink = RgbaColor.FromHex("#6B5E50"),
    };

    public static DeskTheme Midnight { get; } = new()
    {
        Id = "midnight",
        KeyboardCase = RgbaColor.FromHex("#1E2130"),
        Key = RgbaColor.FromHex("#3B4058"),
        KeySide = RgbaColor.FromHex("#262A3C"),
        Accent = RgbaColor.FromHex("#7FD6FF"),
        KeyGlow = RgbaColor.FromHex("#7FD6FF"),
        MouseBody = RgbaColor.FromHex("#3B4058"),
        Ink = RgbaColor.FromHex("#AEB6D8"),
    };

    public static DeskTheme Sakura { get; } = new()
    {
        Id = "sakura",
        KeyboardCase = RgbaColor.FromHex("#F6C9D5"),
        Key = RgbaColor.FromHex("#FFF6F8"),
        KeySide = RgbaColor.FromHex("#E3B1C0"),
        Accent = RgbaColor.FromHex("#9BCFA8"),
        KeyGlow = RgbaColor.FromHex("#FF7AA2"),
        MouseBody = RgbaColor.FromHex("#FFF6F8"),
        Ink = RgbaColor.FromHex("#8A5868"),
    };

    public static DeskTheme Mint { get; } = new()
    {
        Id = "mint",
        KeyboardCase = RgbaColor.FromHex("#8FCFB4"),
        Key = RgbaColor.FromHex("#F4FFF9"),
        KeySide = RgbaColor.FromHex("#76B69B"),
        Accent = RgbaColor.FromHex("#F7B98A"),
        KeyGlow = RgbaColor.FromHex("#FFD45C"),
        MouseBody = RgbaColor.FromHex("#F4FFF9"),
        Ink = RgbaColor.FromHex("#3E6A58"),
    };

    public static DeskTheme Gamer { get; } = Midnight with { Id = "gamer", KeyGlow = RgbaColor.FromHex("#FF4FD8"), Accent = RgbaColor.FromHex("#FF4FD8"), Rgb = true };

    public static IReadOnlyList<DeskTheme> Presets { get; } = [Charcoal, Cream, Midnight, Sakura, Mint, Gamer];

    public static DeskTheme ById(string? id) => Presets.FirstOrDefault(t => t.Id == id) ?? Charcoal;

    /// <summary>The keyboard the user put together: their own colour for every part.</summary>
    public static DeskTheme FromCustom(CustomKeyboard c)
    {
        static RgbaColor Parse(string? hex, RgbaColor fallback)
        {
            try { return hex is null ? fallback : RgbaColor.FromHex(hex); }
            catch (FormatException) { return fallback; }
        }
        var key = Parse(c.Keys, Charcoal.Key);
        return new DeskTheme
        {
            Id = "custom",
            KeyboardCase = Parse(c.Body, Charcoal.KeyboardCase),
            Key = key,
            KeySide = key.Darker(0.18f),
            Accent = Parse(c.Accent, Charcoal.Accent),
            KeyGlow = Parse(c.Glow, Charcoal.KeyGlow),
            MouseBody = Parse(c.Mouse, Charcoal.MouseBody),
            Ink = Parse(c.Letters, Charcoal.Ink),
            Rgb = c.Rainbow,
        };
    }
}

/// <summary>Colours of a keyboard the user designed, as #RRGGBB.</summary>
public sealed class CustomKeyboard
{
    public string Body { get; set; } = "#2B2C30";
    public string Keys { get; set; } = "#F4F1EA";
    public string Letters { get; set; } = "#3A3A40";
    public string Accent { get; set; } = "#F2A65A";
    public string Glow { get; set; } = "#FFC86B";
    public string Mouse { get; set; } = "#F4F1EA";
    public bool Rainbow { get; set; }
}
