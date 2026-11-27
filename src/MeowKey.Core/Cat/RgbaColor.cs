using System.Globalization;

namespace MeowKey.Core.Cat;

/// <summary>Straight (non-premultiplied) linear-ish sRGB color, components 0..1.</summary>
public readonly record struct RgbaColor(float R, float G, float B, float A = 1f)
{
    /// <summary>Parses "#RRGGBB", "RRGGBB", "#RRGGBBAA" or "RRGGBBAA".</summary>
    public static RgbaColor FromHex(string hex)
    {
        var s = hex.TrimStart('#');
        if (s.Length is not (6 or 8)) throw new FormatException($"Bad color '{hex}'");
        float C(int i) => int.Parse(s.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        return new RgbaColor(C(0), C(2), C(4), s.Length == 8 ? C(6) : 1f);
    }

    public string ToHex()
    {
        static int To8(float v) => Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
        var rgb = $"#{To8(R):X2}{To8(G):X2}{To8(B):X2}";
        return A >= 0.999f ? rgb : rgb + To8(A).ToString("X2");
    }

    public RgbaColor Mix(RgbaColor o, float t) =>
        new(R + (o.R - R) * t, G + (o.G - G) * t, B + (o.B - B) * t, A + (o.A - A) * t);

    public RgbaColor Darker(float amount) => new(R * (1 - amount), G * (1 - amount), B * (1 - amount), A);

    public RgbaColor WithAlpha(float a) => this with { A = a };
}
