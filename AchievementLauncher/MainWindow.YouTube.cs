using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using VideoView = Microsoft.Web.WebView2.Wpf.WebView2;

namespace AchievementLauncher;

internal sealed record YouTubeClip(string Id, string Title, string Channel)
{
    internal static string? ParseId(string text)
    {
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) || u.Scheme != "https") return null;
        string? id = u.Host switch
        {
            "youtu.be" => u.AbsolutePath.Trim('/'),
            "www.youtube.com" or "m.youtube.com" or "youtube.com" or "www.youtube-nocookie.com" =>
                u.AbsolutePath == "/watch" ? System.Web.HttpUtility.ParseQueryString(u.Query)["v"] :
                Regex.Match(u.AbsolutePath, @"^/(?:embed|shorts|live)/([^/]+)/?$").Groups[1].Value,
            _ => null
        };
        return id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{11}\z") ? id : null;
    }

    private static string Normalize(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\d]+", " ").Trim();
    private static string Runs(JsonElement node, string key)
    {
        if (!node.TryGetProperty(key, out var obj)) return "";
        if (obj.TryGetProperty("simpleText", out var text)) return text.GetString() ?? "";
        if (!obj.TryGetProperty("runs", out var runs) || runs.ValueKind != JsonValueKind.Array) return "";
        return string.Concat(runs.EnumerateArray().Select(r => r.GetProperty("text").GetString()));
    }

    internal static List<YouTubeClip> ReadResults(string html)
    {
        var clips = new List<YouTubeClip>();
        var bytes = Encoding.UTF8.GetBytes(html);
        ReadOnlySpan<byte> remaining = bytes;
        ReadOnlySpan<byte> key = "\"videoRenderer\""u8;
        for (int i = 0; i < 80; i++)
        {
            int offset = remaining.IndexOf(key);
            if (offset < 0) break;
            remaining = remaining[(offset + key.Length)..];
            int colon = remaining[..Math.Min(16, remaining.Length)].IndexOf((byte)':');
            if (colon < 0) continue;
            remaining = remaining[(colon + 1)..];
            try
            {
                var reader = new Utf8JsonReader(remaining[..Math.Min(262144, remaining.Length)]);
                using var doc = JsonDocument.ParseValue(ref reader);
                var value = doc.RootElement;
                if (!value.TryGetProperty("videoId", out var videoId) || videoId.GetString() is not string id ||
                    !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{11}\z")) continue;
                string name = Runs(value, "title");
                string channel = Runs(value, "ownerText");
                if (channel.Length == 0) channel = Runs(value, "longBylineText");
                if (name.Length > 0) clips.Add(new(id, name, channel));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        }
        return clips;
    }

    internal static List<YouTubeClip> Find(string html, string game, string? studio)
    {
        string title = Normalize(game);
        if (title.Length == 0) return [];
        var candidates = new List<(YouTubeClip Clip, int Rank)>();
        foreach (var (id, name, channel) in ReadResults(html))
        {
            string n = " " + Normalize(name) + " ";
            if (!n.Contains(" " + title + " ") || (!n.Contains(" trailer ") && !n.Contains(" трейлер "))) continue;
            if (Regex.IsMatch(n, @" (fan|fanmade|concept|reaction|reacts|parody|unofficial|fake|review|реакция|концепт|фанатский|обзор) ")) continue;
            bool developer = !string.IsNullOrWhiteSpace(studio) && Normalize(studio) == Normalize(channel);
            bool official = n.Contains(" official ") || n.Contains(" официальный ");
            bool release = n.Contains(" launch ") || n.Contains(" release ") || n.Contains(" релизный ");
            if (!developer && !official && !release) continue;
            int score = (developer ? 8 : 0) + (official ? 4 : 0) + (release ? 2 : 0);
            if (n.Contains(" dlc ") || n.Contains(" update ")) score -= 5;
            candidates.Add((new(id, name, channel), score));
            if (candidates.Count >= 12) break;
        }
        return candidates.OrderByDescending(c => c.Rank).Select(c => c.Clip).DistinctBy(c => c.Id).Take(3).ToList();
    }
}

public partial class MainWindow
{
    private const string PlayerHost = "com.github.guy3489.achievementlauncher";
    private VideoView? _youtubeView, _routeView;
    private CancellationTokenSource? _routeVideoCts;
    private int _autoAttempt;
    private async Task AutoFallbackAsync(uint id, int attempt)
    {
        await Task.Delay(TimeSpan.FromSeconds(15));
        if (!_closing && attempt == _autoAttempt && !_onYouTube && VideoVisible && VideoSource == "auto" &&
            _activeVideoAppId == id && GetSelectedGameAppId() == id && _loadedVideoAppId == 0)
            await ShowYouTubeAsync(id);
    }

    private string? _sourceOverride;
    private string VideoSource => _sourceOverride ?? _settings.TrailerSource;
    private bool _onYouTube;
    private readonly Dictionary<uint,string> _manualVideos = new();

    private void TrailerSource_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || TrailerSourceBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _settings.TrailerSource = value;
        _sourceOverride = null;
        _loadedVideoAppId = 0;
        _videoLoadCts?.Cancel();
        SaveSettings();
        if (VideoVisible) _ = OpenOfficialReleaseVideoInsideAreaAsync(true);
    }

    private void VideoSearch_Click(object sender, RoutedEventArgs e)
    {
        _sourceOverride = "youtube";
        _ = OpenOfficialReleaseVideoInsideAreaAsync(true);
    }

    private void PlayCustomVideo_Click(object sender, RoutedEventArgs e)
    {
        var id = YouTubeClip.ParseId(CustomVideoUrl.Text);
        if (id == null) { VideoStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Enter a https://www.youtube.com/watch?v=… or https://youtu.be/… link") : "Нужна ссылка https://www.youtube.com/watch?v=… или https://youtu.be/…"); return; }
        _manualVideos[GetSelectedGameAppId()] = id;
        VideoSearch_Click(sender, e);
    }

    private async Task ShowYouTubeAsync(uint appId)
    {
        if (!VideoVisible || _currentGame?.AppId != appId) return;
        _videoLoadCts?.Cancel();
        _videoLoadCts?.Dispose();
        _videoLoadCts = new();
        var ct = _videoLoadCts.Token;
        int session = ++_videoLoadGen;
        _loadedVideoAppId = 0;
        _onYouTube = true;
        _ = RunVideoCommandAsync("window.launcherPause?.()");
        ReleaseVideoWebView.Visibility = Visibility.Hidden;
        VideoRecovery.Visibility = Visibility.Collapsed;
        YouTubeSlot.Visibility = Visibility.Visible;
        _youtubeView ??= CreatePlayer(YouTubeSlot);
        _manualVideos.TryGetValue(appId, out var manual);
        bool Current() => session == _videoLoadGen && !ct.IsCancellationRequested && VideoVisible &&
            GetSelectedGameAppId() == appId && _onYouTube;
        await PlayYouTubeAsync(_youtubeView, VideoStatusText, _currentGame.Name, _currentGame.Developer, manual,
            Current, () => _loadedVideoAppId = appId, () =>
            {
                _manualVideos.Remove(appId);
                _loadedVideoAppId = 0;
                YouTubeSlot.Visibility = Visibility.Collapsed;
                if (VideoSource == "auto" && manual == null) _ = ShowSitesAsync(appId, VideoSite.All);
                else VideoRecovery.Visibility = Visibility.Visible;
            }, ct);
    }

    private static VideoView CreatePlayer(Grid slot)
    {
        var view = new VideoView { DefaultBackgroundColor = System.Drawing.Color.FromArgb(15, 17, 21) };
        slot.Children.Add(view);
        return view;
    }

    private async Task PlayYouTubeAsync(VideoView view, TextBlock status, string game, string? developer,
        string? manual, Func<bool> current, Action ready, Action failed, CancellationToken ct)
    {
        view.Visibility = Visibility.Hidden;
        status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("YouTube · finding trailer…") : "YouTube · поиск трейлера…");
        try
        {
            List<YouTubeClip> matches;
            if (manual != null) matches = [new(manual, game, (UiLanguage.UseCatalog ? UiLanguage.Text("Selected video") : "Выбранный ролик"))];
            else
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                string url = "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(game + " official game trailer");
                string html = await _iconHttpClient.GetStringAsync(url, timeout.Token);
                matches = await Task.Run(() => YouTubeClip.Find(html, game, developer), ct);
            }
            if (!current()) return;
            if (matches.Count == 0) { status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No matching YouTube trailer.") : "Подходящий трейлер на YouTube не найден."); failed(); return; }
            await _webViewInitLock.WaitAsync(ct);
            try
            {
                if (!current()) return;
                if (view.CoreWebView2 == null)
                {
                    var env = await GetSharedWebViewEnvAsync();
                    if (!current()) return;
                    await view.EnsureCoreWebView2Async(env);
                    var initialized = view.CoreWebView2 ?? throw new IOException((UiLanguage.UseCatalog ? UiLanguage.Text("WebView2 could not start.") : "WebView2 не запустился."));
                    initialized.SetVirtualHostNameToFolderMapping(PlayerHost,
                        Path.Combine(AppContext.BaseDirectory, "Player"), CoreWebView2HostResourceAccessKind.Deny);
                    initialized.NavigationStarting += (_, args) =>
                    {
                        if (!args.Uri.StartsWith("https://" + PlayerHost + "/YouTube.html?", StringComparison.Ordinal))
                            args.Cancel = true;
                    };
                }
            }
            finally { _webViewInitLock.Release(); }
            if (!current()) return;
            var core = view.CoreWebView2 ?? throw new IOException((UiLanguage.UseCatalog ? UiLanguage.Text("WebView2 unavailable.") : "WebView2 недоступен."));
            string address = "https://" + PlayerHost + "/YouTube.html?session=" + Guid.NewGuid().ToString("N") +
                string.Concat(matches.Select(c => "&v=" + c.Id));
            bool responded = false;
            void Message(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
            {
                if (args.Source != address || !current()) return;
                string message;
                try { message = args.TryGetWebMessageAsString(); }
                catch (ArgumentException) { return; }
                if (message == "failed")
                {
                    responded = true;
                    view.Visibility = Visibility.Hidden;
                    status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("YouTube blocked playback or did not respond.") : "YouTube не разрешил воспроизведение или не ответил.");
                    failed();
                    return;
                }
                var parts = message.Split(':');
                if (parts.Length != 2 || parts[0] is not ("playing" or "ready" or "manual") ||
                    !int.TryParse(parts[1], out int i) || i < 0 || i >= matches.Count) return;
                if (parts[0] == "ready")
                {
                    status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("YouTube · starting trailer…") : "YouTube · запуск трейлера…");
                    return;
                }
                responded = true;
                if (parts[0] == "manual")
                {
                    status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Autoplay blocked. Press ▶ in the player.") : "Автозапуск заблокирован. Нажмите ▶ в плеере.");
                    ready();
                    return;
                }
                var clip = matches[i];
                status.Text = "YouTube · " + (clip.Channel.Length == 0 ? clip.Title : clip.Channel);
                ready();
            }
            if (view.Tag is EventHandler<CoreWebView2WebMessageReceivedEventArgs> prior) core.WebMessageReceived -= prior;
            EventHandler<CoreWebView2WebMessageReceivedEventArgs> handler = Message;
            view.Tag = handler;
            core.WebMessageReceived += handler;
            status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("YouTube · loading player…") : "YouTube · загрузка плеера…");
            core.Navigate(address);
            view.Visibility = Visibility.Visible;
            await Task.Delay(TimeSpan.FromSeconds(55), ct);
            if (!responded && current())
            {
                core.WebMessageReceived -= handler;
                view.Visibility = Visibility.Hidden;
                await view.ExecuteScriptAsync("window.launcherPause?.()");
                if (!current()) return;
                status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No response from YouTube. Try a different video.") : "YouTube не ответил. Попробуйте другой ролик.");
                failed();
            }
        }
        catch (Exception ex)
        {
            if (!current()) return;
            if (ex is not OperationCanceledException) LogCrash(ex);
            status.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Could not load YouTube. Check WebView2 and your connection.") : "Не удалось загрузить YouTube. Проверьте сеть и WebView2.");
            failed();
        }
    }

    private async Task YouTubeCommandAsync(string method)
    {
        try
        {
            if (_youtubeView?.CoreWebView2 != null)
                await _youtubeView.ExecuteScriptAsync("window." + method + "?.()");
        }
        catch (Exception ex) { if (!_closing) LogCrash(ex); }
    }

    private void RouteTrailer_Click(object sender, RoutedEventArgs e)
    {
        if (ActivePlan == null) return;
        _routeVideoCts?.Cancel();
        _routeVideoCts?.Dispose();
        _routeVideoCts = new();
        var token = _routeVideoCts.Token;
        RouteVideoOverlay.Visibility = Visibility.Visible;
        _routeView ??= CreatePlayer(RouteVideoSlot);
        _ = PlayYouTubeAsync(_routeView, RouteVideoStatus, ActivePlan.Name, null, null,
            () => !_closing && !token.IsCancellationRequested, () => { }, () => { }, token);
    }

    private void CloseRouteVideo_Click(object sender, RoutedEventArgs e)
    {
        _routeVideoCts?.Cancel();
        RouteVideoOverlay.Visibility = Visibility.Collapsed;
        _routeView?.Dispose();
        _routeView = null;
        RouteVideoSlot.Children.Clear();
    }
}
