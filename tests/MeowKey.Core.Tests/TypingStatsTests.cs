using System.Text.Json;
using MeowKey.Core.Stats;

namespace MeowKey.Core.Tests;

public class TypingStatsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "meowkey-stats-" + Guid.NewGuid().ToString("N"));
    private DateTime _today = new(2026, 11, 26);

    public TypingStatsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private string P => Path.Combine(_dir, "stats.json");
    private TypingStats New() => new(P, () => _today);

    [Fact]
    public void CountsKeysAndClicks()
    {
        var s = New();
        s.Tick(0);
        for (int i = 0; i < 10; i++) s.CountKey();
        s.CountClick();
        Assert.Equal(10, s.TodayKeys);
        Assert.Equal(10, s.TotalKeys);
        Assert.Equal(1, s.TodayClicks);
    }

    [Fact]
    public void Wpm_FromLastMinute()
    {
        var s = New();
        // 300 keys in 60 s = 60 words per minute.
        for (int i = 0; i < 300; i++) { s.Tick(i * 0.2); s.CountKey(); }
        s.Tick(60);
        Assert.InRange(s.CurrentWpm, 55, 65);
        Assert.InRange(s.TodayAverageWpm, 55, 65);
        s.Tick(200);
        Assert.Equal(0, s.CurrentWpm);
    }

    [Fact]
    public void RollsOverAtMidnight_KeepsTotals()
    {
        var s = New();
        s.Tick(0);
        s.CountKey(); s.CountKey();
        _today = _today.AddDays(1);
        s.Tick(1);
        Assert.Equal(0, s.TodayKeys);
        Assert.Equal(2, s.TotalKeys);
    }

    [Fact]
    public void Persists_OnlyNumbers()
    {
        var s = New();
        s.Tick(0);
        for (int i = 0; i < 5; i++) s.CountKey();
        s.Save();
        using var doc = JsonDocument.Parse(File.ReadAllText(P));
        foreach (var prop in doc.RootElement.EnumerateObject())
            Assert.True(prop.Value.ValueKind == JsonValueKind.Number || prop.Name == "date",
                $"unexpected non-numeric field {prop.Name}");

        var r = New();
        Assert.Equal(5, r.TodayKeys);
        Assert.Equal(5, r.TotalKeys);
    }

    [Fact]
    public void Reset_ClearsEverything()
    {
        var s = New();
        s.Tick(0);
        s.CountKey();
        s.Reset();
        Assert.Equal(0, s.TotalKeys);
        Assert.Equal(0, s.TodayKeys);
    }

    [Fact]
    public void CorruptFile_StartsFresh()
    {
        File.WriteAllText(P, "garbage");
        var s = New();
        Assert.Equal(0, s.TotalKeys);
    }
}
