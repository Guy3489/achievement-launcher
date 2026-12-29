using Microsoft.Web.WebView2.Core;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using VideoView = Microsoft.Web.WebView2.Wpf.WebView2;

namespace AchievementLauncher;

internal sealed record VideoSite(string Id, string Name, string Host, string VideoPath)
{
    internal static readonly VideoSite[] All =
    [
        new("rutube", "RUTUBE", "rutube.ru", @"^/video/[a-f0-9]{32}/?$"),
        new("vk", "VK Видео", "vkvideo.ru", @"^/video-?[0-9]+_[0-9]+/?$"),
        new("daily", "Dailymotion", "dailymotion.com", @"^/video/[a-z0-9]+/?$")
    ];

    internal string Search(string game)
    {
        string query = Uri.EscapeDataString(game.Trim() + (Id == "daily" ? " official trailer" : " трейлер"));
        return Id switch
        {
            "rutube" => "https://rutube.ru/search/?query=" + query,
            "vk" => "https://vkvideo.ru/?q=" + query,
            _ => "https://www.dailymotion.com/search/" + query + "/videos"
        };
    }

    internal bool Allows(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0 &&
        (u.Host == Host || u.Host == "www." + Host);

    internal string? Match(string game, string json)
    {
        static string Words(string s) => " " + Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\d]+", " ").Trim() + " ";
        string title = Words(game);
        if (title == "  ") return null;
        foreach (var row in JsonSerializer.Deserialize<string[][]>(json) ?? [])
        {
            if (row is not [string link, string label] || !Allows(link)) continue;
            var url = new Uri(link);
            if (!Regex.IsMatch(url.AbsolutePath, VideoPath, RegexOptions.IgnoreCase)) continue;
            var text = Words(label);
            if (!text.Contains(title) || !(text.Contains(" trailer ") || text.Contains(" трейлер "))) continue;
            if (Regex.IsMatch(text, @" (fan|fanmade|concept|reaction|reacts|parody|unofficial|fake|review|реакция|концепт|фанатский|обзор|неофициальный|пародия) ")) continue;
            if (!Regex.IsMatch(text, @" (official|официальный|релизный|launch|release) ")) continue;
            return url.GetLeftPart(UriPartial.Path);
        }
        return null;
    }
}

public partial class MainWindow
{
    private VideoView? _siteView;
    private bool _syncingSource;

    private void PickSource(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSource || !VideoVisible || SourcePicker.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _sourceOverride = value;
        _ = OpenOfficialReleaseVideoInsideAreaAsync(true);
    }

    private void CloseSite()
    {
        if (_siteView == null) return;
        if (!_closing) _videoLoadCts?.Cancel();
        var view = _siteView;
        _siteView = null;
        ProviderSlot.Children.Remove(view);
        ProviderSlot.Visibility = Visibility.Collapsed;
        view.Dispose();
    }

    // Only public video links and their displayed titles are considered. No private API or account token.
    private const string VideoLinks = """
        Array.from(document.querySelectorAll('a[href*="/video"]')).slice(0,100).map(a => [
          a.href.slice(0,512),
          [a.title,a.getAttribute('aria-label'),a.innerText,a.querySelector('img')?.alt]
            .filter(Boolean).join(' ').slice(0,400)])
        """;

    private async Task ShowSitesAsync(uint appId, VideoSite[] sites)
    {
        if (!VideoVisible || _currentGame?.AppId != appId || _closing) return;
        string game = _currentGame.Name;
        _videoLoadCts?.Cancel();
        _videoLoadCts?.Dispose();
        _videoLoadCts = new();
        var ct = _videoLoadCts.Token;
        int session = ++_videoLoadGen;
        ++_autoAttempt;
        _loadedVideoAppId = 0;
        _onYouTube = false;
        ReleaseVideoWebView.Visibility = Visibility.Hidden;
        VideoRecovery.Visibility = YouTubeSlot.Visibility = Visibility.Collapsed;
        ProviderSlot.Visibility = Visibility.Visible;
        bool Current() => session == _videoLoadGen && !ct.IsCancellationRequested && VideoVisible &&
            GetSelectedGameAppId() == appId;
        foreach (var site in sites)
        {
            if (!Current()) return;
            VideoStatusText.Text = site.Name + (UiLanguage.UseCatalog ? UiLanguage.Text(" · finding trailer…") : " · поиск трейлера…");
            var view = _siteView = CreatePlayer(ProviderSlot);
            try
            {
                await _webViewInitLock.WaitAsync(ct);
                try
                {
                    var env = await GetSharedWebViewEnvAsync();
                    if (!Current()) return;
                    await view.EnsureCoreWebView2Async(env);
                }
                finally { _webViewInitLock.Release(); }
                if (!Current()) return;
                var core = view.CoreWebView2 ?? throw new InvalidOperationException();
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.DownloadStarting += (_, e) => e.Cancel = true;
                core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                bool chosen = false;
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (!Current() || !e.IsUserInitiated || !site.Allows(e.Uri)) return;
                    chosen = true;
                    core.Navigate(e.Uri);
                };
                core.NavigationStarting += (_, e) =>
                {
                    if (!site.Allows(e.Uri)) e.Cancel = true;
                    else if (e.IsUserInitiated) chosen = true;
                };
                view.PreviewMouseDown += (_, _) => chosen = true;
                view.PreviewKeyDown += (_, _) => chosen = true;
                var firstPage = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                core.DOMContentLoaded += (_, _) => firstPage.TrySetResult(true);
                core.NavigationCompleted += (_, e) =>
                {
                    if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                        firstPage.TrySetResult(false);
                };
                string search = site.Search(game);
                core.Navigate(search);
                if (await firstPage.Task.WaitAsync(TimeSpan.FromSeconds(10), ct))
                {
                    for (int n = 0; n < 10 && Current() && !chosen; n++)
                    {
                        await Task.Delay(n == 0 ? 300 : 550, ct);
                        if (!Current()) return;
                        if (Uri.TryCreate(core.Source, UriKind.Absolute, out var currentUrl) &&
                            Regex.IsMatch(currentUrl.AbsolutePath, site.VideoPath)) { chosen = true; break; }
                        var json = await view.ExecuteScriptAsync(VideoLinks);
                        if (!Current()) return;
                        if (chosen) break;
                        if (site.Match(game, json) is not { } link) continue;
                        VideoStatusText.Text = site.Name + (UiLanguage.UseCatalog ? UiLanguage.Text(" · trailer by game title") : " · трейлер по названию игры");
                        core.Navigate(link);
                        return;
                    }
                    if (!Current()) return;
                    if (chosen || site == sites[^1])
                    {
                        VideoStatusText.Text = chosen ? site.Name : site.Name + (UiLanguage.UseCatalog ? UiLanguage.Text(" · select a video from the results") : " · выберите ролик в результатах поиска");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!Current()) return;
                if (ex is not TimeoutException and not OperationCanceledException) LogCrash(ex);
            }
            if (!Current()) return;
            ProviderSlot.Children.Remove(view);
            view.Dispose();
            _siteView = null;
        }
        ProviderSlot.Visibility = Visibility.Collapsed;
        VideoStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Video site unavailable. Try another source or press ↻.") : "Нет ответа от видеоплощадки. Выберите другой источник или нажмите ↻.");
        VideoRecovery.Visibility = Visibility.Visible;
    }
}
