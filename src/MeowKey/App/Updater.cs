using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MeowKey.App;

public enum UpdateState : byte { Idle, Checking, UpToDate, Available, Downloading, Ready, Failed }

/// <summary>
/// Looks for a newer release on GitHub, downloads its installer and runs it silently. The
/// installer replaces only the program; settings, stats and saved cats in %AppData% are kept.
/// Talks to github.com only, and only when checking or downloading.
/// </summary>
internal sealed class Updater
{
    public const string Repo = "millad221/MeowKey";
    private const string AssetName = "MeowKey-Setup.exe";

    private static readonly HttpClient Http = CreateClient();
    private volatile UpdateState _state;
    private Version? _latest;
    private string? _url;
    private string? _installer;

    public static Version Current => typeof(Updater).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);

    public UpdateState State => _state;
    public Version? Latest => _latest;
    public bool Busy => _state is UpdateState.Checking or UpdateState.Downloading;

    private static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MeowKey", Current.ToString()));
        h.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return h;
    }

    /// <summary>Asks GitHub for the latest release (in the background).</summary>
    public void Check()
    {
        if (Busy) return;
        _state = UpdateState.Checking;
        _ = Task.Run(async () =>
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest").ConfigureAwait(false));
                var root = doc.RootElement;
                string tag = root.GetProperty("tag_name").GetString() ?? "";
                string? url = null;
                foreach (var a in root.GetProperty("assets").EnumerateArray())
                    if (a.GetProperty("name").GetString() == AssetName) url = a.GetProperty("browser_download_url").GetString();
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest) || url is null
                    || !url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.Ordinal))
                {
                    _state = UpdateState.Failed;
                    return;
                }
                _latest = latest;
                _url = url;
                _state = latest > Current ? UpdateState.Available : UpdateState.UpToDate;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                _state = UpdateState.Failed;
            }
        });
    }

    /// <summary>Downloads the new installer; <see cref="State"/> becomes Ready when it can be run.</summary>
    public void Download()
    {
        if (_state != UpdateState.Available || _url is null || _latest is null) return;
        _state = UpdateState.Downloading;
        string url = _url, version = _latest.ToString();
        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                // A real installer is a Windows executable of a sensible size.
                if (bytes.Length < 500_000 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                {
                    _state = UpdateState.Failed;
                    return;
                }
                string path = Path.Combine(Path.GetTempPath(), $"MeowKey-Setup-{version}.exe");
                await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
                _installer = path;
                _state = UpdateState.Ready;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
            {
                _state = UpdateState.Failed;
            }
        });
    }

    /// <summary>Starts the downloaded installer quietly; it closes this app, updates and starts it again.</summary>
    public bool Install()
    {
        if (_state != UpdateState.Ready || _installer is null || !File.Exists(_installer)) return false;
        try
        {
            Process.Start(new ProcessStartInfo(_installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _state = UpdateState.Failed;
            return false;
        }
    }
}
