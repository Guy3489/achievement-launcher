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
        internal uint ParentStoreId { get; set; }
        internal uint DescriptionAppId => IsDemo && ParentStoreId != 0 ? ParentStoreId : AppId;
        internal Task<CatalogEntry?>? CatalogLookup { get; set; }
        internal string? InstallFolder { get; set; }
        internal Dictionary<string, string>? StoreFacts { get; set; }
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
            set
            {
                if (SetField(ref _isRunning, value))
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
        public string LibraryStatusText => IsRunning ? (UiLanguage.UseCatalog ? UiLanguage.Text("●  Playing now") : "●  Сейчас в игре") : IsFromOtherAccount ? (UiLanguage.UseCatalog ? UiLanguage.Text("Shared library") : "Общая библиотека") :
            IsDemo ? (UiLanguage.UseCatalog ? UiLanguage.Text("Demo") : "Демо-версия") : IsInstalled ? (UiLanguage.UseCatalog ? UiLanguage.Text("Installed") : "Установлена") : (UiLanguage.UseCatalog ? UiLanguage.Text("Not installed") : "Не установлена");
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

        private static string? _steamPath;

        // Служебные AppID Steam, не являющиеся играми.
        internal static readonly HashSet<uint> IgnoredAppIds = new()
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
            public uint ParentStoreId { get; set; }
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
            try { Directory.CreateDirectory(CacheDir); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
        internal static List<string> GetSteamAppsDirectories(string? root)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(root)) return result.ToList();

            string main = Path.Combine(root, "steamapps");
            if (Directory.Exists(main)) result.Add(main);
            foreach (string folder in new[] { main, Path.Combine(root, "config") })
            {
                string vdf = Path.Combine(folder, "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    // Older library files use numeric keys. Ignore numeric app sizes.
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf),
                        @"""(?:path|\d+)""\s+""([^""]+)""", RegexOptions.IgnoreCase))
                    {
                        string path = m.Groups[1].Value.Replace(@"\\", @"\");
                        if (!Path.IsPathFullyQualified(path)) continue;
                        try
                        {
                            string dir = Path.GetFullPath(Path.Combine(path, "steamapps"));
                            if (Directory.Exists(dir)) result.Add(dir);
                        }
                        catch (ArgumentException) { }
                        catch (IOException) { }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return result.ToList();
        }

        internal static string? ResolveManifestDirectory(string steamApps, string manifest)
        {
            var state = Regex.Match(manifest, @"""StateFlags""\s+""([^""]*)""", RegexOptions.IgnoreCase);
            if (state.Success && (!uint.TryParse(state.Groups[1].Value, out uint flags) || (flags & 4u) == 0))
                return null;

            var dir = Regex.Match(manifest, @"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase);
            if (!dir.Success) return null;
            string common = Path.GetFullPath(Path.Combine(steamApps, "common")) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(common, dir.Groups[1].Value));
            if (!full.StartsWith(common, StringComparison.OrdinalIgnoreCase) || full.Length <= common.Length)
                return null;
            return Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any() ? full : null;
        }

        public static bool IsManifestInstalled(string manifest, string steamApps)
        {
            if (!File.Exists(manifest)) return false;
            try { return ResolveManifestDirectory(steamApps, File.ReadAllText(manifest)) != null; }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
        }

        public static string? GetInstallDirectory(uint appId)
        {
            foreach (string dir in GetSteamAppsDirectories(_steamPath))
            {
                string file = Path.Combine(dir, $"appmanifest_{appId}.acf");
                if (!File.Exists(file)) continue;
                try
                {
                    var path = ResolveManifestDirectory(dir, File.ReadAllText(file));
                    if (path != null) return path;
                }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        public static string? GetSteamPath()
        {
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var registry = RegistryKey.OpenBaseKey(hive, view);
                    using var key = registry.OpenSubKey(@"Software\Valve\Steam");
                    foreach (string value in new[] { "SteamPath", "InstallPath" })
                    {
                        string? root = (key?.GetValue(value) as string)?.Trim().Trim('"');
                        if (!string.IsNullOrEmpty(root) && Directory.Exists(Path.Combine(root, "steamapps")))
                            return root;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            {
                string root = Path.Combine(Environment.GetFolderPath(folder), "Steam");
                if (Directory.Exists(Path.Combine(root, "steamapps"))) return root;
            }
            return null;
        }

        private const ulong SteamId64Base = 76561197960265728UL;

        internal static string? GetActiveSteamId64()
        {
            var state = SteamLibrary.State();
            return Account(state);
        }

        internal static string? Account(SteamClientState state)
        {
            _steamPath = GetSteamPath();
            if (state.Running) return state.Active;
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

        internal static string? ConfigPath(string? steam, string? steamId64)
        {
            if (string.IsNullOrWhiteSpace(steam) || !SteamLibrary.ValidId(steamId64)) return null;
            var accountId = (ulong.Parse(steamId64!) - SteamId64Base).ToString();
            return Path.Combine(steam, "userdata", accountId, "config", "localconfig.vdf");
        }

        internal static IEnumerable<uint> ConfigGames(string content)
        {
            var stack = new List<string>();
            string? key = null;
            foreach (Match token in Regex.Matches(content, @"//[^\r\n]*|""(?:\\.|[^""\\])*""|[{}]"))
            {
                string value = token.Value;
                if (value.StartsWith("//", StringComparison.Ordinal)) continue;
                if (value == "{")
                {
                    if (key == null || stack.Count > 64) yield break;
                    if (stack.Count >= 3 && stack[^1] == "apps" && stack[^2] == "steam" &&
                        stack[^3] == "valve" && uint.TryParse(key, out uint id)) yield return id;
                    stack.Add(key);
                    key = null;
                }
                else if (value == "}")
                {
                    if (stack.Count == 0) yield break;
                    stack.RemoveAt(stack.Count - 1);
                    key = null;
                }
                else key = key == null ? value[1..^1].ToLowerInvariant() : null;
            }
        }

        private static bool IsForeignOwner(string ownerSteamId, string? activeId)
        {
            return !string.IsNullOrWhiteSpace(ownerSteamId) &&
                   !string.IsNullOrWhiteSpace(activeId) &&
                   !string.Equals(ownerSteamId, activeId, StringComparison.Ordinal);
        }

        internal static bool IsPlaceholderName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            string value = name.Trim();
            return value.Equals("Steam", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("Welcome to Steam", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("Steam Community", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("Ошибка веб-страницы", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("Site Error", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("Игра (AppID", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("appid_", StringComparison.OrdinalIgnoreCase) ||
                   Regex.IsMatch(value, @"^(?:game\s*\()?app\s*id\s*[#:_-]?\s*\d+\)?$", RegexOptions.IgnoreCase) ||
                   Regex.IsMatch(value, @"^AppID\s*\d+$", RegexOptions.IgnoreCase);
        }

        internal static bool MatchesSteamFolder(string? path, IEnumerable<string> libraries)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return false;
            string full = Path.GetFullPath(path);
            if (!libraries.Any(root => full.StartsWith(Path.GetFullPath(Path.Combine(root,"common")) +
                Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) return false;
            return Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any();
        }

        // If a manifest is temporarily missing (e.g. during updates), require independent evidence.
        private static SteamGame? IndexedInstallation(uint id, List<string> libraries)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var registry = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
                    using var app = registry.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {id}");
                    if (app?.GetValue("InstallLocation") is not string path || !MatchesSteamFolder(path, libraries)) continue;
                    string? name = app.GetValue("DisplayName") as string;
                    return new SteamGame { AppId = id, IsInstalled = true, InstallFolder = Path.GetFullPath(path),
                        Name = IsPlaceholderName(name) || IsGarbageName(name) ? $"Игра (AppID {id})" : name!.Trim(),
                        HeaderImageUrl = GetDirectHeaderUrl(id) };
                }
                catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            return null;
        }

        private static string? InstalledTitle(uint id)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var registry = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
                    using var app = registry.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {id}");
                    if (app?.GetValue("DisplayName") is string name && name.Length <= 256 &&
                        !IsPlaceholderName(name) && !IsGarbageName(name)) return name.Trim();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            return null;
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

        internal static void SaveCachedMetadata(SteamGame game)
        {
            try
            {
                var cached = new CachedGameMetadata
                {
                    AppId = game.AppId,
                    ParentStoreId = game.ParentStoreId,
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

        internal static async Task RecoverIdentityAsync(SteamGame game, CancellationToken ct)
        {
            // A click can overlap the startup scan. Share the request, but cancel each wait independently.
            var pending = game.CatalogLookup ??= SteamCatalog.Lookup(_httpClient, game.AppId, CancellationToken.None);
            try
            {
                var item = await pending.WaitAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (item != null && (string.IsNullOrEmpty(game.StoreType) || IsPlaceholderName(game.Name) ||
                    (game.IsDemo && game.ParentStoreId == 0 && string.IsNullOrWhiteSpace(game.ShortDescription))))
                {
                    SteamCatalog.Apply(game, item);
                    SaveCachedMetadata(game);
                }
            }
            finally
            {
                if (pending.IsCompleted && game.CatalogLookup == pending) game.CatalogLookup = null;
            }
        }

        internal static void ReadDemoParent(SteamGame game, JsonElement data)
        {
            if (game.IsDemo && data.TryGetProperty("fullgame", out var full) && full.ValueKind == JsonValueKind.Object &&
                full.TryGetProperty("appid", out var id) && uint.TryParse(id.ToString(), out uint parent) &&
                parent != 0 && parent != game.AppId && string.IsNullOrWhiteSpace(SafeGetString(data, "short_description")))
                game.ParentStoreId = parent;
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
                if (game.IsDemo && cached.AppId == game.AppId) game.ParentStoreId = cached.ParentStoreId;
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

        public static List<SteamGame> LoadInstalledGames() => LoadInstalledGames(GetActiveSteamId64());

        private static List<SteamGame> LoadInstalledGames(string? activeId)
        {
            var gamesById = new Dictionary<uint, SteamGame>();
            if (string.IsNullOrEmpty(_steamPath)) return new List<SteamGame>();

            var libraryPaths = GetSteamAppsDirectories(_steamPath);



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
                        Match ownerMatch = Regex.Match(text, "\"LastOwner\"\\s+\"(\\d{17})\"", RegexOptions.IgnoreCase);

                        string? folder = ResolveManifestDirectory(lib, text);
                        if (folder == null || !Path.GetFileName(acfFile).Equals($"appmanifest_{appId}.acf", StringComparison.OrdinalIgnoreCase)) continue;
                        bool isInstalled = true;

                        string ownerSteamId = ownerMatch.Success ? ownerMatch.Groups[1].Value : string.Empty;
                        string name = nameMatch.Success
                            ? WebUtility.HtmlDecode(nameMatch.Groups[1].Value).Trim()
                            : $"Игра (AppID {appId})";
                        if (string.IsNullOrWhiteSpace(name))
                            name = $"Игра (AppID {appId})";

                        if (gamesById.TryGetValue(appId, out SteamGame? existing))
                        {
                            existing.InstallFolder ??= folder;
                            existing.IsInstalled |= isInstalled;
                            if (string.IsNullOrWhiteSpace(existing.OwnerSteamId) && !string.IsNullOrWhiteSpace(ownerSteamId))
                                existing.OwnerSteamId = ownerSteamId;
                            existing.IsFromOtherAccount &= IsForeignOwner(ownerSteamId, activeId);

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
                                InstallFolder = folder,
                                IsInstalled = isInstalled,
                                OwnerSteamId = ownerSteamId,
                                IsFromOtherAccount = IsForeignOwner(ownerSteamId, activeId),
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

        internal static void RestorePublicDetails(SteamGame game)
        {
            var cache = LoadCachedMetadata(game.AppId);
            if (cache is { IsValidGame: true } && cache.AppId == game.AppId)
                ApplyCachedMetadata(game, cache);
        }

        public static List<SteamGame> LoadAllLibraryGames() => LoadAllLibraryGames(GetActiveSteamId64());

        internal static List<SteamGame> LoadAllLibraryGames(string? account, HashSet<uint>? installedIndex = null)
        {
            var gamesById = LoadInstalledGames(account).ToDictionary(g => g.AppId);
            var manifestIds = gamesById.Keys.ToHashSet();
            if (string.IsNullOrEmpty(_steamPath)) return gamesById.Values.ToList();
            var libraries = GetSteamAppsDirectories(_steamPath);
            foreach (var id in installedIndex ?? SteamLibrary.InstalledIndexFromClient(_steamPath))
            {
                if (id < 10 || IgnoredAppIds.Contains(id) || gamesById.ContainsKey(id)) continue;
                if (IndexedInstallation(id, libraries) is { } retry) gamesById[id] = retry;
            }
            var config = ConfigPath(_steamPath,account);
            try
            {
                if (config != null && File.Exists(config))
                {
                    foreach (uint appId in ConfigGames(File.ReadAllText(config)))
                    {
                        if (appId < 10 || IgnoredAppIds.Contains(appId) || gamesById.ContainsKey(appId)) continue;
                        gamesById[appId] = new SteamGame
                        {
                            AppId = appId,
                            Name = $"Игра (AppID {appId})",
                            HeaderImageUrl = GetDirectHeaderUrl(appId)
                        };
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

            var invalidIds = new List<uint>();
            foreach (SteamGame game in gamesById.Values)
            {
                if (manifestIds.Contains(game.AppId)) continue;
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

            SteamAppIndex.Fill(_steamPath, gamesById);
            foreach (var game in gamesById.Values)
            {
                if (!IsPlaceholderName(game.Name) && game.Name != game.AppId.ToString()) continue;
                string? title = InstalledTitle(game.AppId);
                if (title != null) game.Name = title;
            }
            return gamesById.Values.Where(g => g.IsValidGame).OrderBy(g => g.Name).ToList();
        }

        // Only direct children of Steam/apps are app IDs. Nested numeric keys
        // (e.g. controller profiles) must not create placeholder games.
        internal static IEnumerable<uint> ReadAppIds(string appsBlock)
        {
            int depth = 0;
            uint? pending = null;
            foreach (Match token in Regex.Matches(appsBlock, @"//[^\r\n]*|""(?:\\.|[^""\\])*""|[{}]"))
            {
                string value = token.Value;
                if (value.StartsWith("//", StringComparison.Ordinal)) continue;
                if (value == "{")
                {
                    if (depth == 1 && pending.HasValue) yield return pending.Value;
                    depth++;
                    pending = null;
                }
                else if (value == "}")
                {
                    if (--depth <= 0) yield break;
                    pending = null;
                }
                else if (depth == 1)
                    pending = uint.TryParse(value.AsSpan(1, value.Length - 2), out uint id) ? id : null;
            }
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
                if (storePage && response.RequestMessage?.RequestUri?.AbsolutePath.StartsWith("/app/") != true) return null;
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

            ReadDemoParent(game, dataNode);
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

            if (!storeApiAnswered && (IsPlaceholderName(game.Name) || string.IsNullOrEmpty(game.StoreType)))
                await RecoverIdentityAsync(game, cancellationToken);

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

        private static bool LooksLikeImage(byte[] bytes) => bytes.Length > 1024 &&
            ((bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) ||
             bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));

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
                    if (LooksLikeImage(bytes)) return bytes;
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
                    if (LooksLikeImage(cachedBytes))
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
                    if (!LooksLikeImage(bytes)) continue;

                    try { await File.WriteAllBytesAsync(cachePath, bytes); } catch { }
                    return bytes;
                }
                catch { }
            }

            return null;
        }
    }
}
