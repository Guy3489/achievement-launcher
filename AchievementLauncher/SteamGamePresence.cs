using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AchievementLauncher;

public sealed class SteamGamePresence
{
    private readonly object _sync = new();
    private readonly ConcurrentDictionary<uint, LicenseCheckResult> _licenseCache = new();
    private List<string>? _steamAppsDirs;

    public void RefreshDirectories(bool clearCache = true)
    {
        lock (_sync)
        {
            _steamAppsDirs = DiscoverSteamAppsDirectories();
        }

        if (clearCache)
            _licenseCache.Clear();
    }

    public LicenseCheckResult CheckGameLicense(uint appId, bool forceRefresh = false)
    {
        if (appId == 0)
            return new LicenseCheckResult(false, "Некорректный AppID");

        if (!forceRefresh && _licenseCache.TryGetValue(appId, out var cached))
            return cached;

        LicenseCheckResult result = SteamLicenseService.CheckLicense(appId.ToString());
        _licenseCache[appId] = result;
        return result;
    }

    public bool IsInstalled(uint appId)
    {
        if (appId == 0)
            return false;

        foreach (string dir in GetDirectories())
        {
            string manifest = Path.Combine(
                dir,
                $"appmanifest_{appId}.acf"
            );

            if (SteamGameLoader.IsManifestInstalled(manifest, dir))
                return true;
        }

        return false;
    }

    public HashSet<uint> GetInstalledAppIds()
    {
        var result = new HashSet<uint>();

        foreach (string dir in GetDirectories())
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (string file in Directory.EnumerateFiles(dir, "appmanifest_*.acf"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                string rawId = name.Replace(
                    "appmanifest_",
                    string.Empty,
                    StringComparison.OrdinalIgnoreCase);

                if (uint.TryParse(rawId, out uint appId) &&
                    SteamGameLoader.IsManifestInstalled(file, dir))
                {
                    result.Add(appId);
                }
            }
        }

        return result;
    }

    public async Task EvaluateCatalogAsync(IEnumerable<GameEntry> games, CancellationToken ct = default)
    {
        List<GameEntry> list = games.ToList();
        if (list.Count == 0)
            return;

        RefreshDirectories(clearCache: true);

        var evaluation = await Task.Run(() =>
        {
            HashSet<uint> installedIds = GetInstalledAppIds();
            var map = new Dictionary<uint, (bool Installed, bool HasLicense, string Reason)>(list.Count);

            foreach (GameEntry game in list)
            {
                ct.ThrowIfCancellationRequested();

                bool installed = installedIds.Contains(game.AppId);
                LicenseCheckResult license = CheckGameLicense(game.AppId, forceRefresh: true);
                map[game.AppId] = (installed, license.HasLicense, license.Reason);
            }

            return map;
        }, ct).ConfigureAwait(false);

        foreach (GameEntry game in list)
        {
            if (!evaluation.TryGetValue(game.AppId, out var info))
                continue;

            game.IsInstalled = info.Installed;
            game.HasLicense = info.HasLicense;
            game.LicenseReason = info.Reason;
        }
    }

    private IReadOnlyList<string> GetDirectories()
    {
        lock (_sync)
        {
            _steamAppsDirs ??= DiscoverSteamAppsDirectories();
            return _steamAppsDirs;
        }
    }

    private static List<string> DiscoverSteamAppsDirectories()
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!OperatingSystem.IsWindows())
            return new List<string>();

        string? steamPath = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Valve\Steam",
            "SteamPath",
            null) as string;

        if (string.IsNullOrWhiteSpace(steamPath))
            return new List<string>();

        string rootApps = Path.Combine(steamPath, "steamapps");
        if (Directory.Exists(rootApps))
            dirs.Add(rootApps);

        string libraryVdf = Path.Combine(rootApps, "libraryfolders.vdf");
        if (File.Exists(libraryVdf))
        {
            string content = File.ReadAllText(libraryVdf);
            foreach (Match match in Regex.Matches(content, @"""path""\s+""([^""]+)"""))
            {
                string path = match.Groups[1].Value.Replace(@"\\", @"\");
                string appsDir = Path.Combine(path, "steamapps");
                if (Directory.Exists(appsDir))
                    dirs.Add(appsDir);
            }
        }

        return dirs.ToList();
    }
}