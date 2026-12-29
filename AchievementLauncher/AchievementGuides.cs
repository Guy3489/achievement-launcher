using HtmlAgilityPack;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AchievementLauncher;

internal sealed record GuideTarget(uint AppId, string Game, string[] Names);
internal sealed record GuidePage(string Id, string Title, string Summary)
{
    internal string Url => "https://steamcommunity.com/sharedfiles/filedetails/?id=" + Id;
}
internal sealed record GuideHit(string Title, string Url, string Section, string Excerpt);

internal sealed class AchievementGuides(HttpClient client)
{
    // Only the explicit query is sent to Google. No Steam ID, game process or API is needed.
    internal static string? GoogleUrl(string? game, string? goal)
    {
        string title = (game ?? "").Trim().Replace('"', ' ').Trim();
        string question = (goal ?? "").Trim();
        if (title.Length == 0 && question.Length == 0) return null;
        string prefix = title.Length == 0 ? "" : $"\"{title}\" ";
        string query = question.Length == 0 ? prefix + "гайд по достижениям" :
            prefix + question + " как получить достижение";
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(query);
    }

    private const string Community = "https://steamcommunity.com";
    private readonly Dictionary<string, (DateTime Until, string Html)> _pages = new();

    // Only public Steam pages are cached. Never retain a cancelled or invalid response.
    private async Task<string> Page(string url, CancellationToken ct, bool cache = false)
    {
        ct.ThrowIfCancellationRequested();
        lock (_pages)
            if (cache && _pages.TryGetValue(url, out var item) && item.Until > DateTime.UtcNow) return item.Html;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(7));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(6 * 1024 * 1024, limit.Token).ConfigureAwait(false);
        var html = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (cache && html.Length is > 1000 and < 1500000)
        {
            lock (_pages)
            {
                if (_pages.Count >= 12) _pages.Remove(_pages.Keys.First());
                _pages[url] = (DateTime.UtcNow.AddMinutes(15), html);
            }
        }
        return html;
    }

    private static string Clean(string text) => Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
    private static string Normalize(string s) => Regex.Replace(Clean(s).ToLowerInvariant().Replace('ё','е')
        .Replace("™", "").Replace("®", "").Replace("’", "").Replace("'", ""), @"[^\p{L}\p{N}]+", " ").Trim();
    private static bool Contains(string text, string phrase)
    {
        if (phrase.Length == 0) return false;
        int pos = (" " + text + " ").IndexOf(" " + phrase + " ", StringComparison.Ordinal);
        if (pos < 0) return false;
        // Don't confuse "Collector" with "Collector II" or "Collector 2".
        string tail = text[(pos + phrase.Length)..];
        return !Regex.IsMatch(tail, @"^ (?:\d+|ii|iii|iv|vi|vii|viii|ix)(?: |$)");
    }

    // Steam currently embeds escaped JSON in the stats page. Match by API name, never by row number.
    internal static (string Name, string Description) Localized(string html, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return ("", "");
        if (html.Contains("\\\"api_name\\\""))
            html = Regex.Replace(html, @"\\([""\\])", "$1");
        foreach (Match m in Regex.Matches(html, @"""api_name""\s*:\s*""(?<id>(?:[^""\\]|\\.)*)""\s*,\s*""name""\s*:\s*(?<name>""(?:[^""\\]|\\.)*"")\s*,\s*""description""\s*:\s*(?<desc>null|""(?:[^""\\]|\\.)*"")"))
        {
            if (!string.Equals(m.Groups["id"].Value, key, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                return (JsonSerializer.Deserialize<string>(m.Groups["name"].Value) ?? "",
                    JsonSerializer.Deserialize<string>(m.Groups["desc"].Value) ?? "");
            }
            catch (JsonException) { }
        }
        return ("", "");
    }

    internal async Task<(string Name, string Description)> English(uint app, string id, CancellationToken ct)
    {
        try
        {
            var html = await Page($"{Community}/stats/{app}/achievements/?l=english", ct, true).ConfigureAwait(false);
            return Localized(html, id);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.IO.IOException)
        {
            ct.ThrowIfCancellationRequested();
            return ("", "");
        }
    }

    internal static List<YouTubeClip> RankClips(GuideTarget target, IEnumerable<YouTubeClip> source)
    {
        string game = Normalize(target.Game);
        var names = target.Names.Select(Normalize).Where(n => n.Length > 0).ToArray();
        var ranked = new List<(YouTubeClip Clip, int Rank)>();
        foreach (var clip in source)
        {
            string title = Normalize(clip.Title);
            if (!Contains(title, game)) continue;
            string rest = (" " + title + " ").Replace(" " + game + " ", " ").Trim();
            int index = Array.FindIndex(names, n => Contains(rest, n));
            if (index < 0) continue;
            string context = (" " + rest + " ").Replace(" " + names[index] + " ", " ");
            if (Regex.IsMatch(context, @" (?:trailer|трейлер|review|обзор|reaction|стрим|all achievements|all trophies|все достижения|все ачивки|все трофеи) ")) continue;
            bool how = Regex.IsMatch(context, @" (?:guide|tutorial|walkthrough|how to|unlock|solution|гайд|как получить|как открыть|как выполнить|руководство|прохождение) ");
            bool achievement = Regex.IsMatch(context, @" (?:achievement|achievment|trophy|achievements|достижени\w*|ачив\w*|трофе\w*) ");
            if (!how && !achievement) continue;
            int rank = (how ? 6 : 0) + (achievement ? 5 : 0) + (index == 0 ? 3 : 0);
            ranked.Add((clip, rank));
        }
        return ranked.OrderByDescending(c => c.Rank).Select(c => c.Clip)
            .DistinctBy(c => c.Id).DistinctBy(c => (Normalize(c.Title), Normalize(c.Channel))).Take(3).ToList();
    }

    internal async Task<List<YouTubeClip>> Videos(GuideTarget target, CancellationToken ct)
    {
        var clips = new List<YouTubeClip>();
        var queries = target.Names.Select(name => $"{target.Game} \"{name}\" " +
            (Regex.IsMatch(name, "[а-яА-ЯёЁ]") ? "как получить достижение" : "achievement guide"))
            .Append($"{target.Game} {target.Names.Last()} trophy achievement").Distinct().Take(3);
        foreach (var query in queries)
        {
            string page;
            try { page = await Page("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query), ct).ConfigureAwait(false); }
            catch (Exception ex) when (!ct.IsCancellationRequested && RankClips(target, clips).Count > 0 &&
                ex is HttpRequestException or System.IO.IOException or OperationCanceledException) { break; }
            var results = YouTubeClip.ReadResults(page);
            if (results.Count == 0 && !page.Contains("ytInitialData"))
            {
                if (clips.Count > 0) break;
                throw new HttpRequestException("YouTube search unavailable");
            }
            clips.AddRange(results);
            if (RankClips(target, clips).Count >= 3) break;
        }
        return RankClips(target, clips);
    }

    internal static string SearchUrl(uint app, string name) =>
        $"{Community}/app/{app}/guides/?browsefilter=trend&searchText={Uri.EscapeDataString(name)}";

    private static HtmlDocument Parse(string html)
    {
        var doc = new HtmlDocument { OptionAutoCloseOnEnd = true, OptionMaxNestedChildNodes = 160 };
        doc.LoadHtml(html);
        return doc;
    }

    internal static List<GuidePage> ReadList(string html, uint app)
    {
        var list = new List<GuidePage>();
        foreach (var link in Parse(html).DocumentNode.Descendants("a"))
        {
            if (!link.HasClass("workshopItemCollection") || link.GetAttributeValue("data-appid", "") != app.ToString()) continue;
            string id = link.GetAttributeValue("data-publishedfileid", "");
            if (!Regex.IsMatch(id, @"\A[1-9][0-9]{0,19}\z")) continue;
            string Field(string css) => Clean(link.Descendants("div").FirstOrDefault(n => n.HasClass(css))?.InnerText ?? "");
            string title = Field("workshopItemTitle");
            if (title.Length > 0) list.Add(new(id, title, Field("workshopItemShortDesc")));
        }
        return list.DistinctBy(p => p.Id).Take(30).ToList();
    }

    private static string Clip(string s, int max = 270) => s.Length > max ? s[..max] + "…" : s;

    internal static GuideHit? Direct(GuidePage page, GuideTarget target)
    {
        string title = Normalize(page.Title);
        string game = Normalize(target.Game);
        var rest = (" " + title + " ").Replace(" " + game + " ", " ").Trim();
        foreach (var name in target.Names)
        {
            string key = Normalize(name);
            if (!Contains(rest, key)) continue;
            if (key.Length < 4 && rest != key && !Regex.IsMatch(rest, @"\b(achievement|trophy|достижение|ачивка|гайд)\b")) continue;
            return new(page.Title, page.Url, "", Clip(page.Summary));
        }
        return null;
    }

    internal static GuideHit? Section(string html, GuidePage page, GuideTarget target)
    {
        var doc = Parse(html);
        // Restrict matches to authored sections, excluding comments, navigation and other guides.
        foreach (var body in doc.DocumentNode.Descendants("div").Where(n => n.HasClass("subSectionDesc")))
        {
            var section = body.Ancestors().FirstOrDefault(n => n.HasClass("subSection") || n.HasClass("guideSubSection")) ?? body.ParentNode;
            var header = section.Descendants().FirstOrDefault(n => n.HasClass("subSectionTitle"));
            string heading = Clean(header?.InnerText ?? "");
            string anchor = section.GetAttributeValue("id", "");
            string lines = Regex.Replace(body.InnerHtml, @"(?i)<(?:br\b[^>]*|/div|/p|/li|/h[1-6])>", "\n");
            var entries = Regex.Replace(lines, "<[^>]*>", " ").Split('\n').Select(Clean).Where(x => x.Length != 0).ToArray();
            if (entries.Length == 0) continue;
            foreach (var name in target.Names)
            {
                string key = Normalize(name);
                if (key.Length == 0) continue;
                bool Label(string line)
                {
                    if (line.Length > 240) return false;
                    string value = Normalize(line);
                    if (value == key) return true;
                    if (key.Length < 4 || !Contains(value, key)) return false;
                    var prefix = value[..(" " + value + " ").IndexOf(" " + key + " ", StringComparison.Ordinal)].Trim();
                    return prefix.Length == 0 || Regex.IsMatch(prefix, @"^(?:(?:achievement|трофей|ачивка|достижение|trophy|guide|гайд|как получить|\d+)\s*)+$");
                }
                bool byHeading = Label(heading);
                int i = byHeading ? 0 : Array.FindIndex(entries, Label);
                if (i < 0 || (!byHeading && i + 1 == entries.Length && Normalize(entries[i]) == key)) continue;
                string snippet = string.Join(" ", entries.Skip(i).Take(3));
                string fragment = Regex.IsMatch(anchor, @"\A[A-Za-z0-9_-]{1,80}\z") ? anchor : "";
                string focus = byHeading ? heading : entries[i];
                fragment += ":~:text=" + Uri.EscapeDataString(Clip(focus, 90).TrimEnd('…')).Replace("-", "%2D");
                return new(page.Title, page.Url + "#" + fragment, heading.Length == 0 ? name : heading, Clip(snippet));
            }
        }
        return null;
    }

    internal async Task<GuideHit?> Steam(GuideTarget target, CancellationToken ct)
    {
        var candidates = new List<GuidePage>();
        foreach (string name in target.Names)
        {
            string language = Regex.IsMatch(name, "[а-яА-ЯёЁ]") ? "russian" : "english";
            var html = await Page(SearchUrl(target.AppId, name) + "&l=" + language, ct).ConfigureAwait(false);
            var results = ReadList(html, target.AppId);
            var direct = results.Select(p => Direct(p, target)).FirstOrDefault(x => x != null);
            if (direct != null) return direct;
            candidates.AddRange(results.Where(p => target.Names.Any(n => Contains(Normalize(p.Summary), Normalize(n)))));
        }

        string popular = $"{Community}/app/{target.AppId}/guides/?browsefilter=toprated&requiredtags%5B%5D=Achievements";
        var general = ReadList(await Page(popular, ct, true).ConfigureAwait(false), target.AppId);
        candidates.AddRange(general.Where(p => Regex.IsMatch(Normalize(p.Title), @"\b(?:achievement\w*|достижени\w*|ачив\w*|трофе\w*|100)\b")));
        foreach (var candidate in candidates.DistinctBy(p => p.Id).Take(4))
        {
            ct.ThrowIfCancellationRequested();
            string html;
            try { html = await Page(candidate.Url, ct, true).ConfigureAwait(false); }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { continue; }
            var hit = Section(html, candidate, target);
            if (hit != null) return hit;
        }
        return null;
    }
}
