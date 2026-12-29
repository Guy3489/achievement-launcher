using AchievementLauncher.Services;
using System.IO;
using System.Text.RegularExpressions;

namespace AchievementLauncher;

// Runs after the replacement window has rendered and its profile was read successfully.
// Only disposable, known launcher files qualify. Never recurse through an installation or TEMP.
internal static class UpgradeCleanup
{
    private const string Setup = GitHubUpdateService.Installer;
    private static readonly string[] Packages = [Setup, Setup + ".part", "update.zip", "update.zip.part",
        GitHubUpdateService.Helper, "error.txt"];

    // The 1.0.0–1.0.6 installer names included the version number.
    private static readonly string[] OldInstallers = Enumerable.Range(0, 7)
        .Select(n => $"AchievementLauncher-Setup-1.0.{n}-x64.exe")
        .Append(Setup).SelectMany(name => new[] { name, name + ".part" }).ToArray();

    private static bool Plain(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    internal static bool Folder(string path) => Directory.Exists(path) && Plain(path);
    private static void Try(Action action)
    {
        try { action(); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void Delete(string path, DateTime before)
    {
        Try(() =>
        {
            if (File.Exists(path) && Plain(path) && File.GetLastWriteTimeUtc(path) < before)
                File.Delete(path);
        });
    }

    private static void Prune(string dir, string pattern, DateTime before)
    {
        Try(() =>
        {
            if (!Folder(dir)) return;
            foreach (string file in Directory.EnumerateFiles(dir))
                if (Regex.IsMatch(Path.GetFileName(file), pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    Delete(file, before);
        });
    }

    private static void CleanDownloads(string root, bool temporary, string? active, DateTime before)
    {
        if (!Folder(root)) return;
        foreach (var dir in Directory.EnumerateDirectories(root, temporary ? "A*" : "*"))
        {
            string name = Path.GetFileName(dir);
            if (temporary)
            {
                if (!Regex.IsMatch(name, @"\A(?:AchievementLauncherUpdates|AL-[a-fA-F0-9]{32}|AchievementLauncher-[a-zA-Z0-9.]{6,16})\z"))
                    continue;
            }
            else if (!Guid.TryParseExact(name, "N", out _) || name.Equals(active, StringComparison.OrdinalIgnoreCase))
                continue;
            Try(() =>
            {
                if (!Folder(dir)) return;
                var names = !temporary ? Packages : name == "AchievementLauncherUpdates"
                    ? OldInstallers : new[] { Setup, Setup + ".part" };
                bool found = false;
                foreach (string file in names)
                {
                    var path = Path.Combine(dir, file);
                    if (!File.Exists(path)) continue;
                    found = true;
                    if (File.GetLastWriteTimeUtc(path) >= before) return;
                }
                if (!found && (temporary || Directory.GetLastWriteTimeUtc(dir) >= before)) return;
                foreach (var file in names) Delete(Path.Combine(dir, file), before);
                Directory.Delete(dir, false);
            });
        }
    }

    private static void ClearBrowserCache(string dir, DateTime before, int depth)
    {
        if (depth < 0 || !Folder(dir)) return;
        foreach (var file in Directory.EnumerateFiles(dir)) Delete(file, before);
        foreach (var child in Directory.EnumerateDirectories(dir))
            Try(() => ClearBrowserCache(child, before, depth - 1));
        Try(() => Directory.Delete(dir, false));
    }

    internal static void Run(string data, string temp, string? active, DateTime started)
    {
        if (!Folder(data)) return;
        // A second launcher may still be downloading. Its ticket and fresh partial files stay intact.
        var stale = started.AddMinutes(-30);
        Try(() => CleanDownloads(Path.Combine(data, "updates"), false, active, stale));
        Try(() => CleanDownloads(temp, true, null, stale));
        Delete(Path.Combine(data, "installer-launch.log"), started);
        Delete(Path.Combine(data, "crash.log"), started);
        Prune(data, @"\A(?:settings\.dat|progress\.dat|routes\.dat|usage_stats\.json)\.[a-f0-9]{32}\.tmp\z", stale);

        var cache = Path.Combine(data, "cache");
        if (Folder(cache))
        {
            Prune(cache, @"\A[0-9]+\.(?:jpg|json)(?:\.[a-f0-9]{32}\.tmp)?\z", started);
            Prune(Path.Combine(cache, "details"), @"\Adetails_[0-9]+\.json\z", started);
            Prune(Path.Combine(cache, "rarity"), @"\Ararity_[0-9]+\.json\z", started);
            Prune(Path.Combine(cache, "icons"), @"\A[0-9]+_(?:manifest_v[0-9]+\.json|[\w-]*_v[0-9]+_[oc]\.png)\z", started);
        }
        // Keep WebView preferences, cookies and storage for the signed-in user.
        string browser = data;
        foreach (string part in new[] { "webview2", "EBWebView", "Default" })
        {
            browser = Path.Combine(browser, part);
            if (!Folder(browser)) return;
        }
        foreach (string part in new[] { "Cache", "Code Cache", "GPUCache" })
            Try(() => ClearBrowserCache(Path.Combine(browser, part), started, 5));
    }
}
