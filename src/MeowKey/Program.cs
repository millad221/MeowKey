using MeowKey.App;
using MeowKey.Core.Settings;
using MeowKey.Platform;
using MeowKey.Rendering;

namespace MeowKey;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--snapshot")
            return Snapshot.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--animate")
            return Snapshot.Animate(args[1]);
        if (args.Length >= 3 && args[0] == "--photo")
            return Snapshot.Photo(args[1], args[2]);
        if (args.Length >= 2 && args[0] == "--roam")
            return Snapshot.Roam(args[1]);
        if (args.Length >= 2 && args[0] == "--make-icon")
            return IconFactory.WriteIco(args[1]);

        // One cat at a time. (After an elevation relaunch the old instance may still be exiting.)
        for (int attempt = 0; ; attempt++)
        {
            Win32.CreateMutexW(0, true, @"Local\MeowKey.SingleInstance");
            if (System.Runtime.InteropServices.Marshal.GetLastPInvokeError() != Win32.ERROR_ALREADY_EXISTS) break;
            if (!args.Contains("--after-elevate") || attempt > 20)
            {
                // Already running: ask that instance to open its settings window instead.
                nint other = Win32.FindWindowW("MeowKey.Window", null);
                if (other != 0) Win32.PostMessageW(other, CatWindow.OpenSettingsMessage, 0, 0);
                return 0;
            }
            Thread.Sleep(150);
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrashLog(e.ExceptionObject as Exception);

        using var app = new CatApp(forcePerf: args.Contains("--perf"));
        if (args.Contains("--settings")) app.OpenSettings();
        app.Run();
        return 0;
    }

    /// <summary>Only the exception type and stack trace are logged; never any input data.</summary>
    private static void WriteCrashLog(Exception? e)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.DefaultDirectory);
            File.AppendAllText(Path.Combine(SettingsStore.DefaultDirectory, "crash.log"),
                $"[{DateTime.Now:O}] {e?.GetType().FullName}: {e?.Message}\n{e?.StackTrace}\n\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
