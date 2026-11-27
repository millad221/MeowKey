using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Imaging;

namespace MeowKey.Core.Tests;

public class PetPhotoTests
{
    private const int W = 240, H = 200;

    /// <summary>A crude "photo": a cat-shaped blob on a background, painted by a function of position.</summary>
    private static byte[] Photo(string background, Func<float, float, string> cat, float noise = 0.03f)
    {
        var px = new byte[W * H * 4];
        var bg = RgbaColor.FromHex(background);
        var rng = new MeowKey.Core.Numerics.Rng(3);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W * 2f - 1f, v = y / (float)H * 2f - 1f;
                bool inCat = u * u / 0.3f + (v - 0.05f) * (v - 0.05f) / 0.55f <= 1f;
                var c = inCat ? RgbaColor.FromHex(cat(u, v)) : bg;
                float k = 1f + noise * (rng.NextFloat() * 2f - 1f);
                int o = (y * W + x) * 4;
                px[o] = (byte)Math.Clamp(c.B * k * 255f, 0, 255);
                px[o + 1] = (byte)Math.Clamp(c.G * k * 255f, 0, 255);
                px[o + 2] = (byte)Math.Clamp(c.R * k * 255f, 0, 255);
                px[o + 3] = 255;
            }
        return px;
    }

    private static PetPhoto.Result Read(byte[] px) => PetPhoto.Analyze(px, W, H, W * 4, CatAppearance.Default);

    private static float Delta(RgbaColor a, string hex) => Vector3.Distance(PetPhoto.ToLab(a), PetPhoto.ToLab(RgbaColor.FromHex(hex)));

    [Fact]
    public void OrangeCat_OnAWall_IsASolidOrangeCat()
    {
        var r = Read(Photo("#5B7DA8", (_, _) => "#E8964A"));
        Assert.Equal(CoatKind.Solid, r.Look.Coat);
        Assert.True(Delta(r.Look.Fur, "#E8964A") < 14f, r.Look.Fur.ToHex());
    }

    [Fact]
    public void BlackCat_WithAWhiteChest_IsATuxedo()
    {
        var r = Read(Photo("#B9C7A0", (u, v) => MathF.Abs(u) < 0.25f && v > 0.1f && v < 0.6f ? "#F6F4F0" : "#1E1C1D"));
        Assert.Equal(CoatKind.Tuxedo, r.Look.Coat);
        Assert.True(CatRandomizer.Luminance(r.Look.Fur) < 0.2f);
    }

    [Fact]
    public void Stripes_OfOneColour_AreATabby()
    {
        var r = Read(Photo("#3E6B4F", (u, v) => ((int)MathF.Floor((u + v * 0.3f) * 9f) & 1) == 0 ? "#C7A276" : "#6B4E33"));
        Assert.Equal(CoatKind.Mackerel, r.Look.Coat);
        Assert.True(CatRandomizer.Luminance(r.Look.Fur) > CatRandomizer.Luminance(r.Look.PatternColor));
    }

    [Fact]
    public void OrangeBlackAndWhitePatches_AreACalico()
    {
        var r = Read(Photo("#7A8DA6", (u, v) => v > 0.25f ? "#F5F2EC" : u < 0 ? "#E4893C" : "#262223"));
        Assert.Equal(CoatKind.Calico, r.Look.Coat);
    }

    [Fact]
    public void AWhiteCat_StaysWhite()
    {
        var r = Read(Photo("#4C5A6E", (_, _) => "#F4F2EE"));
        Assert.Equal(CoatKind.Solid, r.Look.Coat);
        Assert.True(CatRandomizer.Luminance(r.Look.Fur) > 0.8f);
    }

    [Fact]
    public void GreenEyes_AreFound_AndTheShapeIsKept()
    {
        var basis = CatAppearance.Default with { HeadWidth = 1.15f, Head = HeadAccessory.Crown };
        var px = Photo("#8A8F99", (u, v) => v is > -0.42f and < -0.3f && MathF.Abs(MathF.Abs(u) - 0.18f) < 0.06f ? "#7DBE3C" : "#7E7B78", 0.01f);
        var r = PetPhoto.Analyze(px, W, H, W * 4, basis);
        Assert.True(r.EyesFound);
        Assert.True(PetPhoto.ToLab(r.Look.Iris).Y < -10f, r.Look.Iris.ToHex()); // green: negative a*
        Assert.Equal(1.15f, r.Look.HeadWidth);
        Assert.Equal(HeadAccessory.Crown, r.Look.Head);
    }

    [Fact]
    public void TinyOrBlankImages_DoNotThrow()
    {
        Assert.Equal(CatAppearance.Default, PetPhoto.Analyze(new byte[4 * 4 * 4], 4, 4, 16, CatAppearance.Default).Look);
        var flat = Photo("#808080", (_, _) => "#808080", 0f);
        Assert.NotNull(Read(flat).Look);
    }
}
