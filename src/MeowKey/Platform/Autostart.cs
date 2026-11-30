using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MeowKey.Platform;

/// <summary>
/// Start-with-Windows through the per-user Run key only, the ordinary way: no scheduled tasks and
/// no elevation at sign-in (MeowKey doesn't need either, and both look like malware persistence).
/// </summary>
internal static unsafe partial class Autostart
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

    /// <summary>
    /// Older versions started MeowKey elevated at sign-in through a scheduled task. Running as
    /// administrator (the only way it can be removed), that task is deleted through the Task
    /// Scheduler itself, so turning autostart off really turns it off.
    /// </summary>
    /// <returns>True if an old task was found and removed.</returns>
    public static bool RemoveOldElevatedTask()
    {
        if (!Win32.IsUserAnAdmin()) return false;
        var clsid = new Guid("0f87369f-a4e5-4cfc-bd3e-73e6154572dd");
        var iid = new Guid("2faba4c7-4da9-4013-9697-20cc3fd40f85");
        void* service = null;
        if (CoCreateInstance(&clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, &iid, &service) < 0 || service == null) return false;
        void* folder = null;
        try
        {
            var table = *(void***)service;
            Variant none = default;
            if (((delegate* unmanaged[Stdcall]<void*, Variant, Variant, Variant, Variant, int>)table[10])(service, none, none, none, none) < 0) return false;
            char* root = SysAllocString("\\");
            int hr = ((delegate* unmanaged[Stdcall]<void*, char*, void**, int>)table[7])(service, root, &folder);
            SysFreeString(root);
            if (hr < 0 || folder == null) return false;
            char* name = SysAllocString(Name);
            hr = ((delegate* unmanaged[Stdcall]<void*, char*, int, int>)(*(void***)folder)[15])(folder, name, 0);
            SysFreeString(name);
            return hr >= 0;
        }
        finally
        {
            if (folder != null) ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)folder)[2])(folder);
            ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)service)[2])(service);
        }
    }

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct Variant
    {
        public long Low, High;
    }

    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, void** obj);
    [LibraryImport("oleaut32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial char* SysAllocString(string s);
    [LibraryImport("oleaut32.dll")] private static partial void SysFreeString(char* s);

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
