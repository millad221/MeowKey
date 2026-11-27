using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Numerics;

namespace MeowKey.Core.Tests;

public class BreedsTests
{
    public static IEnumerable<object[]> BreedIds => Breeds.All.Select(b => new object[] { b.Id });
    public static IEnumerable<object[]> CoatKinds => Enum.GetValues<CoatKind>().Select(c => new object[] { c });

    [Fact]
    public void TwelveBreeds_FifteenCoats_FourteenAccessories()
    {
        Assert.Equal(12, Breeds.All.Count);
        Assert.Equal(15, Breeds.Coats.Count);
        Assert.Equal(15, Enum.GetValues<CoatKind>().Length);
        Assert.Equal(14, (Breeds.HeadItems.Count - 1) + (Breeds.NeckItems.Count - 1) + (Breeds.FaceItems.Count - 1));
        Assert.Equal(Breeds.All.Count, Breeds.All.Select(b => b.Id).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(BreedIds))]
    public void EveryBreed_BuildsClosedShapesInsideBox(string id)
    {
        var s = CatShapes.Build(Breeds.ById(id).Look);
        foreach (var p in new[] { s.Body, s.Belly, s.Head, s.Muzzle, s.EarLeft, s.EarRight })
        {
            Assert.True(p.IsClosed);
            var (mn, mx) = p.Bounds();
            Assert.True(mn.X >= 0 && mn.Y >= 0 && mx.X <= CatShapes.DesignSize && mx.Y <= CatShapes.DesignSize, $"{id}: {mn} {mx}");
        }
    }

    [Fact]
    public void BreedTraits()
    {
        Assert.False(CatShapes.Build(Breeds.ById("scottish").Look).HasInnerEars); // folded
        Assert.NotEmpty(CatShapes.Build(Breeds.ById("mainecoon").Look).EarTufts.Commands);
        Assert.NotEmpty(CatShapes.Build(Breeds.ById("sphynx").Look).Wrinkles.Commands);
        Assert.Equal(0f, Breeds.ById("manx").Look.TailLength);
        var persian = CatShapes.Build(Breeds.ById("persian").Look);
        var domestic = CatShapes.Build(CatAppearance.Default);
        Assert.True(persian.Head.Commands.Count > domestic.Head.Commands.Count); // fur tufts
        Assert.True(persian.Nose.Y < domestic.Nose.Y); // flatter face
    }

    [Theory]
    [MemberData(nameof(CoatKinds))]
    public void EveryCoat_ProducesValidMarks(CoatKind coat)
    {
        var look = CatAppearance.Default with { Coat = coat };
        var s = CatShapes.Build(look);
        var m = CoatPattern.Build(look, s);
        foreach (var mark in m.Head.Concat(m.Body).Concat(m.EarLeft).Concat(m.EarRight))
        {
            Assert.True(mark.Path.IsClosed);
            Assert.InRange(mark.Alpha, 0.01f, 1f);
        }
        var tail = new TailChain();
        tail.Update(0.1f);
        var into = new List<Mark>();
        CoatPattern.TailMarks(m, tail.Points, into);
        CoatPattern.ArmMarks(m, new Vector2(100, 100), new Vector2(110, 170), into);
        foreach (var mark in into) Assert.True(mark.Path.IsClosed);
    }

    [Fact]
    public void Calico_HasThreeColors()
    {
        var look = CatAppearance.Default with { Coat = CoatKind.Calico };
        var m = CoatPattern.Build(look, CatShapes.Build(look));
        Assert.Equal(ColorSlot.White, m.BaseSlot);
        Assert.Contains(m.Head.Concat(m.Body), x => x.Slot == ColorSlot.Fur);
        Assert.Contains(m.Head.Concat(m.Body), x => x.Slot == ColorSlot.Secondary);
    }

    [Fact]
    public void EveryAccessory_Builds()
    {
        foreach (var h in Enum.GetValues<HeadAccessory>())
        foreach (var n in Enum.GetValues<NeckAccessory>())
        foreach (var f in Enum.GetValues<FaceAccessory>())
        {
            var look = CatAppearance.Default with { Head = h, Neck = n, Face = f };
            var acc = Accessories.Build(look, CatShapes.Build(look));
            int parts = acc.HeadBack.Count + acc.HeadFront.Count + acc.Face.Count + acc.Neck.Count;
            bool any = h != HeadAccessory.None || n != NeckAccessory.None || f != FaceAccessory.None;
            Assert.Equal(any, parts > 0 || acc.BellAnchor.HasValue);
            foreach (var p in acc.HeadBack.Concat(acc.HeadFront).Concat(acc.Face).Concat(acc.Neck))
            {
                var (mn, mx) = p.Path.Bounds();
                Assert.True(mn.Y >= -1 && mx.Y <= CatShapes.DesignSize, $"{h}/{n}/{f}: {mn} {mx}");
            }
        }
    }

