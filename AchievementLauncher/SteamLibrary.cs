using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;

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

    internal static async Task<Dictionary<uint,string>?> PublicGames(string? account, CancellationToken ct)
    {
        if (!ValidId(account)) return null;
        try
        {
            var url = $"https://steamcommunity.com/profiles/{account}/games/?tab=all&xml=1";
            using var response = await Community.GetAsync(url,ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Parse(xml,account!);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException) { return null; }
    }

    internal static Dictionary<uint,string>? Parse(string xml, string account)
    {
        if (!ValidId(account)) return null;
        try
        {
            using var input = new StringReader(xml);
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 12 * 1024 * 1024
            });
            var root = XDocument.Load(reader).Root;
            if (root?.Name != "gamesList" || root.Element("steamID64")?.Value.Trim() != account ||
                root.Element("games") is not { } games || root.Element("error") != null) return null;
            var result = new Dictionary<uint,string>();
            foreach (var entry in games.Elements("game"))
            {
                if (!uint.TryParse(entry.Element("appID")?.Value, out var id) ||
                    id < 10 || SteamGameLoader.IgnoredAppIds.Contains(id)) continue;
                string name = entry.Element("name")?.Value.Trim() ?? "";
                if (name.Length is > 0 and <= 256 && !name.Any(char.IsControl) &&
                    !SteamGameLoader.IsPlaceholderName(name)) result[id] = name;
            }
            return result.Count == 0 ? null : result;
        }
        catch (XmlException) { return null; }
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
