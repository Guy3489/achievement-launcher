using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AchievementLauncher;

internal readonly record struct SteamClientState(bool Running, string? Active);
internal static class SteamLibrary
{
    internal const ulong Base = 76561197960265728UL;
    internal static bool ValidId(string? value) => value?.Length == 17 &&
        ulong.TryParse(value, out var id) && id > Base && id <= Base + uint.MaxValue;

    internal static SteamClientState State()
    {
        bool running = false;
        try
        {
            using var self = Process.GetCurrentProcess();
            foreach (var proc in Process.GetProcessesByName("steam"))
            {
                using (proc)
                {
                    try { running |= proc.SessionId == self.SessionId && !proc.HasExited; }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
            }
            if (!running) return default;
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
            if (key?.GetValue("ActiveUser") is int user && user != 0)
                return new(true, (Base + unchecked((uint)user)).ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return new(running, null);
    }

    private static readonly HttpClient Community = new(new HttpClientHandler
    {
        UseCookies = false, AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 12 * 1024 * 1024 };

    internal const string ApiVariable = "ACHIEVEMENT_LAUNCHER_STEAM_API_KEY";
    internal static bool OnlineEnabled => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ApiVariable));

    internal static Task<Dictionary<uint,string>?> OwnedGames(string? account, CancellationToken ct) =>
        OwnedGames(Community, account, Environment.GetEnvironmentVariable(ApiVariable), ct);

    internal static async Task<Dictionary<uint,string>?> OwnedGames(HttpClient http, string? account, string? apiKey, CancellationToken ct)
    {
        if (!ValidId(account) || apiKey == null || !Regex.IsMatch(apiKey, @"\A[a-fA-F0-9]{32}\z")) return null;
        try
        {
            string url = $"https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/?steamid={account}&include_appinfo=1&include_played_free_games=1&format=json";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("x-webapi-key", apiKey);
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            return Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException) { return null; }
    }

    internal static Dictionary<uint,string>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("response", out var response) ||
                !response.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array) return null;
            var result = new Dictionary<uint,string>();
            foreach (var entry in games.EnumerateArray())
            {
                if (!entry.TryGetProperty("appid", out var app) || !app.TryGetUInt32(out uint id) ||
                    id < 10 || SteamGameLoader.IgnoredAppIds.Contains(id) ||
                    !entry.TryGetProperty("name", out var label) || label.ValueKind != JsonValueKind.String) continue;
                string name = label.GetString()?.Trim() ?? "";
                if (name.Length is > 0 and <= 256 && !name.Any(char.IsControl) &&
                    !SteamGameLoader.IsPlaceholderName(name)) result[id] = name;
            }
            return result.Count == 0 ? null : result;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }

    // Only the nested "apps" maps contain installation IDs. Numeric library indexes and sizes are not titles.
    internal static HashSet<uint> InstalledIndex(string vdf)
    {
        var ids = new HashSet<uint>();
        foreach (Match block in Regex.Matches(vdf, @"""apps""\s*\{([^{}]*)\}", RegexOptions.IgnoreCase))
        foreach (Match pair in Regex.Matches(block.Groups[1].Value, @"""(\d+)""\s+""\d+"""))
            if (uint.TryParse(pair.Groups[1].Value, out var id) && id > 0) ids.Add(id);
        return ids;
    }

    internal static HashSet<uint> InstalledIndexFromClient(string? root)
    {
        if (root == null) return [];
        foreach (string dir in new[] { "steamapps", "config" })
        {
            try
            {
                string path = Path.Combine(root, dir, "libraryfolders.vdf");
                if (!File.Exists(path)) continue;
                var ids = InstalledIndex(File.ReadAllText(path));
                if (ids.Count > 0) return ids;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [];
    }

    internal static void Merge(List<SteamGame> local, Dictionary<uint,string> published)
    {
        if (published.Count == 0) return;
        var index = local.ToDictionary(g => g.AppId);
        foreach (var (id,name) in published)
        {
            if (!index.TryGetValue(id, out var game))
            {
                game = new SteamGame { AppId = id, Name = name, HeaderImageUrl = SteamGameLoader.GetDirectHeaderUrl(id) };
                SteamGameLoader.RestorePublicDetails(game);
                local.Add(game);
            }
            if (SteamGameLoader.IsPlaceholderName(game.Name)) game.Name = name;
            game.IsFromOtherAccount = false;
        }
    }
}