    [Fact]
    public void TailLength_ShortensTail()
    {
        var t = new TailChain();
        t.Update(0.1f);
        Assert.Equal(2, t.VisiblePoints(0f));
        Assert.Equal(8, t.VisiblePoints(1f));
        Assert.True(t.BuildOutline(1f, 0.1f).Bounds().max.X < t.BuildOutline(1f, 1f).Bounds().max.X);
    }
}

public class RandomizerTests
{
    [Fact]
    public void ThousandCats_AreAllValid()
    {
        var rng = new Rng(42);
        for (int i = 0; i < 1000; i++)
        {
            var c = CatRandomizer.Create(rng);
            if (c.Coat == CoatKind.Point)
            {
                Assert.True(CatRandomizer.Luminance(c.Fur) > CatRandomizer.Luminance(c.PatternColor), "points darker than body");
                Assert.True(c.Iris.B > c.Iris.R, "colorpoints have blue eyes");
            }
            if (c.Coat is CoatKind.Calico or CoatKind.Van)
                Assert.True(CatRandomizer.Luminance(c.White) > 0.85f);
            if (c.Hairless)
            {
                Assert.Equal(0f, CatShapes.Build(c).Wrinkles.Commands.Count == 0 ? 1f : 0f);
                Assert.Contains(c.Coat, new[] { CoatKind.Solid, CoatKind.Point, CoatKind.Bicolor, CoatKind.Tortie });
            }
            Assert.True(Enum.IsDefined(c.Head) && Enum.IsDefined(c.Neck) && Enum.IsDefined(c.Face));
        }
    }

    [Fact]
    public void ProducesVariety()
    {
        var rng = new Rng(1);
        var coats = Enumerable.Range(0, 300).Select(_ => CatRandomizer.Create(rng).Coat).Distinct().Count();
        Assert.True(coats >= 12);
    }
}

public class CatLibraryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "meowkey-cats-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void ListsPresets_WithoutSavedCats()
    {
        var lib = new CatLibrary(_dir);
        Assert.Equal(12, lib.List().Count);
        Assert.All(lib.List(), e => Assert.True(e.IsPreset));
    }

    [Fact]
    public void SaveResolveDelete_RoundTrip()
    {
        var lib = new CatLibrary(_dir);
        var look = CatRandomizer.Create(new Rng(9)) with { Head = HeadAccessory.Crown, IrisRight = RgbaColor.FromHex("#112233") };
        string id = lib.Save("پیشی من", look);
        Assert.StartsWith(CatLibrary.SavedPrefix, id);
        Assert.Contains(lib.List(), e => e.Id == id && e.NameFa == "پیشی من");

        var back = lib.Resolve(id);
        Assert.Equal(look.Coat, back.Coat);
        Assert.Equal(look.Fur.ToHex(), back.Fur.ToHex());
        Assert.Equal(HeadAccessory.Crown, back.Head);
        Assert.Equal("#112233", back.IrisRight!.Value.ToHex());
        Assert.Equal(look.EarSize, back.EarSize, 3);

        Assert.True(lib.Delete(id));
        Assert.Equal(12, lib.List().Count);
    }

    [Fact]
    public void UnknownId_FallsBackToDomestic()
    {
        var lib = new CatLibrary(_dir);
        Assert.Equal("domestic", lib.Resolve("my:missing").BreedId);
        Assert.Equal("domestic", lib.Resolve("nope").BreedId);
        Assert.Equal("siamese", lib.Resolve("siamese").BreedId);
    }

    [Fact]
    public void CorruptFile_IsSkipped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "bad.json"), "{{{");
        var lib = new CatLibrary(_dir);
        Assert.Equal(12, lib.List().Count);
    }

    [Fact]
    public void FileName_IsSafe() => Assert.Equal("a_b_c", CatLibrary.FileName("a/b:c"));
}
