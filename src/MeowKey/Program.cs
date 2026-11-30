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
        if (args.Length >= 3 && args[0] == "--password-test")
        {
            // Asks five times a second whether the focused box is a password box; writes how often it was.
            using var watch = new PasswordWatch { AutomationOnly = args.Length > 3 && args[3] == "uia" };
            int yes = 0, no = 0;
            var until = DateTime.UtcNow.AddSeconds(double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
            while (DateTime.UtcNow < until)
            {
                watch.Poke();
                Thread.Sleep(200);
                if (watch.IsPassword) yes++; else no++;
            }
            File.WriteAllText(args[1], $"password {yes} other {no}; focus: {PasswordWatch.DescribeFocus()}");
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--demo")
            return DemoVideo.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--animate")
            return Snapshot.Animate(args[1]);
        if (args.Length >= 2 && args[0] == "--senses-test")
        {
            using var mic = Microphone.Open();
            using var cam = new Webcam();
            cam.Start();
            int frames = 0, chunks = 0;
            for (int i = 0; i < 40 && !cam.Failed; i++)
            {
                Thread.Sleep(100);
                if (cam.TakeNewest() is not null) frames++;
                mic?.Poll(_ => chunks++);
            }
            File.WriteAllText(args[1], $"mic {(mic is null ? "none" : "open")} chunks {chunks}; camera {(cam.Failed ? "none" : "open")} frames {frames}");
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--update-test")
        {
            // The whole update path against the real latest release, as if this were version 1.0.0.
            Updater.PretendVersion = new Version(1, 0, 0);
            var u = new Updater();
            u.Check();
            for (int i = 0; i < 300 && u.State is UpdateState.Idle or UpdateState.Checking; i++) Thread.Sleep(100);
            if (u.State == UpdateState.Available) u.Download();
            for (int i = 0; i < 1200 && u.State == UpdateState.Downloading; i++) Thread.Sleep(100);
            bool started = args.Length >= 3 && args[2] == "install" && u.State == UpdateState.Ready && u.Install();
            File.WriteAllText(args[1], $"{u.State} latest {u.Latest} started {started} error {u.Error}");
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--check-update")
        {
            var u = new Updater();
            u.Check();
            for (int i = 0; i < 300 && (u.State is UpdateState.Idle or UpdateState.Checking); i++) Thread.Sleep(100);
            File.WriteAllText(args[1], $"{u.State} current {Updater.Current} latest {u.Latest}");
            return 0;
        }
        if (args.Length >= 3 && args[0] == "--photo")
            return Snapshot.Photo(args[1], args[2], args.Length >= 7
                ? new MeowKey.Core.Desk.RectF(float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture),
                                             float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture), float.Parse(args[6], System.Globalization.CultureInfo.InvariantCulture))
                : null);
        if (args.Length >= 2 && args[0] == "--roam")
            return Snapshot.Roam(args[1]);
        if (args.Length >= 2 && args[0] == "--make-icon")
            return IconFactory.WriteIco(args[1]);

        int data = Array.IndexOf(args, "--data");
        if (data >= 0 && data + 1 < args.Length) SettingsStore.DefaultDirectory = Path.GetFullPath(args[data + 1]);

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
        int settings = Array.IndexOf(args, "--settings");
        if (settings >= 0) app.OpenSettings(settings + 1 < args.Length && !args[settings + 1].StartsWith("--") ? args[settings + 1] : null);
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
