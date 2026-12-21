using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AchievementLauncher
{
    public class SteamGame
    {
        public uint AppId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? HeaderImageUrl { get; set; }
        public string? ShortDescription { get; set; }
        public string? Developer { get; set; }
        public string? ReleaseDate { get; set; }
        public bool DetailsLoaded { get; set; }
        public bool IsInstalled { get; set; }
        public bool IsValidGame { get; set; } = true;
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

                        if (idMatch.Success && uint.TryParse(idMatch.Groups[1].Value, out uint appId))
                        {
                            if (gamesById.ContainsKey(appId) || IgnoredAppIds.Contains(appId)) continue;

                            string name = nameMatch.Success ? nameMatch.Groups[1].Value : $"appid_{appId}";
                            gamesById[appId] = new SteamGame
                            {
                                AppId = appId,
                                Name = name,
                                HeaderImageUrl = GetDirectHeaderUrl(appId),
                                IsInstalled = true,
                                IsValidGame = true
                            };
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

            string userdataDir = Path.Combine(_steamPath, "userdata");
            if (!Directory.Exists(userdataDir)) return gamesById.Values.ToList();

            var configFiles = Directory.GetDirectories(userdataDir)
                .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTime)
                .ToList();

            if (configFiles.Count == 0) return gamesById.Values.ToList();

            try
            {
                string content = File.ReadAllText(configFiles[0]);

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
                                    Name = $"appid_{appId}",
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

            // Подставляем сохранённые в кеше названия и сразу выкидываем мусорные записи
            var invalidIds = new List<uint>();
            foreach (var game in gamesById.Values.Where(g => !g.IsInstalled))
            {
                string metaPath = GetCachedMetaPath(game.AppId);
                if (!File.Exists(metaPath)) continue;
                try
                {
                    var cached = JsonSerializer.Deserialize<SteamGame>(File.ReadAllText(metaPath));
                    if (cached == null) continue;

                    if (!cached.IsValidGame || IsGarbageName(cached.Name))
                    {
                        invalidIds.Add(game.AppId);
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(cached.Name)) game.Name = cached.Name;
                    game.ShortDescription = cached.ShortDescription;
                    game.Developer = cached.Developer;
                    game.ReleaseDate = cached.ReleaseDate;
                    if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl))
                        game.HeaderImageUrl = cached.HeaderImageUrl;
                    game.DetailsLoaded = true;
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

        public static async Task FetchGameDetailsAsync(SteamGame game)
        {
            if (game.DetailsLoaded) return;

            string metaPath = GetCachedMetaPath(game.AppId);
            if (File.Exists(metaPath))
            {
                try
                {
                    string cachedJson = await File.ReadAllTextAsync(metaPath);
                    var cached = JsonSerializer.Deserialize<SteamGame>(cachedJson);
                    if (cached != null)
                    {
                        if (!cached.IsValidGame || IsGarbageName(cached.Name))
                        {
                            game.IsValidGame = false;
                            game.DetailsLoaded = true;
                            return;
                        }

                        if (!string.IsNullOrWhiteSpace(cached.Name)) game.Name = cached.Name;
                        game.ShortDescription = cached.ShortDescription;
                        game.Developer = cached.Developer;
                        game.ReleaseDate = cached.ReleaseDate;
                        if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl))
                            game.HeaderImageUrl = cached.HeaderImageUrl;
                        game.DetailsLoaded = true;
                        return;
                    }
                }
                catch { }
            }

            try
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&l=russian";
                string json = await _httpClient.GetStringAsync(url);

                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty(game.AppId.ToString(), out var appNode)) return;
                if (!appNode.TryGetProperty("success", out var successNode) || !successNode.GetBoolean())
                {
                    game.IsValidGame = false;
                    game.DetailsLoaded = true;
                    try { await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game)); } catch { }
                    return;
                }
                if (!appNode.TryGetProperty("data", out var dataNode)) return;

                // Жёсткий фильтр: оставляем ТОЛЬКО реальные игры и демки
                if (dataNode.TryGetProperty("type", out var typeNode))
                {
                    string type = typeNode.GetString()?.ToLowerInvariant() ?? "";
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
                    await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(game));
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