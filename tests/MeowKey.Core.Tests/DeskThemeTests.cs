using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Core.Settings;

namespace MeowKey.Core.Tests;

public class DeskThemeTests
{
    [Fact]
    public void MyKeyboard_TakesEveryColourTheUserChose()
    {
        var t = DeskTheme.FromCustom(new CustomKeyboard
        {
            Body = "#112233", Keys = "#445566", Letters = "#778899", Accent = "#AABBCC", Glow = "#DDEEFF", Mouse = "#123456", Rainbow = true,
        });
        Assert.Equal("custom", t.Id);
        Assert.Equal("#112233", t.KeyboardCase.ToHex());
        Assert.Equal("#445566", t.Key.ToHex());
        Assert.Equal("#778899", t.Ink.ToHex());
        Assert.Equal("#AABBCC", t.Accent.ToHex());
        Assert.Equal("#DDEEFF", t.KeyGlow.ToHex());
        Assert.Equal("#123456", t.MouseBody.ToHex());
        Assert.True(t.Rgb);
        Assert.NotEqual(t.Key, t.KeySide);
    }

    [Fact]
    public void ABrokenColour_FallsBackInsteadOfFailing()
    {
        var t = DeskTheme.FromCustom(new CustomKeyboard { Body = "not a colour", Keys = null! });
        Assert.Equal(DeskTheme.Charcoal.KeyboardCase, t.KeyboardCase);
        Assert.Equal(DeskTheme.Charcoal.Key, t.Key);
    }

    [Fact]
    public void Settings_PickTheCustomThemeAndKeyShape()
    {
        var s = new AppSettings { DeskTheme = "custom", KeyShape = "round" };
        s.Keyboard.Body = "#010203";
        s.Sanitize();
        Assert.Equal("#010203", s.CurrentDeskTheme().KeyboardCase.ToHex());
        Assert.Equal(KeyShape.Round, s.CurrentKeyShape());

        var odd = new AppSettings { DeskTheme = "midnight", KeyShape = "hexagon", Keyboard = null! };
        odd.Sanitize();
        Assert.Equal("midnight", odd.CurrentDeskTheme().Id);
        Assert.Equal(KeyShape.Classic, odd.CurrentKeyShape());
        Assert.NotNull(odd.Keyboard);
    }

    [Fact]
    public void MyKeyboard_IsSavedAndLoaded()
    {
        string path = Path.Combine(Path.GetTempPath(), "meowkey-kb-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var s = new AppSettings { DeskTheme = "custom", KeyShape = "square" };
            s.Keyboard.Glow = "#FF00AA";
            s.Keyboard.Rainbow = true;
            SettingsStore.Save(path, s);
            var back = SettingsStore.Load(path);
            Assert.Equal("custom", back.DeskTheme);
            Assert.Equal("square", back.KeyShape);
            Assert.Equal("#FF00AA", back.Keyboard.Glow);
            Assert.True(back.Keyboard.Rainbow);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
