// Program.cs
//
// Entry point. Sequence:
//   1. Clean up any leftover .exe.old from a prior in-place update.
//   2. If we're not at the expected install location AND we're not a dev
//      build, try to bootstrap (download, install to expected location,
//      launch, exit). On failure, fall through to running in place.
//   3. Acquire the single-instance mutex with a 5s WaitOne — the timeout
//      matters during self-update because the outgoing instance may still
//      briefly hold the mutex when the new one starts.
//   4. Initialize WinForms + WPF and run the tray context.
//
// --uninstall (from Settings > Apps) removes the launcher and its games
// instead; see ShellIntegration.
//
// Startup progression and all unhandled exceptions are logged to
// %APPDATA%\MartianGamesAlerts\update-check.log so silent process deaths
// are diagnosable after the fact.

using System.Windows.Forms;

namespace MartianGamesAlerts;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        HookUnhandledExceptions();
        UpdateLog.Line("STARTUP", $"Main() enter, exe={Environment.ProcessPath ?? "(null)"}");

        try
        {
            SelfUpdater.CleanupStaleFiles();
            UpdateLog.Line("STARTUP", "CleanupStaleFiles done");

            var settings = Settings.LoadOrCreate();
            UpdateLog.Line("STARTUP", "Settings loaded");

            // Settings > Apps > Uninstall runs us with --uninstall.
            if (ShellIntegration.IsUninstallRequest())
            {
                UpdateLog.Line("STARTUP", "--uninstall");
                ApplicationConfiguration.Initialize();
                ShellIntegration.Uninstall(settings);
                return;
            }

            if (!SelfUpdater.IsRunningFromExpectedLocation() && !SelfUpdater.IsDevBuild())
            {
                UpdateLog.Line("STARTUP", "Not at expected location; attempting bootstrap");
                try
                {
                    var bootstrapped = SelfUpdater.TryBootstrapAsync(settings.ManifestUrl)
                        .GetAwaiter().GetResult();
                    if (bootstrapped)
                    {
                        UpdateLog.Line("STARTUP", "Bootstrap succeeded; exiting.");
                        return;
                    }
                    UpdateLog.Line("STARTUP", "Bootstrap returned false; falling through to run in place.");
                }
                catch (Exception ex)
                {
                    UpdateLog.Line("STARTUP", $"Bootstrap threw ({ex.GetType().Name}: {ex.Message}); falling through.");
                }
            }

            // Start menu shortcut and Settings > Apps entry (#415), kept
            // pointing at the installed exe.
            if (SelfUpdater.IsRunningFromExpectedLocation())
                ShellIntegration.EnsureRegistered();

            using var singleInstance = new Mutex(
                initiallyOwned: false,
                name: "Global\\MartianGamesAlerts.SingleInstance");
            // A second start (the Start menu shortcut, the exe) asks the
            // running copy to open its launcher window, then goes away.
            using var showSignal = new EventWaitHandle(
                false, EventResetMode.AutoReset, "Local\\MartianGamesAlerts.ShowLauncher");
            UpdateLog.Line("STARTUP", "Mutex created; waiting");

            if (!TryAcquire(singleInstance, TimeSpan.Zero))
            {
                showSignal.Set();
                UpdateLog.Line("STARTUP", "Another instance holds the mutex; asked it to show the launcher");
                // The wait still matters during self-update: the outgoing
                // instance may briefly hold the mutex.
                if (!TryAcquire(singleInstance, TimeSpan.FromSeconds(5)))
                {
                    UpdateLog.Line("STARTUP", "Mutex WaitOne timed out (another instance is running); exiting.");
                    return;
                }
            }
            UpdateLog.Line("STARTUP", "Mutex acquired");

            // Started at sign-in (the Run key passes --tray): stay in the
            // tray. Any other start opens the launcher window.
            var showWindow = !Environment.GetCommandLineArgs().Skip(1)
                .Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));

            try
            {
                ApplicationConfiguration.Initialize();
                UpdateLog.Line("STARTUP", "WinForms initialized");

                _ = new System.Windows.Application
                {
                    ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown,
                };
                UpdateLog.Line("STARTUP", "WPF Application constructed");

                using var ctx = new TrayAppContext(settings, showWindow, showSignal);
                UpdateLog.Line("STARTUP", "TrayAppContext constructed; entering Application.Run");

                Application.Run(ctx);
                UpdateLog.Line("STARTUP", "Application.Run returned normally");
            }
            finally
            {
                try { singleInstance.ReleaseMutex(); } catch { }
            }
        }
        catch (Exception ex)
        {
            UpdateLog.Line("STARTUP", $"Uncaught in Main: {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}");
            throw;
        }
    }

    // A mutex left by a crashed instance counts as acquired.
    private static bool TryAcquire(Mutex mutex, TimeSpan wait)
    {
        try
        {
            return mutex.WaitOne(wait, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    private static void HookUnhandledExceptions()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            UpdateLog.Line("CRASH", $"AppDomain unhandled ({(e.IsTerminating ? "terminating" : "not terminating")}): "
                + (ex != null ? $"{ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}"
                              : e.ExceptionObject?.ToString() ?? "(null)"));
        };

        Application.ThreadException += (_, e) =>
        {
            var ex = e.Exception;
            UpdateLog.Line("CRASH", $"WinForms ThreadException: {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}");
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            var ex = e.Exception;
            UpdateLog.Line("CRASH", $"Unobserved task exception: {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}");
            e.SetObserved();
        };
    }
}