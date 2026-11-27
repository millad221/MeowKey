using System.Diagnostics;
using Microsoft.Win32;

namespace MeowKey.Platform;

/// <summary>Start-with-Windows via the per-user Run key, or a Task Scheduler entry when elevated.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "MeowKey";

    private static string ExePath => Environment.ProcessPath ?? "";

    public static void Apply(bool enabled, bool elevated)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled && !elevated) key.SetValue(Name, $"\"{ExePath}\"");
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // Policy may forbid it; the setting simply has no effect.
        }

        // An elevated app can't be started from the Run key without a UAC prompt; a scheduled
        // task with highest privileges can. Creating/removing it requires admin rights.
        if (Win32.IsUserAnAdmin())
        {
            string args = enabled && elevated
                ? $"/Create /F /TN \"{Name}\" /SC ONLOGON /RL HIGHEST /TR \"\\\"{ExePath}\\\"\""
                : $"/Delete /F /TN \"{Name}\"";
            try
            {
                using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false });
                p?.WaitForExit(5000);
            }
            catch (System.ComponentModel.Win32Exception) { }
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
