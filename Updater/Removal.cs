using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace LauncherUpdate;

internal static class Removal
{
    private const string Launcher = "AchievementLauncher.exe";
    private const string Helper = "AchievementLauncher-Update.exe";
    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Achievement Launcher_is1";

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Link(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static string Digest(string path)
    {
        using var sha = SHA256.Create();
        using var file = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }

    private static string Installed(string root)
    {
        using var reg = Registry.CurrentUser.OpenSubKey(Key);
        string folder = (reg?.GetValue("InstallLocation") as string ?? reg?.GetValue("Inno Setup: App Path") as string ?? "").TrimEnd('\\');
        if (!Same(folder, root))
        {
            if (Directory.EnumerateFiles(root, "unins???.exe").Any())
                throw new IOException("Не удалось подтвердить установку. Используйте раздел «Установленные приложения» в Windows.");
            return null;
        }
        string file = (reg.GetValue("UninstallString") as string ?? "").Trim('"');
        if (reg.GetValue("Publisher") as string != "Guy3489" ||
            !Same(Path.GetDirectoryName(file), root) ||
            !Regex.IsMatch(Path.GetFileName(file), @"^unins[0-9]{3}\.exe$", RegexOptions.IgnoreCase) ||
            !File.Exists(file) || !File.Exists(Path.ChangeExtension(file, ".dat")) || Link(file))
            throw new IOException("Не найден штатный деинсталлятор Achievement Launcher.");
        return file;
    }

    private static Dictionary<string, string> Inventory(string root)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var stream = typeof(Removal).Assembly.GetManifestResourceStream("portable-files.txt");
        if (stream == null) throw new IOException("Нет списка файлов этой сборки.");
        using var reader = new StreamReader(stream);
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            var name = line.Substring(66);
            if (Path.IsPathRooted(name) || name.Contains(":") || name.Split('\\','/').Any(p => p == ".." || p == "."))
                throw new IOException("Недопустимый путь.");
            var file = Path.Combine(root, name);
            files.Add(file, line.Substring(0, 64));
        }
        var app = Path.Combine(root, Launcher);
        if (!files.ContainsKey(app) || files[app] != Digest(app)) throw new IOException("Версия лаунчера не совпадает.");
        files[Path.Combine(root, Helper)] = Digest(typeof(Removal).Assembly.Location);
        return files;
    }

    private static void TryEmpty(string dir)
    {
        if (Directory.Exists(dir) && !Link(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            Directory.Delete(dir, false);
    }

    private static void CleanPortable(string root, Dictionary<string, string> files)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in files.OrderBy(p => Same(Path.GetFileName(p.Key), Launcher)))
        {
            if (!File.Exists(pair.Key)) continue;
            bool skip = Link(pair.Key);
            for (string parent = Path.GetDirectoryName(pair.Key); !Same(parent, root); parent = Path.GetDirectoryName(parent))
            {
                if (Link(parent)) { skip = true; break; }
            }
            if (skip || Digest(pair.Key) != pair.Value) continue;
            File.Delete(pair.Key);
            for (string parent = Path.GetDirectoryName(pair.Key); !Same(parent, root); parent = Path.GetDirectoryName(parent))
                folders.Add(parent);
        }
        foreach (var dir in folders.OrderByDescending(s => s.Length)) TryEmpty(dir);
        TryEmpty(root);
    }

    private static void ClearTree(string dir)
    {
        if (!Directory.Exists(dir) || Link(dir)) return;
        foreach (var child in Directory.EnumerateDirectories(dir)) ClearTree(child);
        foreach (var file in Directory.EnumerateFiles(dir))
            if (!Link(file)) File.Delete(file);
        TryEmpty(dir);
    }

    private static void CleanProfile()
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AchievementLauncher");
        if (!Directory.Exists(data) || Link(data)) return;
        foreach (var name in new[] { "settings.dat", "settings.json", "crash.log", "installer-launch.log", "routes.dat", "progress.dat",
                                    "webview-settings.json", "usage_stats.json" })
        {
            string path = Path.Combine(data, name);
            if (File.Exists(path) && !Link(path)) File.Delete(path);
            foreach (var tmp in Directory.EnumerateFiles(data, name + ".*.tmp"))
                if (!Link(tmp) && Guid.TryParseExact(Path.GetFileName(tmp).Substring(name.Length + 1).Split('.')[0], "N", out _))
                    File.Delete(tmp);
        }
        foreach (var name in new[] { "cache", "updates", "webview2" })
            ClearTree(Path.Combine(data, name));
        TryEmpty(data);
    }

    internal static int Run(int pid, string ticket)
    {
        try
        {
            using var ready = EventWaitHandle.OpenExisting(@"Local\AL-Remove-" + ticket);
            using var proceed = EventWaitHandle.OpenExisting(@"Local\AL-Confirm-" + ticket);
            using var parent = Process.GetProcessById(pid);
            var app = parent.MainModule.FileName;
            var root = Path.GetDirectoryName(app);
            if (!Same(Path.GetFileName(app), Launcher) || Link(root) || Link(app) ||
                !File.Exists(Path.Combine(root, "AchievementLauncher.dll")) ||
                Digest(Path.Combine(root, Helper)) != Digest(typeof(Removal).Assembly.Location))
                throw new IOException("Не удалось проверить папку лаунчера.");
            string registered = Installed(root);
            var files = registered == null ? Inventory(root) : null;
            ready.Set();
            if (!parent.WaitForExit(30000) || !proceed.WaitOne(0)) return 3;
            // WebView2 can keep its own cache open for a moment after the WPF window exits.
            for (int attempt = 0; ; attempt++)
            {
                try { CleanProfile(); break; }
                catch (IOException) when (attempt < 20) { Thread.Sleep(250); }
            }
            if (registered != null)
            {
                using var process = Process.Start(new ProcessStartInfo(registered, "/SILENT /SUPPRESSMSGBOXES /NORESTART")
                    { UseShellExecute = true, WorkingDirectory = Path.GetTempPath() });
                if (process == null) throw new IOException("Не удалось открыть деинсталлятор.");
            }
            else CleanPortable(root, files);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление Achievement Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
