using System.Numerics;
using MeowKey.Core.Desk;

namespace MeowKey.Core.Tests;

public class KeyboardLayoutTests
{
    [Fact]
    public void AllLettersAndDigitsMap()
    {
        ushort[] codes = [0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, // 1..0
                          0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, // Q..P
                          0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26,       // A..L
                          0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32];                  // Z..M
        foreach (var c in codes) Assert.NotNull(KeyboardLayout.Find(c));
    }

    [Theory]
    [InlineData(0x10, Hand.Left)]  // Q
    [InlineData(0x14, Hand.Left)]  // T
    [InlineData(0x15, Hand.Right)] // Y
    [InlineData(0x30, Hand.Left)]  // B
    [InlineData(0x31, Hand.Right)] // N
    [InlineData(0x1C, Hand.Right)] // Enter
    [InlineData(0x39, Hand.Either)] // Space
    public void TouchTypingSplit(ushort code, Hand hand) => Assert.Equal(hand, KeyboardLayout.Find(code)!.Value.Hand);

    [Fact]
    public void RowsAreFullWidth()
    {
        for (int r = 0; r < KeyboardLayout.Rows; r++)
        {
            var row = KeyboardLayout.All.Where(k => k.Row == r).ToList();
            Assert.Equal(KeyboardLayout.RowUnits, row.Max(k => k.Col + k.Width), 3);
        }
    }

    [Fact]
    public void ExtendedAndAliasedKeysResolve()
    {
        Assert.Equal(0xE01D, KeyboardLayout.Find(KeyboardLayout.Combine(0x1D, true))!.Value.Code); // right Ctrl
        Assert.Equal(0x01, KeyboardLayout.Find(0x29)!.Value.Code);   // ` → esc
        Assert.Equal(0x10, KeyboardLayout.Find(0x3B)!.Value.Code);   // F1 → Q
        Assert.Equal(0x10, KeyboardLayout.Find(0x02)!.Value.Code);   // 1 → Q
        Assert.Equal(Hand.Right, KeyboardLayout.Find(0x0B)!.Value.Hand); // 0 → P (right)
        Assert.Equal(Hand.Right, KeyboardLayout.Find(0xE048)!.Value.Hand); // arrow up
    }

    [Fact]
    public void UnknownCodeIsNull() => Assert.Null(KeyboardLayout.Find(0x7F));
}

public class SceneLayoutTests
{
    private static readonly SceneLayout L = new();

    [Fact]
    public void KeyboardAndMouseInsideScene()
    {
        foreach (var r in new[] { L.Keyboard, L.MousePad, L.Desk })
            Assert.True(r.X >= 0 && r.Y >= 0 && r.Right <= SceneLayout.Width && r.Bottom <= SceneLayout.Height, r.ToString());
    }

    [Fact]
    public void RestPawsOnHomeKeys()
    {
        Assert.True(L.Keyboard.Contains(L.PawRestLeft));
        Assert.True(L.Keyboard.Contains(L.PawRestRight));
        // The cat faces us: its left paw is on the screen's right.
        Assert.True(L.PawRestLeft.X > L.PawRestRight.X);
    }

    [Fact]
    public void HitTest_HeadBodyEmpty()
    {
        Assert.Equal(HitPart.Head, L.HitTest(L.HeadCenter));
        Assert.Equal(HitPart.Body, L.HitTest(L.Keyboard.Center));
        Assert.Equal(HitPart.None, L.HitTest(new Vector2(2, 2)));
    }

    [Fact]
    public void RightHanded_MouseOnScreenLeft_LeftHanded_Mirrors()
    {
        Assert.True(L.MousePad.Center.X < L.Keyboard.Center.X);
        Assert.Equal(Hand.Right, L.MouseHand);
        var lefty = new SceneLayout(leftHanded: true);
        Assert.True(lefty.MousePad.Center.X > lefty.Keyboard.Center.X);
        Assert.Equal(Hand.Left, lefty.MouseHand);
        Assert.True(lefty.MousePad.Right <= SceneLayout.Width);
        Assert.InRange(Vector2.Distance(lefty.ShoulderLeft, lefty.MouseRest), 60f, 120f);
    }

    [Fact]
    public void KeyboardFacesTheCat()
    {
        var space = L.KeyQuad(KeyboardLayout.Find(0x39)!.Value);
        var q = L.KeyQuad(KeyboardLayout.Find(0x10)!.Value);
        var p = L.KeyQuad(KeyboardLayout.Find(0x19)!.Value);
        Assert.True(space.Center.Y < q.Center.Y);    // space bar nearest the cat (top)
        Assert.True(q.Center.X > p.Center.X);        // the cat's left (Q) is the screen's right
        // Perspective: the front row is wider than the back row.
        var front = L.KeyQuad(KeyboardLayout.Find(0x12)!.Value);
        var back = L.KeyQuad(KeyboardLayout.Find(0x2E)!.Value);
        Assert.True(front.MaxX - front.MinX > back.MaxX - back.MinX);
    }

    [Fact]
    public void AllKeysInsideKeyboard()
    {
        foreach (var k in KeyboardLayout.All)
        {
            var c = L.KeyCenter(k);
            Assert.True(L.Keyboard.Contains(c), k.Label);
        }
    }

    [Fact]
    public void ArmsReachTheirTargets()
    {
        // Rest pose and mouse must be within a believable arm length from the shoulders.
        Assert.InRange(Vector2.Distance(L.ShoulderLeft, L.PawRestLeft), 60f, 110f);
        Assert.InRange(Vector2.Distance(L.ShoulderRight, L.PawRestRight), 60f, 110f);
        Assert.InRange(Vector2.Distance(L.ShoulderRight, L.MouseRest), 60f, 120f);
    }
}
