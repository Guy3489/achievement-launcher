using System.Net.Http;
using System.Text.Json;

namespace AchievementLauncher;

internal sealed record Trailer(string Title, string PosterUrl, string[] Candidates)
{
    internal static async Task<Trailer?> FetchAsync(HttpClient http, uint id, CancellationToken ct)
    {
        foreach (var language in new[] { "russian", "english" })
        {
            ct.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={id}&l={language}";
                if (language == "russian") url += "&filters=movies";
                string json = await http.GetStringAsync(url, timeout.Token).ConfigureAwait(false);
                var trailer = Parse(json, id);
                if (trailer != null) return trailer;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (HttpRequestException) { }
            catch (JsonException) { }
        }
        ct.ThrowIfCancellationRequested();
        return null;
    }

    private static string Text(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() ?? "" : "";

    internal static Trailer? Parse(string json, uint id)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(id.ToString(), out var app) ||
            app.ValueKind != JsonValueKind.Object || !app.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("movies", out var movies) ||
            movies.ValueKind != JsonValueKind.Array) return null;

        foreach (var movie in movies.EnumerateArray())
        {
            if (movie.ValueKind != JsonValueKind.Object) continue;
            var urls = new List<string>();
            void Add(string url)
            {
                if (url.StartsWith("//")) url = "https:" + url;
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url[7..];
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
                    !urls.Contains(uri.AbsoluteUri)) urls.Add(uri.AbsoluteUri);
            }

            foreach (var format in new[] { "mp4", "webm" })
            {
                if (!movie.TryGetProperty(format, out var stream)) continue;
                if (stream.ValueKind == JsonValueKind.String) Add(Text(movie, format));
                else foreach (string quality in new[] { "max", "1080", "720", "480", "360" }) Add(Text(stream, quality));
            }
            Add(Text(movie, "hls_h264"));
            Add(Text(movie, "hls"));
            Add(Text(movie, "hls_av1"));
            if (urls.Count == 0) continue;
            string title = Text(movie, "name");
            return new(title.Length == 0 ? "Официальный трейлер" : title, Text(movie, "thumbnail"), urls.ToArray());
        }
        return null;
    }
}
