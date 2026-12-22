using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AchievementLauncher
{
    public class SteamGame : INotifyPropertyChanged
    {
        private uint _appId;
        private string _name = string.Empty;
        private string? _headerImageUrl;
        private string? _shortDescription;
        private string? _developer;
        private string? _releaseDate;
        private bool _detailsLoaded;
        private bool _isInstalled;
        private bool _isRunning;
        private bool _isValidGame = true;
        private bool _hasLicense = true;
        private string _licenseReason = string.Empty;
        private bool _isFromOtherAccount;
        private string _ownerSteamId = string.Empty;
        private string _storeType = string.Empty;

        public uint AppId { get => _appId; set => SetField(ref _appId, value); }
        public string Name { get => _name; set => SetField(ref _name, value ?? string.Empty); }
        public string? HeaderImageUrl { get => _headerImageUrl; set => SetField(ref _headerImageUrl, value); }
        public string? ShortDescription { get => _shortDescription; set => SetField(ref _shortDescription, value); }
        public string? Developer { get => _developer; set => SetField(ref _developer, value); }
        public string? ReleaseDate { get => _releaseDate; set => SetField(ref _releaseDate, value); }
        public bool DetailsLoaded { get => _detailsLoaded; set => SetField(ref _detailsLoaded, value); }

        public bool IsInstalled
        {
            get => _isInstalled;
            set
            {
                if (!SetField(ref _isInstalled, value)) return;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LibraryStatusText)));
            }
        }

        /// <summary>True while a process belonging to this game is running.</summary>
        public bool IsRunning
        {
            get => _isRunning;
            set => SetField(ref _isRunning, value);
        }

        public bool IsFromOtherAccount
        {
            get => _isFromOtherAccount;
            set
            {
                if (!SetField(ref _isFromOtherAccount, value)) return;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LibraryStatusText)));
            }
        }

        public string OwnerSteamId { get => _ownerSteamId; set => SetField(ref _ownerSteamId, value ?? string.Empty); }

        /// <summary>Steam Store API application type (game, demo, dlc, etc.).</summary>
        public string StoreType
        {
            get => _storeType;
            set
            {
                if (!SetField(ref _storeType, value ?? string.Empty)) return;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDemo)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LibraryStatusText)));
            }
        }

        public bool IsDemo => string.Equals(StoreType, "demo", StringComparison.OrdinalIgnoreCase);
        public string LibraryStatusText => IsFromOtherAccount ? "Другая библиотека" : IsDemo ? "Демо-версия" : IsInstalled ? "Установлена" : "В библиотеке · не установлена";
        public bool IsValidGame { get => _isValidGame; set => SetField(ref _isValidGame, value); }
        public bool HasLicense { get => _hasLicense; set => SetField(ref _hasLicense, value); }
        public string LicenseReason { get => _licenseReason; set => SetField(ref _licenseReason, value ?? string.Empty); }

        public event PropertyChangedEventHandler? PropertyChanged;

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return true;
        }
    }

    public static class SteamGameLoader
    {
        private static readonly string CacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher", "cache");

        private static readonly string? _steamPath;

        // Служебные AppID Steam, не являющиеся играми.
        private static readonly HashSet<uint> IgnoredAppIds = new()
        {
            228980, 1070560, 1391110, 1628350, 250820, 431960, 7
        };

        private static readonly HttpClient _httpClient = new(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(7)
        };

        // В кеше храним только публичные метаданные игры. SteamID владельца и прочие
        // данные аккаунта в файл метаданных не попадают.
        private sealed class CachedGameMetadata
        {
            public uint AppId { get; set; }
            public string Name { get; set; } = string.Empty;
            public string? HeaderImageUrl { get; set; }
            public string? ShortDescription { get; set; }
            public string? Developer { get; set; }
            public string? ReleaseDate { get; set; }
            public bool DetailsLoaded { get; set; }
            public bool IsValidGame { get; set; } = true;
            public string StoreType { get; set; } = string.Empty;
        }

        static SteamGameLoader()
        {
            Directory.CreateDirectory(CacheDir);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0 Safari/537.36");
            _steamPath = GetSteamPath();
        }

        public static string GetDirectHeaderUrl(uint appId) =>
            $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg";

        public static string GetCachedImagePath(uint appId) =>
            Path.Combine(CacheDir, $"{appId}.jpg");

        private static string GetCachedMetaPath(uint appId) =>
            Path.Combine(CacheDir, $"{appId}.json");

        /// <summary>
        /// Returns all Steam library steamapps directories, including secondary libraries.
        /// </summary>
        private static List<string> GetSteamAppsDirectories()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(_steamPath)) return result.ToList();

            try
            {
                string mainSteamApps = Path.GetFullPath(Path.Combine(_steamPath, "steamapps"));
                if (Directory.Exists(mainSteamApps)) result.Add(mainSteamApps);

                string libraryFoldersPath = Path.Combine(mainSteamApps, "libraryfolders.vdf");
                if (File.Exists(libraryFoldersPath))
                {
                    string content = File.ReadAllText(libraryFoldersPath);
                    foreach (Match match in Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string libraryRoot = match.Groups[1].Value.Replace(@"\\", @"\");
                        string steamApps = Path.GetFullPath(Path.Combine(libraryRoot, "steamapps"));
                        if (Directory.Exists(steamApps)) result.Add(steamApps);
                    }
                }
            }
            catch { }

            return result.ToList();
        }

        /// <summary>
        /// Resolves an AppID to its Steam common install directory using appmanifest files.
        /// Returns null when no manifest/install directory can be found.
        /// </summary>
        public static string? GetInstallDirectory(uint appId)
        {
            if (appId == 0) return null;

            foreach (string steamApps in GetSteamAppsDirectories())
            {
                string manifestPath = Path.Combine(steamApps, $"appmanifest_{appId}.acf");
                if (!File.Exists(manifestPath)) continue;

                try
                {
                    string manifest = File.ReadAllText(manifestPath);
                    Match installDirMatch = Regex.Match(
                        manifest,
                        "\"installdir\"\\s+\"([^\"]+)\"",
                        RegexOptions.IgnoreCase);

                    if (!installDirMatch.Success) continue;

                    string installDirectory = Path.GetFullPath(Path.Combine(steamApps, "common", installDirMatch.Groups[1].Value));
                    if (Directory.Exists(installDirectory)) return installDirectory;
                }
                catch { }
            }

            return null;
        }

        /// <summary>String AppID overload for callers that keep IDs as text.</summary>
        public static string? GetInstallDirectory(string appId)
        {
            return uint.TryParse(appId, out uint parsed) ? GetInstallDirectory(parsed) : null;
        }

        /// <summary>Convenience overload for SteamGame callers.</summary>
        public static string? GetInstallDirectory(SteamGame? game)
        {
            return game == null ? null : GetInstallDirectory(game.AppId);
        }

        /// <summary>
        /// Checks that a game's install folder exists and contains top-level entries.
        /// A shallow enumeration avoids recursively scanning every game file.
        /// </summary>
        public static bool IsManifestInstalled(string? installDirectory)
        {
            if (string.IsNullOrWhiteSpace(installDirectory)) return false;

            // Also accept an AppID string for compatibility with callers passing IDs.
            if (!Directory.Exists(installDirectory) && uint.TryParse(installDirectory, out uint appId))
                installDirectory = GetInstallDirectory(appId);

            if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
                return false;

            try
            {
                return Directory.EnumerateFileSystemEntries(installDirectory).Any();
            }
            catch { return false; }
        }

        public static bool IsManifestInstalled(uint appId)
        {
            return IsManifestInstalled(GetInstallDirectory(appId));
        }

        /// <summary>
        /// Compatibility overload used by MainWindow code that already has an AppID
        /// and a candidate directory. The directory may be the game's install folder,
        /// a Steam library root, or its steamapps folder.
        /// </summary>
        public static bool IsManifestInstalled(uint appId, string? directory)
        {
            return IsManifestInstalledWithContext(appId, directory);
        }

        /// <summary>Same as the two-argument overload, with parameters reversed.</summary>
        public static bool IsManifestInstalled(string? directory, uint appId)
        {
            return IsManifestInstalledWithContext(appId, directory);
        }

        /// <summary>Compatibility overload for callers that store AppIDs as Int32.</summary>
        public static bool IsManifestInstalled(int appId, string? directory)
        {
            return appId > 0 && IsManifestInstalledWithContext((uint)appId, directory);
        }

        /// <summary>Compatibility overload for callers that store AppIDs as text.</summary>
        public static bool IsManifestInstalled(string? first, string? second)
        {
            // Accept both (AppID, directory) and (directory, AppID).
            if (uint.TryParse(first, out uint firstId))
                return IsManifestInstalledWithContext(firstId, second);
            if (uint.TryParse(second, out uint secondId))
                return IsManifestInstalledWithContext(secondId, first);
            return false;
        }

        /// <summary>
        /// Last-resort compatibility overload. It allows older call sites with a
        /// different numeric AppID type to compile while still resolving the values.
        /// </summary>
        public static bool IsManifestInstalled(object? first, object? second)
        {
            uint? appId = TryGetAppId(first) ?? TryGetAppId(second);
            string? directory = TryGetDirectory(first) ?? TryGetDirectory(second);

            if (appId.HasValue)
                return IsManifestInstalledWithContext(appId.Value, directory);

            return directory != null && IsManifestInstalled(directory);
        }

        public static bool IsManifestInstalled(SteamGame? game)
        {
            return game != null && IsManifestInstalled(game.AppId);
        }

        private static uint? TryGetAppId(object? value)
        {
            if (value == null) return null;
            if (value is SteamGame game) return game.AppId > 0 ? game.AppId : null;
            if (value is uint uintId) return uintId > 0 ? uintId : null;
            if (value is int intId) return intId > 0 ? (uint)intId : null;
            if (value is long longId && longId > 0 && longId <= uint.MaxValue) return (uint)longId;
            if (value is string text && uint.TryParse(text, out uint parsed)) return parsed;
            return null;
        }

        private static string? TryGetDirectory(object? value)
        {
            if (value is DirectoryInfo directoryInfo) return directoryInfo.FullName;
            if (value is string text && !uint.TryParse(text, out _)) return text;
            return null;
        }

        private static bool IsManifestInstalledWithContext(uint appId, string? candidateDirectory)
        {
            if (!string.IsNullOrWhiteSpace(candidateDirectory))
            {
                try
                {
                    string candidate = Path.GetFullPath(candidateDirectory);

                    bool isSteamAppsDirectory = Path.GetFileName(candidate).Equals(
                        "steamapps", StringComparison.OrdinalIgnoreCase);
                    string nestedSteamApps = Path.Combine(candidate, "steamapps");
                    bool containsSteamAppsDirectory = Directory.Exists(nestedSteamApps);
                    string manifestInCandidate = Path.Combine(candidate, $"appmanifest_{appId}.acf");
                    bool hasManifestInCandidate = File.Exists(manifestInCandidate);

                    // If the caller passed an actual game install folder (rather than a
                    // Steam library root), checking its top-level contents is sufficient.
                    if (!isSteamAppsDirectory && !containsSteamAppsDirectory &&
                        !hasManifestInCandidate && IsDirectoryNonEmpty(candidate))
                        return true;

                    // Or it may be a Steam library root / steamapps directory.
                    string steamApps = isSteamAppsDirectory
                        ? candidate
                        : containsSteamAppsDirectory ? nestedSteamApps : candidate;

                    string manifestPath = Path.Combine(steamApps, $"appmanifest_{appId}.acf");
                    if (File.Exists(manifestPath))
                    {
                        string manifest = File.ReadAllText(manifestPath);
                        Match installDirMatch = Regex.Match(manifest,
                            @"""installdir""\s+""([^""]+)""",
                            RegexOptions.IgnoreCase);

                        if (installDirMatch.Success)
                        {
                            string gameDirectory = Path.Combine(steamApps, "common", installDirMatch.Groups[1].Value);
                            if (IsDirectoryNonEmpty(gameDirectory)) return true;
                        }
                    }
                }
                catch { }
            }

            // Use all Steam libraries discovered from libraryfolders.vdf as fallback.
            return IsManifestInstalled(GetInstallDirectory(appId));
        }

        private static bool IsDirectoryNonEmpty(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return false;
            try { return Directory.EnumerateFileSystemEntries(directory).Any(); }
            catch { return false; }
        }

        public static string? GetSteamPath()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath")?.ToString();
        }

        private const ulong SteamId64Base = 76561197960265728UL;

        private static string? GetActiveSteamId64()
        {
            if (string.IsNullOrWhiteSpace(_steamPath)) return null;
            string loginUsersPath = Path.Combine(_steamPath, "config", "loginusers.vdf");
            if (!File.Exists(loginUsersPath)) return null;

            try
            {
                string content = File.ReadAllText(loginUsersPath);
                foreach (Match match in Regex.Matches(content,
                    @"""(?<id>\d{17})""\s*\{(?<body>.*?)\n\s*\}", RegexOptions.Singleline))
                {
                    if (Regex.IsMatch(match.Groups["body"].Value,
                        @"""MostRecent""\s+""1""", RegexOptions.IgnoreCase))
                        return match.Groups["id"].Value;
                }
            }
            catch { }

            return null;
        }

        private static string? GetActiveLocalConfigPath()
        {
            if (string.IsNullOrWhiteSpace(_steamPath)) return null;
            string userdata = Path.Combine(_steamPath, "userdata");
            if (!Directory.Exists(userdata)) return null;

            string? steamId64 = GetActiveSteamId64();
            if (ulong.TryParse(steamId64, out ulong id64) && id64 >= SteamId64Base)
            {
                string accountId = (id64 - SteamId64Base).ToString();
                string candidate = Path.Combine(userdata, accountId, "config", "localconfig.vdf");
                if (File.Exists(candidate)) return candidate;
            }

            try
            {
                return Directory.GetDirectories(userdata)
                    .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                    .Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
            }
            catch { return null; }
        }

        private static bool IsForeignOwner(string ownerSteamId)
        {
            string? activeId = GetActiveSteamId64();
            return !string.IsNullOrWhiteSpace(ownerSteamId) &&
                   !string.IsNullOrWhiteSpace(activeId) &&
                   !string.Equals(ownerSteamId, activeId, StringComparison.Ordinal);
        }

        private static bool IsPlaceholderName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string value = name.Trim();
            return value.StartsWith("Игра (AppID", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("appid_", StringComparison.OrdinalIgnoreCase) ||
                   Regex.IsMatch(value, @"^AppID\s*\d+$", RegexOptions.IgnoreCase);
        }

        private static bool IsGarbageName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string n = name.Trim().ToUpperInvariant();
            return n.StartsWith("PEGI ") || n.StartsWith("ESRB ") ||
                   n == "STEAMWORKS" || n == "STEAM COMMUNITY" || n == "STEAM STORE";
        }

        private static string? SafeGetString(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out JsonElement value)) return null;
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static CachedGameMetadata? LoadCachedMetadata(uint appId)
        {
            string path = GetCachedMetaPath(appId);
            if (!File.Exists(path)) return null;

            try
            {
                // Поддерживается как DPAPI-кеш текущей версии, так и старый JSON-кеш.
                return PrivacyStorageService.LoadProtectedJson<CachedGameMetadata>(path);
            }
            catch { return null; }
        }

        private static void SaveCachedMetadata(SteamGame game)
        {
            try
            {
                var cached = new CachedGameMetadata
                {
                    AppId = game.AppId,
                    Name = game.Name ?? string.Empty,
                    HeaderImageUrl = game.HeaderImageUrl,
                    ShortDescription = game.ShortDescription,
                    Developer = game.Developer,
                    ReleaseDate = game.ReleaseDate,
                    DetailsLoaded = game.DetailsLoaded,
                    IsValidGame = game.IsValidGame,
                    StoreType = game.StoreType ?? string.Empty
                };

                PrivacyStorageService.SaveProtectedJson(GetCachedMetaPath(game.AppId), cached);
            }
            catch { }
        }

        private static void ApplyCachedMetadata(SteamGame game, CachedGameMetadata cached)
        {
            if (!string.IsNullOrWhiteSpace(cached.Name) && !IsPlaceholderName(cached.Name) && !IsGarbageName(cached.Name))
                game.Name = cached.Name;

            if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl))
                game.HeaderImageUrl = cached.HeaderImageUrl;
            if (!string.IsNullOrWhiteSpace(cached.ShortDescription))
                game.ShortDescription = cached.ShortDescription;
            if (!string.IsNullOrWhiteSpace(cached.Developer))
                game.Developer = cached.Developer;
            if (!string.IsNullOrWhiteSpace(cached.ReleaseDate))
                game.ReleaseDate = cached.ReleaseDate;

            bool validType = string.Equals(cached.StoreType, "game", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(cached.StoreType, "demo", StringComparison.OrdinalIgnoreCase);
            bool goodName = !IsPlaceholderName(cached.Name) && !IsGarbageName(cached.Name);

            if (cached.IsValidGame && cached.DetailsLoaded && validType && goodName)
            {
                game.StoreType = cached.StoreType;
                game.DetailsLoaded = cached.DetailsLoaded;
            }
            else
            {
                // Не позволяем старой записи с валидным StoreType, но заглушкой вместо
                // названия, отключить повторное определение метаданных.
                game.StoreType = string.Empty;
                game.DetailsLoaded = false;
            }

            if (!cached.IsValidGame)
                game.IsValidGame = false;
        }

        public static List<SteamGame> LoadInstalledGames()
        {
            var gamesById = new Dictionary<uint, SteamGame>();
            if (string.IsNullOrEmpty(_steamPath)) return new List<SteamGame>();

            var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                Path.GetFullPath(Path.Combine(_steamPath, "steamapps"))
            };

            string vdfPath = Path.Combine(_steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                try
                {
                    string content = File.ReadAllText(vdfPath);
                    var matches = Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"");
                    foreach (Match match in matches)
                    {
                        string path = match.Groups[1].Value.Replace(@"\\", @"\");
                        string steamapps = Path.GetFullPath(Path.Combine(path, "steamapps"));
                        if (Directory.Exists(steamapps))
                            libraryPaths.Add(steamapps);
                    }
                }
                catch { }
            }

            foreach (string lib in libraryPaths)
            {
                if (!Directory.Exists(lib)) continue;

                string[] manifests;
                try { manifests = Directory.GetFiles(lib, "appmanifest_*.acf"); }
                catch { continue; }

                foreach (string acfFile in manifests)
                {
                    try
                    {
                        string text = File.ReadAllText(acfFile);
                        Match idMatch = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"");
                        if (!idMatch.Success || !uint.TryParse(idMatch.Groups[1].Value, out uint appId))
                            continue;
                        if (IgnoredAppIds.Contains(appId)) continue;

                        Match nameMatch = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"");
                        Match stateMatch = Regex.Match(text, "\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase);
                        Match ownerMatch = Regex.Match(text, "\"LastOwner\"\\s+\"(\\d{17})\"", RegexOptions.IgnoreCase);

                        bool isInstalled;
                        if (stateMatch.Success && uint.TryParse(stateMatch.Groups[1].Value, out uint stateFlags))
                        {
                            isInstalled = (stateFlags & 4u) != 0;
                        }
                        else
                        {
                            Match installDirMatch = Regex.Match(text,
                                "\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                            isInstalled = installDirMatch.Success &&
                                Directory.Exists(Path.Combine(lib, "common", installDirMatch.Groups[1].Value));
                        }

                        string ownerSteamId = ownerMatch.Success ? ownerMatch.Groups[1].Value : string.Empty;
                        string name = nameMatch.Success
                            ? WebUtility.HtmlDecode(nameMatch.Groups[1].Value).Trim()
                            : $"Игра (AppID {appId})";
                        if (string.IsNullOrWhiteSpace(name))
                            name = $"Игра (AppID {appId})";

                        if (gamesById.TryGetValue(appId, out SteamGame? existing))
                        {
                            existing.IsInstalled |= isInstalled;
                            if (string.IsNullOrWhiteSpace(existing.OwnerSteamId) && !string.IsNullOrWhiteSpace(ownerSteamId))
                                existing.OwnerSteamId = ownerSteamId;
                            existing.IsFromOtherAccount |= IsForeignOwner(ownerSteamId);

                            if (IsPlaceholderName(existing.Name) && !IsPlaceholderName(name))
                                existing.Name = name;
                        }
                        else
                        {
                            gamesById[appId] = new SteamGame
                            {
                                AppId = appId,
                                Name = name,
                                HeaderImageUrl = GetDirectHeaderUrl(appId),
                                IsInstalled = isInstalled,
                                OwnerSteamId = ownerSteamId,
                                IsFromOtherAccount = IsForeignOwner(ownerSteamId),
                                IsValidGame = true
                            };
                        }
                    }
                    catch { }
                }
            }

            // Кеш применяется ко всем играм, включая установленные. Раньше он применялся
            // только к неустановленным, из-за чего часть установленных AppID оставалась заглушками.
            foreach (SteamGame game in gamesById.Values)
            {
                CachedGameMetadata? cached = LoadCachedMetadata(game.AppId);
                if (cached == null) continue;

                if (cached.DetailsLoaded && !string.IsNullOrWhiteSpace(cached.StoreType) &&
                    !cached.IsValidGame)
                {
                    game.IsValidGame = false;
                    continue;
                }

                ApplyCachedMetadata(game, cached);
            }

            return gamesById.Values.Where(g => g.IsValidGame).OrderBy(g => g.Name).ToList();
        }

        public static List<SteamGame> LoadAllLibraryGames()
        {
            var gamesById = LoadInstalledGames().ToDictionary(g => g.AppId);
            if (string.IsNullOrEmpty(_steamPath)) return gamesById.Values.ToList();

            string? activeConfigPath = GetActiveLocalConfigPath();
            if (string.IsNullOrWhiteSpace(activeConfigPath) || !File.Exists(activeConfigPath))
                return gamesById.Values.OrderBy(g => g.Name).ToList();

            try
            {
                string content = File.ReadAllText(activeConfigPath);
                int steamIdx = content.IndexOf("\"Steam\"", StringComparison.OrdinalIgnoreCase);
                if (steamIdx >= 0)
                {
                    int appsIdx = content.IndexOf("\"apps\"", steamIdx, StringComparison.OrdinalIgnoreCase);
                    if (appsIdx >= 0)
                    {
                        int braceStart = content.IndexOf('{', appsIdx);
                        if (braceStart >= 0)
                        {
                            string appsBlock = ExtractBalancedBlock(content, braceStart);
                            MatchCollection idMatches = Regex.Matches(appsBlock,
                                "^\\s*\"(\\d{2,9})\"\\s*\\{", RegexOptions.Multiline);

                            foreach (Match match in idMatches)
                            {
                                if (!uint.TryParse(match.Groups[1].Value, out uint appId)) continue;
                                if (appId < 10 || IgnoredAppIds.Contains(appId) || gamesById.ContainsKey(appId)) continue;

                                gamesById[appId] = new SteamGame
                                {
                                    AppId = appId,
                                    Name = $"Игра (AppID {appId})",
                                    HeaderImageUrl = GetDirectHeaderUrl(appId),
                                    IsInstalled = false,
                                    IsValidGame = true
                                };
                            }
                        }
                    }
                }
            }
            catch { }

            var invalidIds = new List<uint>();
            foreach (SteamGame game in gamesById.Values)
            {
                CachedGameMetadata? cached = LoadCachedMetadata(game.AppId);
                if (cached == null) continue;

                if (cached.DetailsLoaded && !string.IsNullOrWhiteSpace(cached.StoreType) &&
                    (cached.StoreType != "game" && cached.StoreType != "demo" || !cached.IsValidGame ||
                     (IsGarbageName(cached.Name) && !IsPlaceholderName(cached.Name))))
                {
                    invalidIds.Add(game.AppId);
                    continue;
                }

                ApplyCachedMetadata(game, cached);
            }

            foreach (uint id in invalidIds)
                gamesById.Remove(id);

            return gamesById.Values.Where(g => g.IsValidGame).OrderBy(g => g.Name).ToList();
        }

        private static string ExtractBalancedBlock(string text, int startBraceIndex)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;

            for (int i = startBraceIndex; i < text.Length; i++)
            {
                char ch = text[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (ch == '\\') escaped = true;
                    else if (ch == '"') inString = false;
                    continue;
                }

                if (ch == '"') inString = true;
                else if (ch == '{') depth++;
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0)
                        return text.Substring(startBraceIndex, i - startBraceIndex + 1);
                }
            }

            return string.Empty;
        }

        private static string CleanHtmlText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string text = Regex.Replace(value, "<[^>]+>", " ");
            text = WebUtility.HtmlDecode(text);
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text;
        }

        private static string? ExtractNameFromHtml(string html, bool storePage)
        {
            if (string.IsNullOrWhiteSpace(html)) return null;

            string[] patterns =
            {
                @"<div[^>]*class=[""'][^""']*apphub_AppName[^""']*[""'][^>]*>(.*?)</div>",
                @"<meta[^>]*property=[""']og:title[""'][^>]*content=[""']([^""']+)[""'][^>]*>",
                @"<meta[^>]*content=[""']([^""']+)[""'][^>]*property=[""']og:title[""'][^>]*>",
                @"<title[^>]*>(.*?)</title>"
            };

            foreach (string pattern in patterns)
            {
                Match match = Regex.Match(html, pattern,
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!match.Success) continue;

                string candidate = CleanHtmlText(match.Groups[1].Value);
                if (storePage)
                {
                    candidate = Regex.Replace(candidate, @"\s+on Steam$", string.Empty,
                        RegexOptions.IgnoreCase).Trim();
                    candidate = Regex.Replace(candidate, @"^Save\s+\d+%\s+on\s+", string.Empty,
                        RegexOptions.IgnoreCase).Trim();
                }
                else
                {
                    candidate = Regex.Replace(candidate, @"\s*::\s*Steam Community.*$", string.Empty,
                        RegexOptions.IgnoreCase).Trim();
                    candidate = Regex.Replace(candidate, @"^Achievements for\s+", string.Empty,
                        RegexOptions.IgnoreCase).Trim();
                }

                if (IsPlaceholderName(candidate) || IsGarbageName(candidate)) continue;
                if (candidate.Contains("Page not found", StringComparison.OrdinalIgnoreCase) ||
                    candidate.Contains("Access Denied", StringComparison.OrdinalIgnoreCase) ||
                    candidate.Contains("Sign In", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (candidate.Length > 160) candidate = candidate[..160].Trim();
                if (candidate.Length >= 2) return candidate;
            }

            return null;
        }

        private static async Task<string?> TryFetchPageNameAsync(string url, bool storePage, CancellationToken ct)
        {
            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode) return null;
                string html = await response.Content.ReadAsStringAsync(ct);
                return ExtractNameFromHtml(html, storePage);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string?> TryFetchNameFromCommunityXmlAsync(uint appId, CancellationToken ct)
        {
            try
            {
                string url = $"https://steamcommunity.com/stats/{appId}/achievements/?xml=1";
                using HttpResponseMessage response = await _httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode) return null;

                string xml = await response.Content.ReadAsStringAsync(ct);
                XDocument doc = XDocument.Parse(xml);
                string? gameName = doc.Descendants()
                    .FirstOrDefault(x => string.Equals(x.Name.LocalName, "gameName", StringComparison.OrdinalIgnoreCase))?
                    .Value;

                string cleaned = CleanHtmlText(gameName);
                return !IsPlaceholderName(cleaned) && !IsGarbageName(cleaned) ? cleaned : null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string?> TryFetchFallbackNameAsync(uint appId, CancellationToken ct)
        {
            // 1. Публичная страница магазина (в том числе для приложений, которые не
            // отдаются через appdetails API).
            string? name = await TryFetchPageNameAsync(
                $"https://store.steampowered.com/app/{appId}/?l=english&cc=us", true, ct);
            if (!string.IsNullOrWhiteSpace(name)) return name;

            // 2. Публичная страница сообщества.
            name = await TryFetchPageNameAsync(
                $"https://steamcommunity.com/app/{appId}/?l=english", false, ct);
            if (!string.IsNullOrWhiteSpace(name)) return name;

            // 3. XML-страница достижений может содержать gameName, даже если Store API
            // не возвращает объект data.
            return await TryFetchNameFromCommunityXmlAsync(appId, ct);
        }

        private static bool TryApplyStoreApiData(SteamGame game, JsonElement dataNode)
        {
            string? type = SafeGetString(dataNode, "type")?.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(type))
            {
                game.StoreType = type;
                if (type != "game" && type != "demo")
                {
                    game.IsValidGame = false;
                    game.DetailsLoaded = true;
                    SaveCachedMetadata(game);
                    return false;
                }
            }

            string? fetchedName = SafeGetString(dataNode, "name");
            if (!string.IsNullOrWhiteSpace(fetchedName))
            {
                fetchedName = WebUtility.HtmlDecode(fetchedName).Trim();
                if (!IsPlaceholderName(fetchedName) && !IsGarbageName(fetchedName))
                    game.Name = fetchedName;
            }

            string? image = SafeGetString(dataNode, "header_image");
            if (!string.IsNullOrWhiteSpace(image))
                game.HeaderImageUrl = image;

            string? description = SafeGetString(dataNode, "short_description");
            if (!string.IsNullOrWhiteSpace(description))
                game.ShortDescription = CleanHtmlText(description);

            if (dataNode.TryGetProperty("developers", out JsonElement developers) &&
                developers.ValueKind == JsonValueKind.Array && developers.GetArrayLength() > 0)
            {
                string? developer = developers[0].ValueKind == JsonValueKind.String
                    ? developers[0].GetString()
                    : null;
                if (!string.IsNullOrWhiteSpace(developer))
                    game.Developer = developer;
            }

            if (dataNode.TryGetProperty("release_date", out JsonElement releaseDate) &&
                releaseDate.ValueKind == JsonValueKind.Object)
            {
                string? date = SafeGetString(releaseDate, "date");
                if (!string.IsNullOrWhiteSpace(date))
                    game.ReleaseDate = date;
            }

            bool validType = game.StoreType == "game" || game.StoreType == "demo";
            bool hasName = !IsPlaceholderName(game.Name) && !IsGarbageName(game.Name);

            if (validType && hasName)
            {
                game.IsValidGame = true;
                game.DetailsLoaded = true;
                SaveCachedMetadata(game);
                return true;
            }

            return false;
        }

        public static async Task FetchGameDetailsAsync(SteamGame game, CancellationToken cancellationToken = default)
        {
            if (game == null || game.AppId == 0) return;
            if (game.DetailsLoaded && !string.IsNullOrWhiteSpace(game.StoreType) &&
                !IsPlaceholderName(game.Name) && !IsGarbageName(game.Name))
                return;

            cancellationToken.ThrowIfCancellationRequested();

            CachedGameMetadata? cached = LoadCachedMetadata(game.AppId);
            if (cached != null)
            {
                if (cached.DetailsLoaded && !string.IsNullOrWhiteSpace(cached.StoreType) &&
                    cached.StoreType != "game" && cached.StoreType != "demo" && !IsPlaceholderName(cached.Name))
                {
                    game.IsValidGame = false;
                    game.StoreType = cached.StoreType;
                    game.DetailsLoaded = true;
                    return;
                }

                // Берём имя/описание из частичного кеша, но не прекращаем запрос, пока
                // у игры нет одновременно нормального названия и известного типа.
                ApplyCachedMetadata(game, cached);
            }

            bool storeApiAnswered = false;
            string[] apiUrls =
            {
                $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&cc=ru&l=russian",
                $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&cc=us&l=english"
            };

            foreach (string url in apiUrls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    using HttpResponseMessage response = await _httpClient.GetAsync(url, cancellationToken);
                    if (!response.IsSuccessStatusCode) continue;

                    string json = await response.Content.ReadAsStringAsync(cancellationToken);
                    using JsonDocument doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty(game.AppId.ToString(), out JsonElement appNode))
                        continue;
                    if (!appNode.TryGetProperty("success", out JsonElement successNode) ||
                        successNode.ValueKind != JsonValueKind.True)
                        continue;
                    if (!appNode.TryGetProperty("data", out JsonElement dataNode) ||
                        dataNode.ValueKind != JsonValueKind.Object)
                        continue;

                    storeApiAnswered = true;
                    bool completed = TryApplyStoreApiData(game, dataNode);
                    if (!game.IsValidGame) return;
                    if (completed) return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // Один язык/регион может не сработать. Пробуем следующий источник.
                }
            }

            // Если имя уже есть из appmanifest или старого кеша, не заменяем его заглушкой.
            // Но когда имени нет, пробуем независимые официальные страницы Steam.
            if (IsPlaceholderName(game.Name) || IsGarbageName(game.Name))
            {
                string? fallbackName = await TryFetchFallbackNameAsync(game.AppId, cancellationToken);
                if (!string.IsNullOrWhiteSpace(fallbackName))
                    game.Name = fallbackName;
            }

            bool hasUsableName = !IsPlaceholderName(game.Name) && !IsGarbageName(game.Name);
            bool hasKnownType = game.StoreType == "game" || game.StoreType == "demo";

            if (hasUsableName)
            {
                game.IsValidGame = true;
                // Если Store API не подтвердил тип, не помечаем DetailsLoaded=true:
                // при следующем запуске Steam сможет повторно классифицировать AppID.
                game.DetailsLoaded = hasKnownType;
                SaveCachedMetadata(game);
            }
            else if (!storeApiAnswered)
            {
                // Ошибка сети или временный отказ Steam не означает, что AppID невалиден.
                game.DetailsLoaded = false;
            }
        }

        private static byte[]? TryLoadFromLocalSteamCache(uint appId)
        {
            if (string.IsNullOrEmpty(_steamPath)) return null;

            string libCacheDir = Path.Combine(_steamPath, "appcache", "librarycache");
            if (!Directory.Exists(libCacheDir)) return null;

            string[] candidates =
            {
                Path.Combine(libCacheDir, $"{appId}_header.jpg"),
                Path.Combine(libCacheDir, $"{appId}_library_hero.jpg"),
                Path.Combine(libCacheDir, $"{appId}_library_600x900.jpg"),
                Path.Combine(libCacheDir, $"{appId}", "header.jpg"),
                Path.Combine(libCacheDir, $"{appId}", "library_hero.jpg")
            };

            foreach (string path in candidates)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    if (bytes.Length > 1024) return bytes;
                }
                catch { }
            }

            return null;
        }

        public static async Task<byte[]?> DownloadImageBytesAsync(uint appId, string? apiHeaderUrl = null)
        {
            byte[]? localSteamBytes = TryLoadFromLocalSteamCache(appId);
            if (localSteamBytes != null)
                return localSteamBytes;

            string cachePath = GetCachedImagePath(appId);
            if (File.Exists(cachePath))
            {
                try
                {
                    byte[] cachedBytes = await File.ReadAllBytesAsync(cachePath);
                    if (cachedBytes.Length > 1024)
                        return cachedBytes;
                    File.Delete(cachePath);
                }
                catch { }
            }

            var urlsToTry = new List<string>();
            if (!string.IsNullOrWhiteSpace(apiHeaderUrl))
                urlsToTry.Add(apiHeaderUrl);

            urlsToTry.Add($"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg");
            urlsToTry.Add($"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg");
            urlsToTry.Add($"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/header.jpg");
            urlsToTry.Add($"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/capsule_616x353.jpg");

            foreach (string url in urlsToTry.Distinct())
            {
                try
                {
                    using HttpResponseMessage response = await _httpClient.GetAsync(url);
                    if (!response.IsSuccessStatusCode) continue;

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync();
                    if (bytes.Length <= 1024) continue;

                    try { await File.WriteAllBytesAsync(cachePath, bytes); } catch { }
                    return bytes;
                }
                catch { }
            }

            return null;
        }
    }
}
