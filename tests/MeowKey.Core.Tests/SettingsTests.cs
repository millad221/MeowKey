using MeowKey.Core.Settings;

namespace MeowKey.Core.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "meowkey-tests-" + Guid.NewGuid().ToString("N"));

    public SettingsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string P => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Missing_GivesDefaults()
    {
        var s = SettingsStore.Load(P);
        Assert.Equal("en", s.Language);
        Assert.False(s.ShowPerf);
        Assert.Equal(30f, s.SleepyDelay);
    }

    [Fact]
    public void RoundTrip()
    {
        var s = new AppSettings { Language = "en", ShowPerf = true, Scale = 1.2f, CatId = "my-cat", PosX = 10, PosY = 20 };
        SettingsStore.Save(P, s);
        var r = SettingsStore.Load(P);
        Assert.Equal("en", r.Language);
        Assert.True(r.ShowPerf);
        Assert.Equal(1.2f, r.Scale);
        Assert.Equal("my-cat", r.CatId);
        Assert.Equal(10, r.PosX);
    }

    [Fact]
    public void Corrupt_BacksUp_AndGivesDefaults()
    {
        File.WriteAllText(P, "{ not json");
        var s = SettingsStore.Load(P);
        Assert.Equal("en", s.Language);
        Assert.True(File.Exists(P + ".bak"));
    }

    [Fact]
    public void UnknownAndMissingFields_AreTolerated()
    {
        File.WriteAllText(P, """{ "language": "en", "someFutureField": 42 }""");
        var s = SettingsStore.Load(P);
        Assert.Equal("en", s.Language);
        Assert.Equal(0.85f, s.Scale);
    }

    [Fact]
    public void OutOfRangeValues_AreClamped()
    {
        File.WriteAllText(P, """{ "scale": 99, "opacity": -1, "language": " DE ", "sleepyDelay": -5 }""");
        var s = SettingsStore.Load(P);
        Assert.Equal(AppSettings.MaxScale, s.Scale);
        Assert.Equal(AppSettings.MinOpacity, s.Opacity);
        Assert.Equal("de", s.Language); // any added translation is allowed; the app falls back to English if missing
        Assert.Equal(0f, s.SleepyDelay);
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+L", Hotkey.Control | Hotkey.Alt, 0x4C)]
    [InlineData("ctrl+shift+F5", Hotkey.Control | Hotkey.Shift, 0x74)]
    [InlineData("Win+Alt+0", Hotkey.Win | Hotkey.Alt, 0x30)]
    public void Parses(string text, uint mods, uint vk)
    {
        Assert.True(Hotkey.TryParse(text, out var h));
        Assert.Equal(mods, h.Modifiers);
        Assert.Equal(vk, h.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("L")]          // no modifier
    [InlineData("Ctrl+Alt")]   // no key
    [InlineData("Ctrl+Banana")]
    public void Rejects(string text) => Assert.False(Hotkey.TryParse(text, out _));

    [Fact]
    public void ToString_RoundTrips()
    {
        Assert.True(Hotkey.TryParse("Alt+Ctrl+P", out var h));
        Assert.Equal("Ctrl+Alt+P", h.ToString());
    }
}
