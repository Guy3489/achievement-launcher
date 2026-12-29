using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace AchievementLauncher;

internal static class LegacyInstall
{
    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Achievement Launcher_is1";
    private const string FirstKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8F6E3C2A-7B41-4E9D-A12C-55B9E104D831}_is1";
    private const string Exe = "AchievementLauncher.exe";

    internal static string? Match(string root, string? location, string? publisher, string? command)
    {
        if (publisher != "Guy3489" || location == null || string.IsNullOrEmpty(command)) return null;
        if (!Path.TrimEndingDirectorySeparator(location).Equals(root, StringComparison.OrdinalIgnoreCase)) return null;
        // Never execute a registry command line. Only allow the Inno uninstaller in our known directory.
        string file = command.Trim('"');
        if (!Regex.IsMatch(Path.GetFileName(file), @"\Aunins[0-9]{3}\.exe\z", RegexOptions.IgnoreCase) ||
            !string.Equals(Path.GetDirectoryName(file), root, StringComparison.OrdinalIgnoreCase)) return null;
        return file;
    }

    private static bool IsPlainFile(string file) => File.Exists(file) &&
        (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0;

    // Called after the new per-user application has already rendered its first frame.
    internal static async Task<string?> MigrateAsync(bool redirected, CancellationToken ct)
    {
        string current = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "AchievementLauncher");
        if (!string.Equals(Environment.ProcessPath, Path.Combine(current, Exe), StringComparison.OrdinalIgnoreCase) ||
            !IsPlainFile(Path.Combine(current, "AchievementLauncher.dll")) ||
            Services.GitHubUpdateService.IsPortable(current)) return null;
        // The first per-user releases used a GUID and a space in the installation path.
        var firstRoot = Path.Combine(Path.GetDirectoryName(current)!, "Achievement Launcher");
        var first = await RemovePreviousAsync(firstRoot, true, false, ct);
        var machineRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AchievementLauncher");
        var machine = await RemovePreviousAsync(machineRoot, false, redirected, ct);
        return machine ?? first;
    }

    private static async Task<string?> RemovePreviousAsync(string root, bool perUser, bool redirected, CancellationToken ct)
    {
        using var hive = RegistryKey.OpenBaseKey(perUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64);
        using var old = hive.OpenSubKey(perUser ? FirstKey : Key);
        if (old == null) return null;
        string? file = Match(root, old.GetValue("InstallLocation") as string ?? old.GetValue("Inno Setup: App Path") as string,
            old.GetValue("Publisher") as string, old.GetValue("UninstallString") as string);
        string launcher = Path.Combine(root, Exe);
        if (file == null || !IsPlainFile(file) || !IsPlainFile(Path.ChangeExtension(file, ".dat")) ||
            !IsPlainFile(launcher) || (!perUser && !IsPlainFile(Path.Combine(root, "AchievementLauncher.dll"))) ||
            (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) return null;
        var version = FileVersionInfo.GetVersionInfo(launcher);
        if (!Version.TryParse(version.FileVersion, out var previous) || previous >= typeof(App).Assembly.GetName().Version)
            return null;

        // The 1.1.2/3 updater starts the old EXE again after setup exits. Wait for that specific
        // new window and request a normal close. Never terminate unrelated or pre-existing sessions.
        using var self = Process.GetCurrentProcess();
        if (redirected) await Task.Delay(4500, ct);
        foreach (var p in Process.GetProcessesByName("AchievementLauncher"))
        {
            using (p)
            {
                if (p.Id == self.Id || p.HasExited) continue;
                if (p.SessionId != self.SessionId) return "Старая версия открыта в другом сеансе Windows.";
                if (!string.Equals(p.MainModule?.FileName, launcher, StringComparison.OrdinalIgnoreCase)) continue;
                if (!redirected || p.StartTime < self.StartTime || !p.CloseMainWindow() || !await Task.Run(() => p.WaitForExit(7000), ct))
                    return "Закройте старую версию и запустите установщик повторно.";
            }
        }
        ct.ThrowIfCancellationRequested();
        // Both per-user installers use the same desktop link. Keep the newly installed one.
        string desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "Achievement Launcher.lnk");
        byte[]? shortcut = perUser && IsPlainFile(desktop) && new FileInfo(desktop).Length < 65536
            ? File.ReadAllBytes(desktop) : null;
        // Never request elevation for an uninstaller from the user profile.
        using var uninstall = Process.Start(new ProcessStartInfo(file) {
            WorkingDirectory = root, UseShellExecute = !perUser, Verb = perUser ? "" : "runas",
            Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART"
        });
        if (uninstall == null) return "Не удалось запустить удаление старой версии.";
        await uninstall.WaitForExitAsync(ct);
        if (shortcut != null && !File.Exists(desktop))
        {
            using var output = File.Open(desktop, FileMode.CreateNew, FileAccess.Write);
            output.Write(shortcut);
        }
        return uninstall.ExitCode == 0 && !File.Exists(launcher)
            ? "Старая версия удалена. Настройки сохранены."
            : "Новая версия установлена. Не удалось полностью удалить старую копию.";
    }
}
