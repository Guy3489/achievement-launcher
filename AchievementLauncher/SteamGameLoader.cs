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

    public sealed record SteamOwnedGamesResult(bool Success, int GameCount, List<SteamGame> Games, string Message);

    public static class SteamGameLoader
    {
        private static readonly string CacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher", "cache");
        private static readonly string AppListCachePath = Path.Combine(CacheDir, "steam_app_names.json");
        private static readonly SemaphoreSlim AppListGate = new(1, 1);
        private static Dictionary<uint, string>? _appNames;
        private static DateTime _appNamesLoadedUtc;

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
            Timeout = TimeSpan.FromSeconds(30)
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

        /// <summary>
        /// A Steam appmanifest can remain after an uninstall or an interrupted download.
        /// Treat a game as installed only when Steam marks its content as installed and
        /// the corresponding install directory actually contains files.
        /// </summary>
        public static bool IsManifestInstalled(string manifestPath, string steamAppsPath)
        {
            try
            {
                if (!File.Exists(manifestPath)) return false;

                string content = File.ReadAllText(manifestPath);
                var stateMatch = Regex.Match(content, "\\\"StateFlags\\\"\\s+\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                if (stateMatch.Success && uint.TryParse(stateMatch.Groups[1].Value, out uint stateFlags))
                {
                    if ((stateFlags & 4u) == 0) return false;
                }
                else if (stateMatch.Success)
                {
                    return false;
                }

                var installDirMatch = Regex.Match(content, "\\\"installdir\\\"\\s+\\\"([^\\\"]+)\\\"", RegexOptions.IgnoreCase);
                if (!installDirMatch.Success) return false;

                string commonRoot = Path.GetFullPath(Path.Combine(steamAppsPath, "common"));
                string installPath = Path.GetFullPath(Path.Combine(commonRoot, installDirMatch.Groups[1].Value));
                string safePrefix = commonRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!installPath.StartsWith(safePrefix, StringComparison.OrdinalIgnoreCase)) return false;
                if (!Directory.Exists(installPath)) return false;

                // An empty leftover folder is not an installation.
                return Directory.EnumerateFiles(installPath, "*", SearchOption.AllDirectories).Take(1).Any();
            }
            catch
            {
                return false;
            }
        }

        private const ulong SteamId64Base = 76561197960265728UL;

        public static string? GetActiveSteamId64()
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

        public static async Task<SteamOwnedGamesResult> LoadOwnedGamesAsync(
            string apiKey,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                return new SteamOwnedGamesResult(false, 0, new List<SteamGame>(), "Ключ Steam Web API не задан.");

            string? steamId64 = GetActiveSteamId64();
            if (string.IsNullOrWhiteSpace(steamId64))
                return new SteamOwnedGamesResult(false, 0, new List<SteamGame>(), "Не удалось определить активный Steam-аккаунт.");

            try
            {
                string url =
                    "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/" +
                    $"?key={Uri.EscapeDataString(apiKey.Trim())}" +
                    $"&steamid={Uri.EscapeDataString(steamId64)}" +
                    "&include_appinfo=1&include_played_free_games=1&format=json";

                using var response = await _httpClient.GetAsync(
                    url,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

                if (!document.RootElement.TryGetProperty("response", out var responseNode) ||
                    !responseNode.TryGetProperty("games", out var gamesNode) ||
                    gamesNode.ValueKind != JsonValueKind.Array)
                {
                    return new SteamOwnedGamesResult(
                        false, 0, new List<SteamGame>(),
                        "Steam не вернул список игр. Проверьте ключ API и настройку приватности «Сведения об играх».");
                }

                int reportedCount = responseNode.TryGetProperty("game_count", out var countNode) &&
                    countNode.TryGetInt32(out int parsedCount)
                        ? parsedCount
                        : gamesNode.GetArrayLength();

                var games = new List<SteamGame>(gamesNode.GetArrayLength());
                foreach (var node in gamesNode.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!node.TryGetProperty("appid", out var idNode) ||
                        !idNode.TryGetUInt32(out uint appId) ||
                        appId == 0 ||
                        IgnoredAppIds.Contains(appId))
                        continue;

                    string? name = node.TryGetProperty("name", out var nameNode)
                        ? nameNode.GetString()?.Trim()
                        : null;

                    bool hasName = !string.IsNullOrWhiteSpace(name);
                    games.Add(new SteamGame
                    {
                        AppId = appId,
                        Name = hasName ? name! : $"Игра (AppID {appId})",
                        HeaderImageUrl = GetDirectHeaderUrl(appId),
                        StoreType = hasName ? "game" : string.Empty,
                        DetailsLoaded = hasName,
                        IsInstalled = false,
                        IsValidGame = true
                    });
                }

                return new SteamOwnedGamesResult(
                    true,
                    Math.Max(reportedCount, games.Count),
                    games,
                    $"Steam вернул {games.Count} игр аккаунта.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException)
            {
                return new SteamOwnedGamesResult(
                    false, 0, new List<SteamGame>(),
                    "Не удалось получить библиотеку из Steam. Проверьте интернет, ключ API и приватность профиля.");
            }
            catch (JsonException)
            {
                return new SteamOwnedGamesResult(
                    false, 0, new List<SteamGame>(),
                    "Steam вернул данные библиотеки в неизвестном формате.");
            }
            catch
            {
                return new SteamOwnedGamesResult(
                    false, 0, new List<SteamGame>(),
                    "Не удалось загрузить полный список игр Steam.");
            }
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
                        var ownerMatch = Regex.Match(text, "\"LastOwner\"\\s+\"(\\d{17})\"", RegexOptions.IgnoreCase);

                        if (idMatch.Success && uint.TryParse(idMatch.Groups[1].Value, out uint appId))
                        {
                            if (IgnoredAppIds.Contains(appId)) continue;

                            bool isInstalled = IsManifestInstalled(acfFile, lib);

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

        private static bool IsPlaceholderName(string? name) =>
            string.IsNullOrWhiteSpace(name) ||
            name.StartsWith("appid_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Игра (AppID ", StringComparison.OrdinalIgnoreCase);

        private static async Task ApplyGlobalAppNameFallbackAsync(SteamGame game, CancellationToken cancellationToken)
        {
            if (!IsPlaceholderName(game.Name)) return;

            try
            {
                Dictionary<uint, string> names = await GetGlobalAppNamesAsync(cancellationToken);
                if (names.TryGetValue(game.AppId, out string? name) && !string.IsNullOrWhiteSpace(name) && !IsGarbageName(name))
                    game.Name = name;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch { }
        }

        private static async Task<Dictionary<uint, string>> GetGlobalAppNamesAsync(CancellationToken cancellationToken)
        {
            if (_appNames != null && DateTime.UtcNow - _appNamesLoadedUtc < TimeSpan.FromHours(24))
                return _appNames;

            await AppListGate.WaitAsync(cancellationToken);
            try
            {
                if (_appNames != null && DateTime.UtcNow - _appNamesLoadedUtc < TimeSpan.FromHours(24))
                    return _appNames;

                Dictionary<uint, string>? cached = null;
                DateTime cacheWriteUtc = DateTime.MinValue;
                if (File.Exists(AppListCachePath))
                {
                    try
                    {
                        cacheWriteUtc = File.GetLastWriteTimeUtc(AppListCachePath);
                        cached = JsonSerializer.Deserialize<Dictionary<uint, string>>(
                            await File.ReadAllTextAsync(AppListCachePath, cancellationToken));
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch { }
                }

                if (cached is { Count: > 0 } && cacheWriteUtc >= DateTime.UtcNow.AddDays(-7))
                {
                    _appNames = cached;
                    _appNamesLoadedUtc = DateTime.UtcNow;
                    return _appNames;
                }

                try
                {
                    using var response = await _httpClient.GetAsync(
                        "https://api.steampowered.com/ISteamApps/GetAppList/v2/",
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken);
                    response.EnsureSuccessStatusCode();
                    await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                    using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

                    if (document.RootElement.TryGetProperty("applist", out var appList) &&
                        appList.TryGetProperty("apps", out var apps) && apps.ValueKind == JsonValueKind.Array)
                    {
                        var names = new Dictionary<uint, string>();
                        foreach (var app in apps.EnumerateArray())
                        {
                            if (!app.TryGetProperty("appid", out var idNode) || !idNode.TryGetUInt32(out uint id) || id == 0)
                                continue;
                            if (!app.TryGetProperty("name", out var nameNode)) continue;
                            string? name = nameNode.GetString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(name)) names[id] = name;
                        }

                        if (names.Count > 0)
                        {
                            Directory.CreateDirectory(CacheDir);
                            await File.WriteAllTextAsync(AppListCachePath, JsonSerializer.Serialize(names), cancellationToken);
                            _appNames = names;
                            _appNamesLoadedUtc = DateTime.UtcNow;
                            return _appNames;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch { }

                // A stale cache is still more useful than replacing all titles with AppIDs.
                _appNames = cached ?? new Dictionary<uint, string>();
                _appNamesLoadedUtc = cached is { Count: > 0 }
                    ? DateTime.UtcNow
                    : DateTime.UtcNow.AddMinutes(-55);
                return _appNames;
            }
            finally
            {
                AppListGate.Release();
            }
        }

        public static async Task FetchGameDetailsAsync(SteamGame game, CancellationToken cancellationToken = default)
        {
            if (game.DetailsLoaded && !string.IsNullOrWhiteSpace(game.StoreType)) return;

            string metaPath = GetCachedMetaPath(game.AppId);
            if (File.Exists(metaPath))
            {
                try
                {
                    string cachedJson = await File.ReadAllTextAsync(metaPath, cancellationToken);
                    var cached = JsonSerializer.Deserialize<SteamGame>(cachedJson);
                    if (cached != null)
                    {
                        bool placeholderName = IsPlaceholderName(cached.Name);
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
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch { }
            }

            try
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&l=russian";
                string json = await _httpClient.GetStringAsync(url, cancellationToken);

                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty(game.AppId.ToString(), out var appNode) ||
                    !appNode.TryGetProperty("success", out var successNode) || !successNode.GetBoolean() ||
                    !appNode.TryGetProperty("data", out var dataNode))
                {
                    await ApplyGlobalAppNameFallbackAsync(game, cancellationToken);
                    return;
                }

                if (dataNode.TryGetProperty("type", out var typeNode))
                {
                    string type = typeNode.GetString()?.ToLowerInvariant() ?? "";
                    game.StoreType = type;
                    if (type != "game" && type != "demo")
                    {
                        game.IsValidGame = false;
                        game.DetailsLoaded = true;
                        try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game), cancellationToken); } catch { }
                        return;
                    }
                }

                string fetchedName = dataNode.TryGetProperty("name", out var nameNode)
                    ? (nameNode.GetString() ?? game.Name)
                    : game.Name;

                if (IsGarbageName(fetchedName))
                {
                    await ApplyGlobalAppNameFallbackAsync(game, cancellationToken);
                    fetchedName = game.Name;
                    if (IsGarbageName(fetchedName))
                    {
                        game.IsValidGame = false;
                        game.DetailsLoaded = true;
                        try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game), cancellationToken); } catch { }
                        return;
                    }
                }

                game.Name = fetchedName;

                if (dataNode.TryGetProperty("header_image", out var imgNode))
                    game.HeaderImageUrl = imgNode.GetString() ?? game.HeaderImageUrl;

                if (dataNode.TryGetProperty("short_description", out var descNode))
                    game.ShortDescription = Regex.Replace(descNode.GetString() ?? "", "<.*?>", string.Empty);

                if (dataNode.TryGetProperty("developers", out var devNode) && devNode.ValueKind == JsonValueKind.Array && devNode.GetArrayLength() > 0)
                    game.Developer = devNode[0].GetString();

                if (dataNode.TryGetProperty("release_date", out var relNode) &&
                    relNode.TryGetProperty("date", out var dateNode))
                    game.ReleaseDate = dateNode.GetString();

                game.IsValidGame = true;
                game.DetailsLoaded = true;

                try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game), cancellationToken); }
                catch { }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                await ApplyGlobalAppNameFallbackAsync(game, cancellationToken);
            }
        }
    }
}