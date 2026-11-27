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

public class PhotoMarkTests
{
    [Fact]
    public void Trace_ARing_GivesAnOuterLoopAndAHole_WoundOppositeWays()
    {
        const int n = 20;
        bool Ring(int x, int y) { float dx = x - 9.5f, dy = y - 9.5f, d = MathF.Sqrt(dx * dx + dy * dy); return d < 8f && d > 4f; }
        var loops = MeowKey.Core.Imaging.Contours.Trace(Ring, n, n, 0f);
        Assert.Equal(2, loops.Count);
        var areas = loops.Select(l => MeowKey.Core.Imaging.Contours.Area(l)).OrderBy(a => a).ToArray();
        Assert.True(areas[0] < 0 && areas[1] > 0);
        Assert.True(MathF.Abs(areas[1]) > MathF.Abs(areas[0]));
    }

    [Fact]
    public void FaceMarkings_AreTraced_WhereTheyAreInThePhoto()
    {
        const int W = 200, H = 200;
        var px = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // Grey background, an orange cat, and a white blaze on the left half of its face only.
                bool cat = (x - 100) * (x - 100) / 70f / 70f + (y - 110) * (y - 110) / 85f / 85f <= 1f;
                bool blaze = cat && y > 40 && y < 110 && x > 45 && x < 85;
                var c = !cat ? MeowKey.Core.Cat.RgbaColor.FromHex("#6A7686") : blaze ? MeowKey.Core.Cat.RgbaColor.FromHex("#F8F6F2") : MeowKey.Core.Cat.RgbaColor.FromHex("#E08A40");
                int o = (y * W + x) * 4;
                px[o] = (byte)(c.B * 255); px[o + 1] = (byte)(c.G * 255); px[o + 2] = (byte)(c.R * 255); px[o + 3] = 255;
            }
        var face = new MeowKey.Core.Desk.RectF(0.2f, 0.15f, 0.6f, 0.45f);
        var r = MeowKey.Core.Imaging.PetPhoto.Analyze(px, W, H, W * 4, MeowKey.Core.Cat.CatAppearance.Default, face, null);
        var marks = r.Look.PhotoMarks;
        Assert.NotNull(marks);
        var head = Assert.Single(marks!, m => m.Part == MeowKey.Core.Cat.MarkPart.Head);
        Assert.True(MeowKey.Core.Cat.CatRandomizer.Luminance(head.Color) > 0.85f);
        // The blaze sits on the screen-left side of the face.
        var all = head.Loops.SelectMany(l => l).ToArray();
        Assert.True(all.Average(p => p.X) < -0.2f);
    }

    [Fact]
    public void PhotoMarks_SurviveSaveAndLoad()
    {
        var dir = Path.Combine(Path.GetTempPath(), "meowkey-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new MeowKey.Core.Cat.CatLibrary(dir);
            var mark = new MeowKey.Core.Cat.PhotoMark(MeowKey.Core.Cat.MarkPart.Head, MeowKey.Core.Cat.RgbaColor.FromHex("#FFFFFF"),
                [[new(-0.5f, -0.2f), new(-0.1f, -0.2f), new(-0.3f, 0.3f)]]);
            var id = lib.Save("Pishi", MeowKey.Core.Cat.CatAppearance.Default with { PhotoMarks = [mark] });
            var back = lib.Resolve(id).PhotoMarks;
            Assert.NotNull(back);
            var m = Assert.Single(back!);
            Assert.Equal(MeowKey.Core.Cat.MarkPart.Head, m.Part);
            Assert.Equal(3, m.Loops[0].Length);
            Assert.Equal(-0.5f, m.Loops[0][0].X, 3);
            // And the coat builder paints them.
            var look = MeowKey.Core.Cat.CatAppearance.Default with { PhotoMarks = back };
            var marks = MeowKey.Core.Cat.CoatPattern.Build(look, MeowKey.Core.Cat.CatShapes.Build(look));
            Assert.Contains(marks.Head, h => h.Color is { } c && c.ToHex() == "#FFFFFF");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
