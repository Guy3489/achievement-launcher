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
using System.Threading.Tasks;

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
        private bool _isValidGame = true;
        private bool _hasLicense = true;
        private string _licenseReason = string.Empty;
        private bool _isFromOtherAccount;
        private string _ownerSteamId = string.Empty;
        private string _storeType = string.Empty;

        public uint AppId { get => _appId; set => SetField(ref _appId, value); }
        public string Name { get => _name; set => SetField(ref _name, value); }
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
        public bool IsFromOtherAccount
        {
            get => _isFromOtherAccount;
            set
            {
                if (!SetField(ref _isFromOtherAccount, value)) return;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LibraryStatusText)));
            }
        }
        public string OwnerSteamId { get => _ownerSteamId; set => SetField(ref _ownerSteamId, value); }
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
        public string LicenseReason { get => _licenseReason; set => SetField(ref _licenseReason, value); }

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

        // Служебные AppID Steam
        private static readonly HashSet<uint> IgnoredAppIds = new()
        {
            228980, 1070560, 1391110, 1628350, 250820, 431960, 7
        };

        private static readonly HttpClient _httpClient = new(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(4)
        };

        static SteamGameLoader()
        {
            Directory.CreateDirectory(CacheDir);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            _steamPath = GetSteamPath();
        }

        public static string GetDirectHeaderUrl(uint appId) =>
            $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg";

        public static string GetCachedImagePath(uint appId) =>
            Path.Combine(CacheDir, $"{appId}.jpg");

        private static string GetCachedMetaPath(uint appId) =>
            Path.Combine(CacheDir, $"{appId}.json");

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
                foreach (Match match in Regex.Matches(content, @"""(?<id>\d{17})""\s*\{(?<body>.*?)\n\s*\}", RegexOptions.Singleline))
                {
                    if (Regex.IsMatch(match.Groups["body"].Value, @"""MostRecent""\s+""1""", RegexOptions.IgnoreCase))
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

            return Directory.GetDirectories(userdata)
                .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        private static bool IsForeignOwner(string ownerSteamId)
        {
            string? activeId = GetActiveSteamId64();
            return !string.IsNullOrWhiteSpace(ownerSteamId) &&
                   !string.IsNullOrWhiteSpace(activeId) &&
                   !string.Equals(ownerSteamId, activeId, StringComparison.Ordinal);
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

            foreach (var lib in libraryPaths)
            {
                if (!Directory.Exists(lib)) continue;

                foreach (var acfFile in Directory.GetFiles(lib, "appmanifest_*.acf"))
                {
                    try
                    {
                        string text = File.ReadAllText(acfFile);
                        var idMatch = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"");
                        var nameMatch = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"");
                        var stateMatch = Regex.Match(text, "\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase);
                        var ownerMatch = Regex.Match(text, "\"LastOwner\"\\s+\"(\\d{17})\"", RegexOptions.IgnoreCase);

                        if (idMatch.Success && uint.TryParse(idMatch.Groups[1].Value, out uint appId))
                        {
                            if (IgnoredAppIds.Contains(appId)) continue;

                            // StateFlags bit 4 is the installed-content flag. A manifest can
                            // exist while a game is only queued/downloading, so a missing or
                            // malformed flag must not inflate the installed counter.
                            bool isInstalled;
                            if (stateMatch.Success && uint.TryParse(stateMatch.Groups[1].Value, out uint stateFlags))
                            {
                                isInstalled = (stateFlags & 4u) != 0;
                            }
                            else
                            {
                                // Older manifests may omit StateFlags. Fall back to the
                                // actual install directory instead of assuming installation.
                                var installDirMatch = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                                isInstalled = installDirMatch.Success &&
                                    Directory.Exists(Path.Combine(lib, "common", installDirMatch.Groups[1].Value));
                            }

                            string ownerSteamId = ownerMatch.Success ? ownerMatch.Groups[1].Value : string.Empty;
                            string name = nameMatch.Success ? nameMatch.Groups[1].Value : $"Игра (AppID {appId})";
                            if (gamesById.TryGetValue(appId, out var existing))
                            {
                                existing.IsInstalled |= isInstalled;
                                if (string.IsNullOrWhiteSpace(existing.OwnerSteamId) && !string.IsNullOrWhiteSpace(ownerSteamId))
                                    existing.OwnerSteamId = ownerSteamId;
                                existing.IsFromOtherAccount |= IsForeignOwner(ownerSteamId);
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
                    }
                    catch { }
                }
            }

            return gamesById.Values.OrderBy(g => g.Name).ToList();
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

                // Ищем ТОЛЬКО секцию "apps" с реальными играми (сразу после "Steam" -> "apps")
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
                            var idMatches = Regex.Matches(appsBlock, "^\\s*\"(\\d{2,9})\"\\s*\\{", RegexOptions.Multiline);

                            foreach (Match match in idMatches)
                            {
                                if (!uint.TryParse(match.Groups[1].Value, out uint appId)) continue;
                                // Отсекаем мелкие служебные ID (вроде 7 = PEGI/Steam Client)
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

            // Оставляем AppID без кешированного имени: иначе библиотека искусственно уменьшается.
            var invalidIds = new List<uint>();
            foreach (var game in gamesById.Values.Where(g => !g.IsInstalled))
            {
                string metaPath = GetCachedMetaPath(game.AppId);
                if (!File.Exists(metaPath)) continue;
                try
                {
                    var cached = JsonSerializer.Deserialize<SteamGame>(File.ReadAllText(metaPath));
                    if (cached == null) continue;

                    bool placeholderName = cached.Name?.StartsWith("appid_", StringComparison.OrdinalIgnoreCase) == true;
                    if (cached.DetailsLoaded && !string.IsNullOrWhiteSpace(cached.StoreType) &&
                        (cached.StoreType != "game" && cached.StoreType != "demo" || !cached.IsValidGame ||
                         (IsGarbageName(cached.Name) && !placeholderName)))
                    {
                        invalidIds.Add(game.AppId);
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(cached.StoreType))
                        game.StoreType = cached.StoreType;
                    if (!string.IsNullOrWhiteSpace(cached.Name) && !placeholderName)
                        game.Name = cached.Name;
                    game.ShortDescription = cached.ShortDescription;
                    game.Developer = cached.Developer;
                    game.ReleaseDate = cached.ReleaseDate;
                    if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl))
                        game.HeaderImageUrl = cached.HeaderImageUrl;
                    // Cached metadata from older versions did not contain StoreType.
                    // Re-query those records so Demo entries can be classified correctly.
                    game.DetailsLoaded = cached.DetailsLoaded && !placeholderName && !string.IsNullOrWhiteSpace(cached.StoreType);
                }
                catch { }
            }

            foreach (var id in invalidIds)
                gamesById.Remove(id);

            return gamesById.Values.OrderBy(g => g.Name).ToList();
        }

        private static string ExtractBalancedBlock(string text, int startBraceIndex)
        {
            int depth = 0;
            for (int i = startBraceIndex; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}')
                {
                    depth--;
                    if (depth == 0)
                        return text.Substring(startBraceIndex, i - startBraceIndex + 1);
                }
            }
            return string.Empty;
        }

        private static bool IsGarbageName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string n = name.Trim().ToUpperInvariant();
            return n.StartsWith("PEGI ") || n.StartsWith("ESRB ") || n == "STEAMWORKS";
        }

        public static async Task FetchGameDetailsAsync(SteamGame game, System.Threading.CancellationToken cancellationToken = default)
        {
            if (game.DetailsLoaded && !string.IsNullOrWhiteSpace(game.StoreType)) return;

            string metaPath = GetCachedMetaPath(game.AppId);
            if (File.Exists(metaPath))
            {
                try
                {
                    string cachedJson = await File.ReadAllTextAsync(metaPath);
                    var cached = JsonSerializer.Deserialize<SteamGame>(cachedJson);
                    if (cached != null)
                    {
                        bool placeholderName = cached.Name?.StartsWith("appid_", StringComparison.OrdinalIgnoreCase) == true;
                        if (cached.DetailsLoaded && !string.IsNullOrWhiteSpace(cached.StoreType) &&
                            (cached.StoreType != "game" && cached.StoreType != "demo" || !cached.IsValidGame ||
                             (IsGarbageName(cached.Name) && !placeholderName)))
                        {
                            game.IsValidGame = false;
                            game.StoreType = cached.StoreType;
                            game.DetailsLoaded = true;
                            return;
                        }

                        if (cached.DetailsLoaded && !placeholderName && !string.IsNullOrWhiteSpace(cached.Name) &&
                            !string.IsNullOrWhiteSpace(cached.StoreType))
                        {
                            game.StoreType = cached.StoreType;
                            game.Name = cached.Name;
                            game.ShortDescription = cached.ShortDescription;
                            game.Developer = cached.Developer;
                            game.ReleaseDate = cached.ReleaseDate;
                            if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl))
                                game.HeaderImageUrl = cached.HeaderImageUrl;
                            game.DetailsLoaded = true;
                            return;
                        }
                    }
                }
                catch { }
            }

            try
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&l=russian";
                string json = await _httpClient.GetStringAsync(url, cancellationToken);

                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty(game.AppId.ToString(), out var appNode)) return;
                if (!appNode.TryGetProperty("success", out var successNode) || !successNode.GetBoolean())
                {
                    // A failed Store lookup is not proof that the app is invalid.
                    // Keep it in the local library and allow a later retry.
                    return;
                }
                if (!appNode.TryGetProperty("data", out var dataNode)) return;

                // Жёсткий фильтр: оставляем ТОЛЬКО реальные игры и демки
                if (dataNode.TryGetProperty("type", out var typeNode))
                {
                    string type = typeNode.GetString()?.ToLowerInvariant() ?? "";
                    game.StoreType = type;
                    if (type != "game" && type != "demo")
                    {
                        game.IsValidGame = false;
                        game.DetailsLoaded = true;
                        try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game)); } catch { }
                        return;
                    }
                }

                string fetchedName = dataNode.TryGetProperty("name", out var nameNode)
                    ? (nameNode.GetString() ?? game.Name)
                    : game.Name;

                if (IsGarbageName(fetchedName))
                {
                    game.IsValidGame = false;
                    game.DetailsLoaded = true;
                    try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game)); } catch { }
                    return;
                }

                game.Name = fetchedName;

                if (dataNode.TryGetProperty("header_image", out var imgNode))
                    game.HeaderImageUrl = imgNode.GetString() ?? game.HeaderImageUrl;

                if (dataNode.TryGetProperty("short_description", out var descNode))
                    game.ShortDescription = Regex.Replace(descNode.GetString() ?? "", "<.*?>", string.Empty);

                if (dataNode.TryGetProperty("developers", out var devNode) && devNode.GetArrayLength() > 0)
                    game.Developer = devNode[0].GetString();

                if (dataNode.TryGetProperty("release_date", out var relNode) &&
                    relNode.TryGetProperty("date", out var dateNode))
                    game.ReleaseDate = dateNode.GetString();

                game.IsValidGame = true;
                game.DetailsLoaded = true;

                try
                {
                    await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game), cancellationToken);
                }
                catch { }
            }
            catch { }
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

            foreach (var path in candidates)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    if (bytes.Length > 1024) return bytes;
                }
                catch { }
            }

            return null;
        }

        public static async Task<byte[]?> DownloadImageBytesAsync(uint appId, string? apiHeaderUrl = null)
        {
            var localSteamBytes = TryLoadFromLocalSteamCache(appId);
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

            foreach (var url in urlsToTry.Distinct())
            {
                try
                {
                    using var response = await _httpClient.GetAsync(url);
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