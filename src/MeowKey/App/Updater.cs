using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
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
    /// <summary>SHA-256 that GitHub publishes for the installer, when it does.</summary>
    private string? _digest;
    private string? _installer;
    /// <summary>Held open (read sharing only) from download to launch so nothing can swap the file.</summary>
    private FileStream? _lock;

    public const string ReleasesPage = $"https://github.com/{Repo}/releases/latest";

    /// <summary>For testing the whole update path against a real release.</summary>
    internal static Version? PretendVersion { get; set; }

    public static Version Current => PretendVersion ?? (typeof(Updater).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0));

    /// <summary>What went wrong last (shown under the update button).</summary>
    public string? Error { get; private set; }

    /// <summary>The download worked but the installer couldn't be started.</summary>
    public bool InstallFailed { get; private set; }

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
        Error = null;
        _ = Task.Run(async () =>
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest").ConfigureAwait(false));
                var root = doc.RootElement;
                string tag = root.GetProperty("tag_name").GetString() ?? "";
                string? url = null, digest = null;
                foreach (var a in root.GetProperty("assets").EnumerateArray())
                {
                    if (a.GetProperty("name").GetString() != AssetName) continue;
                    url = a.GetProperty("browser_download_url").GetString();
                    if (a.TryGetProperty("digest", out var d) && d.GetString() is { } ds && ds.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        digest = ds[7..].ToLowerInvariant();
                }
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest) || url is null
                    || !url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.Ordinal))
                {
                    Fail("The latest release has no installer.");
                    return;
                }
                _latest = latest;
                _url = url;
                _digest = digest;
                _state = latest > Current ? UpdateState.Available : UpdateState.UpToDate;
            }
            catch (Exception e)
            {
                Fail(e);
            }
        });
    }

    private void Fail(Exception e) => Fail(e is TaskCanceledException ? "Timed out." : e.Message);

    private void Fail(string error)
    {
        Error = error;
        _state = UpdateState.Failed;
    }

    /// <summary>Downloads the new installer; <see cref="State"/> becomes Ready when it can be run.</summary>
    public void Download()
    {
        if (_state != UpdateState.Available || _url is null || _latest is null) return;
        _state = UpdateState.Downloading;
        Error = null;
        InstallFailed = false;
        string url = _url, version = _latest.ToString();
        string? digest = _digest;
        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                // A real installer is a Windows executable of a sensible size.
                if (bytes.Length < 500_000 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                {
                    Fail("The download is not an installer.");
                    return;
                }
                if (digest is not null && Convert.ToHexStringLower(SHA256.HashData(bytes)) != digest)
                {
                    Fail("The download doesn't match GitHub's checksum.");
                    return;
                }
                // A fresh, randomly named folder in the user's own profile (not the shared temp folder),
                // and the file stays locked against writes until the installer has been started.
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MeowKey", "updates",
                                          Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, $"MeowKey-Setup-{version}.exe");
                await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await fs.WriteAsync(bytes).ConfigureAwait(false);
                // Held read-only: Windows can still run it, but nothing else can change it meanwhile
                // (a file open for writing can't be started at all).
                _lock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!SHA256.HashData(_lock).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
                {
                    Fail("The saved installer was changed.");
                    return;
                }
                _installer = path;
                _state = UpdateState.Ready;
            }
            catch (Exception e)
            {
                Fail(e);
            }
        });
    }

    /// <summary>Starts the downloaded installer quietly; it closes this app, updates and starts it again.</summary>
    public bool Install()
    {
        if (_state != UpdateState.Ready || _installer is null || _lock is null) return false;
        try
        {
            Process.Start(new ProcessStartInfo(_installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
            return true;
        }
        catch (Exception e)
        {
            InstallFailed = true;
            Fail(e);
            return false;
        }
        finally
        {
            _lock.Dispose();
            _lock = null;
        }
    }
}
