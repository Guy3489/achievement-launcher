using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AchievementLauncher;

internal sealed record CatalogEntry(uint Id, string Name, string Type, uint Parent = 0,
    string Description = "", string Header = "", bool Hidden = false);

internal static class SteamCatalog
{
    private static JsonElement Field(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var item) ? item : default;
    private static string Read(JsonElement obj, string key) => Field(obj, key).ToString().Trim();
    private static uint Id(JsonElement obj, string key) => uint.TryParse(Read(obj, key), out uint n) ? n : 0;
    private static string Clean(string value) => WebUtility.HtmlDecode(Regex.Replace(value, "<[^>]*>", "")).Trim();

    internal static async Task<Dictionary<uint, CatalogEntry>> Browse(HttpClient http,
        IEnumerable<uint> requested, string locale, CancellationToken token)
    {
        var ids = requested.Where(x => x > 0).Distinct().Take(32).ToArray();
        var result = new Dictionary<uint, CatalogEntry>();
        if (ids.Length == 0) return result;
        string query = JsonSerializer.Serialize(new
        {
            ids = ids.Select(appid => new { appid }),
            context = new { language = locale, country_code = "US" },
            data_request = new { include_basic_info = true, include_assets = true }
        });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            string url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(query);
            using var doc = JsonDocument.Parse(await http.GetStringAsync(url, timeout.Token).ConfigureAwait(false));
            var items = Field(Field(doc.RootElement, "response"), "store_items");
            if (items.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in items.EnumerateArray())
            {
                uint id = Id(item, "appid");
                if (!ids.Contains(id) || Id(item, "success") != 1 || Id(item, "id") != id) continue;
                string type = Read(item, "type") switch { "0" => "game", "1" => "demo", _ => "" };
                var related = Field(item, "related_items");
                uint parent = Id(related, "parent_appid");
                string name = Clean(Read(item, "name"));
                if (type == "" || name.Length is 0 or > 200 || (type == "game" && parent != 0)) continue;
                string description = Clean(Read(Field(item, "basic_info"), "short_description"));
                string header = Read(Field(item, "assets"), "header");
                header = Regex.IsMatch(header, @"^(?:[0-9a-fA-F]{40}/)?header\.jpg$")
                    ? $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{id}/{header}" : "";
                result[id] = new(id, name, type, parent, description, header);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        catch (Exception e) when (e is HttpRequestException or JsonException) { }
        return result;
    }

    // Only public catalog IDs are sent. Never use a third-party URL to load images or launch a game.
    internal static async Task<CatalogEntry?> Lookup(HttpClient http, uint id, CancellationToken token)
    {
        if (id == 0) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            string url = $"https://api.steamcmd.net/v1/info/{id}";
            using var doc = JsonDocument.Parse(await http.GetStringAsync(url, timeout.Token).ConfigureAwait(false));
            var common = Field(Field(Field(doc.RootElement, "data"), id.ToString()), "common");
            string name = Clean(Read(common, "name"));
            string type = Read(common, "type").ToLowerInvariant();
            if (name.Length is 0 or > 200 || name.Any(char.IsControl) || type is not ("game" or "demo")) return null;
            uint parent = type == "demo" ? Id(common, "parent") : 0;
            return new(id, name, type, parent != id ? parent : 0, Hidden: true);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (Exception e) when (e is HttpRequestException or JsonException) { return null; }
    }

    internal static void Apply(SteamGame game, CatalogEntry entry)
    {
        if (game.AppId != entry.Id || !game.IsValidGame) return;
        if (entry.Parent != 0 && entry.Type == "demo" && entry.Parent != game.AppId &&
            (entry.Hidden || entry.Description.Length == 0))
            game.ParentStoreId = entry.Parent;
        if (!entry.Hidden && entry.Description.Length > 0) game.ParentStoreId = 0;
        game.StoreType = entry.Type;
        if (!entry.Hidden || SteamGameLoader.IsPlaceholderName(game.Name)) game.Name = entry.Name;
        if (entry.Header.Length > 0) game.HeaderImageUrl = entry.Header;
        if (entry.Description.Length > 0 && string.IsNullOrWhiteSpace(game.ShortDescription))
            game.ShortDescription = entry.Description;
        game.DetailsLoaded = true;
    }
}
