using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AchievementLauncher.Services;

public sealed class AchievementRarityService
{
    private static readonly HttpClient Http = CreateHttpClient();
    private readonly ConcurrentDictionary<uint, Dictionary<string, double>> _cache = new();
    private readonly string _cacheDir;

    public AchievementRarityService(string cacheDir)
    {
        _cacheDir = cacheDir;
        Directory.CreateDirectory(_cacheDir);
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        return client;
    }

    public async Task<Dictionary<string, double>> GetRarityAsync(uint appId, CancellationToken ct = default)
    {
        if (_cache.TryGetValue(appId, out var mem) && mem.Count > 0)
            return mem;

        var filePath = Path.Combine(_cacheDir, $"rarity_{appId}.json");
        if (File.Exists(filePath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(filePath)).TotalHours < 24)
        {
            try
            {
                var json = await File.ReadAllTextAsync(filePath, ct);
                var disk = JsonSerializer.Deserialize<Dictionary<string, double>>(json);
                if (disk != null && disk.Count > 0)
                {
                    var ci = new Dictionary<string, double>(disk, StringComparer.OrdinalIgnoreCase);
                    _cache[appId] = ci;
                    return ci;
                }
            }
            catch
            {
                // Игнорируем повреждённый кэш
            }
        }

        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        // 1. Steam Web API (обрабатываем percent и как число, и как строку)
        try
        {
            var url = $"https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v0002/?gameid={appId}&format=json";
            var raw = await Http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(raw);

            if (doc.RootElement.TryGetProperty("achievementpercentages", out var root) &&
                root.TryGetProperty("achievements", out var arr) &&
                arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    if (item.TryGetProperty("percent", out var p) && TryReadPercent(p, out var pct))
                        result[name] = Math.Round(pct, 1);
                }
            }
        }
        catch
        {
            // Переходим к fallback по HTML
        }

        // 2. Fallback: официальная страница глобальной статистики Steam Community
        await MergeFromCommunityHtmlAsync(appId, "english", result, ct);
        await MergeFromCommunityHtmlAsync(appId, "russian", result, ct);

        if (result.Count > 0)
        {
            _cache[appId] = result;
            _ = Task.Run(async () =>
            {
                try
                {
                    await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(result));
                }
                catch
                {
                    // Игнорируем ошибки записи кэша
                }
            });
        }

        return result;
    }

    private static bool TryReadPercent(JsonElement element, out double value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number)
            return element.TryGetDouble(out value);

        if (element.ValueKind == JsonValueKind.String)
        {
            var s = element.GetString()?.Replace(',', '.').Trim();
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        return false;
    }

    private static async Task MergeFromCommunityHtmlAsync(
        uint appId,
        string lang,
        Dictionary<string, double> target,
        CancellationToken ct)
    {
        try
        {
            string url = $"https://steamcommunity.com/stats/{appId}/achievements/?l={lang}";
            string html = await Http.GetStringAsync(url, ct);

            // Ищем блоки между соседними achieveRow, не обрываясь на внутренних </div>
            var parts = Regex.Split(html, @"class\s*=\s*[""']achieveRow[""']", RegexOptions.IgnoreCase);
            for (int i = 1; i < parts.Length; i++)
            {
                string block = parts[i];
                if (block.Length > 4000)
                    block = block[..4000];

                var pctMatch = Regex.Match(block, @"achievePercent[^>]*>\s*([0-9]+(?:[.,][0-9]+)?)\s*%", RegexOptions.IgnoreCase);
                if (!pctMatch.Success)
                    pctMatch = Regex.Match(block, @"([0-9]+(?:[.,][0-9]+)?)\s*%", RegexOptions.IgnoreCase);

                var titleMatch = Regex.Match(block, @"<h3[^>]*>(.*?)</h3>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (!pctMatch.Success || !titleMatch.Success)
                    continue;

                string pctStr = pctMatch.Groups[1].Value.Replace(',', '.').Trim();
                if (!double.TryParse(pctStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                    continue;

                string titlePlain = Regex.Replace(titleMatch.Groups[1].Value, @"<[^>]+>", " ");
                string normTitle = NormalizeTitle(titlePlain);
                if (string.IsNullOrWhiteSpace(normTitle))
                    continue;

                if (!target.ContainsKey(normTitle))
                    target[normTitle] = Math.Round(pct, 1);
            }
        }
        catch
        {
            // Игнорируем ошибки сети при fallback
        }
    }

    public static string NormalizeTitle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string decoded = WebUtility.HtmlDecode(text);
        return Regex.Replace(decoded, @"\s+", " ").Trim().ToLowerInvariant();
    }

    public static string FormatRarityLabel(double? percent)
    {
        if (percent is null)
            return "Редкость: н/д";

        var tier = percent.Value switch
        {
            < 1.0 => "Ультраредкое",
            < 5.0 => "Очень редкое",
            < 15.0 => "Редкое",
            < 40.0 => "Необычное",
            _ => "Частое"
        };

        return $"{tier} ({percent.Value:0.#}%)";
    }
}