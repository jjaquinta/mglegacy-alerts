// ShellIntegration.cs
//
// Makes the launcher behave like an installed app (#415 in the mglegacy
// Redmine): a Start menu shortcut, and an entry in Settings > Apps
// (HKCU\...\Uninstall, per user, so no admin elevation) whose Uninstall
// button runs this exe with --uninstall.
//
// EnsureRegistered runs on every start from the expected install location,
// so a self-update or a moved profile keeps both pointing at the right exe.

using System.Diagnostics;
using Microsoft.Win32;
using System.Windows.Forms;

namespace MartianGamesAlerts;

internal static class ShellIntegration
{
    private const string AppName      = "Martian Games Launcher";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MartianGamesLauncher";
    private const string RunKey       = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue     = "MartianGamesAlerts";

    private static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    public static bool IsUninstallRequest() =>
        Environment.GetCommandLineArgs().Skip(1)
            .Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));

    public static void EnsureRegistered()
    {
        var exe = SelfUpdater.CurrentExePath;
        try
        {
            EnsureShortcut(exe);
        }
        catch (Exception ex)
        {
            UpdateLog.Line("SHELL", $"Start menu shortcut failed: {ex.Message}");
        }
        // Run-at-sign-in entries from before --tray existed would open the
        // launcher window at every sign-in: rewrite them.
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (run?.GetValue(RunValue) is string cmd && !cmd.Contains("--tray"))
                run.SetValue(RunValue, $"\"{exe}\" --tray", RegistryValueKind.String);
        }
        catch (Exception ex)
        {
            UpdateLog.Line("SHELL", $"Run entry update failed: {ex.Message}");
        }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            key.SetValue("DisplayName",     AppName);
            key.SetValue("DisplayIcon",     exe);
            key.SetValue("Publisher",       "Martian Games");
            key.SetValue("InstallLocation", Path.GetDirectoryName(exe) ?? "");
            key.SetValue("UninstallString", $"\"{exe}\" --uninstall");
            key.SetValue("NoModify",        1, RegistryValueKind.DWord);
            key.SetValue("NoRepair",        1, RegistryValueKind.DWord);
            var version = typeof(ShellIntegration).Assembly.GetName().Version;
            if (version != null)
                key.SetValue("DisplayVersion", version.ToString());
        }
        catch (Exception ex)
        {
            UpdateLog.Line("SHELL", $"Uninstall entry failed: {ex.Message}");
        }
    }

    // A .lnk through the Windows Script Host's COM object: no extra package.
    private static void EnsureShortcut(string exe)
    {
        var path = ShortcutPath;
        var type = Type.GetTypeFromProgID("WScript.Shell")
                   ?? throw new InvalidOperationException("WScript.Shell is not available.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            link.TargetPath       = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            link.IconLocation     = exe + ",0";
            link.Description      = "Install, update and play the Martian Games titles";
            link.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    // --uninstall: asks first, then removes the installed games, the
    // launcher's settings, its shortcut, its registry entries and finally
    // the exe itself (which can't delete itself while running, so a short
    // hidden cmd does that after we exit). The games' own saved settings
    // (Unity PlayerPrefs) stay: a reinstall keeps the player's upgrades.
    public static void Uninstall(Settings settings)
    {
        var gamesDir = settings.GetInstallRoot();
        var answer = MessageBox.Show(
            $"Remove the {AppName} and the games it installed?\n\n{gamesDir}",
            "Uninstall " + AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (answer != DialogResult.OK) return;

        var self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(SelfUpdater.CurrentExePath)))
        {
            if (p.Id == self) continue;
            try { p.Kill(); p.WaitForExit(5000); } catch { }
        }

        TryDelete(() => Directory.Delete(gamesDir, recursive: true), "games");
        TryDelete(() => File.Delete(ShortcutPath), "shortcut");
        TryDelete(() => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false), "uninstall entry");
        TryDelete(() =>
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(RunValue, throwOnMissingValue: false);
        }, "run at startup");
        TryDelete(() => Directory.Delete(Path.GetDirectoryName(Settings.GetPath())!, recursive: true), "settings");

        var exe = SelfUpdater.CurrentExePath;
        Process.Start(new ProcessStartInfo
        {
            FileName        = "cmd.exe",
            Arguments       = $"/c ping -n 3 127.0.0.1 >nul & del /f /q \"{exe}\"",
            CreateNoWindow  = true,
            UseShellExecute = false,
        });
    }

    private static void TryDelete(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            UpdateLog.Line("UNINSTALL", $"Could not remove {what}: {ex.Message}");
        }
    }
}
