using Microsoft.Win32;

namespace MeowKey.Platform;

/// <summary>
/// Start-with-Windows through the per-user Run key only, the ordinary way: no scheduled tasks and
/// no elevation at sign-in (MeowKey doesn't need either, and both look like malware persistence).
/// </summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "MeowKey";

    private static string ExePath => Environment.ProcessPath ?? "";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled) key.SetValue(Name, $"\"{ExePath}\"");
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // Policy may forbid it; the setting simply has no effect.
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>Language code picked in the installer, if any.</summary>
    public static string? InstallerLanguage()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\MeowKey");
            return key?.GetValue("Language") is string s && s.Length > 0 ? s : null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    /// <summary>Restarts the app elevated (UAC prompt). Returns false if the user declined.</summary>
    public static bool RelaunchAsAdmin()
    {
        nint r = Win32.ShellExecute(0, "runas", ExePath, "--after-elevate", null, Win32.SW_SHOW);
        return r > 32;
    }
}
