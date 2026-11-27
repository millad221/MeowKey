using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowKey.Core.Stats;

/// <summary>
/// Keystroke/click counters and typing speed. The API never receives which key was pressed,
/// so nothing about the typed content can be stored.
/// </summary>
public sealed class TypingStats
{
    private const double WpmWindow = 60.0;
    private const double ActiveGap = 2.0; // pauses longer than this don't count as typing time

    private readonly string _path;
    private readonly Func<DateTime> _today;
    private readonly Queue<double> _recent = new();
    private StatsData _d = new();
    private double _now;
    private double _lastKeyTime = double.NegativeInfinity;

    public TypingStats(string path, Func<DateTime>? today = null)
    {
        _path = path;
        _today = today ?? (() => DateTime.Now);
        Load();
        RollOver();
    }

    public long TodayKeys => _d.TodayKeys;
    public long TodayClicks => _d.TodayClicks;
    public long TotalKeys => _d.TotalKeys;
    public long TotalClicks => _d.TotalClicks;

    /// <summary>Words per minute over the last minute (5 keystrokes = 1 word).</summary>
    public int CurrentWpm
    {
        get
        {
            Trim();
            return (int)Math.Round(_recent.Count / 5.0 * (60.0 / WpmWindow));
        }
    }

    /// <summary>Average speed today while actually typing.</summary>
    public int TodayAverageWpm =>
        // Short bursts give wild numbers; report only after half a minute of real typing.
        _d.TodayActiveSeconds < 30 ? 0 : (int)Math.Round(_d.TodayActiveKeys / 5.0 / (_d.TodayActiveSeconds / 60.0));

    /// <summary>Advance the clock (seconds, monotonic).</summary>
    public void Tick(double now)
    {
        _now = now;
        RollOver();
    }

    public void CountKey()
    {
        _d.TodayKeys++;
        _d.TotalKeys++;
        double gap = _now - _lastKeyTime;
        if (gap <= ActiveGap)
        {
            _d.TodayActiveSeconds += gap;
            _d.TodayActiveKeys++;
        }
        _lastKeyTime = _now;
        _recent.Enqueue(_now);
        Trim();
    }

    public void CountClick()
    {
        _d.TodayClicks++;
        _d.TotalClicks++;
    }

    public void Reset()
    {
        _d = new StatsData { Date = Today() };
        _recent.Clear();
        Save();
    }

    private void Trim()
    {
        while (_recent.Count > 0 && _now - _recent.Peek() > WpmWindow) _recent.Dequeue();
    }

    private string Today() => _today().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private void RollOver()
    {
        var t = Today();
        if (_d.Date == t) return;
        _d.Date = t;
        _d.TodayKeys = 0;
        _d.TodayClicks = 0;
        _d.TodayActiveKeys = 0;
        _d.TodayActiveSeconds = 0;
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
                _d = JsonSerializer.Deserialize(File.ReadAllText(_path), StatsJsonContext.Default.StatsData) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            _d = new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_d, StatsJsonContext.Default.StatsData));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class StatsData
{
    public string Date { get; set; } = "";
    public long TodayKeys { get; set; }
    public long TodayClicks { get; set; }
    public long TotalKeys { get; set; }
    public long TotalClicks { get; set; }
    public long TodayActiveKeys { get; set; }
    public double TodayActiveSeconds { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StatsData))]
internal sealed partial class StatsJsonContext : JsonSerializerContext;
