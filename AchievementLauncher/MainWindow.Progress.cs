using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AchievementLauncher;

internal sealed record ProgressSample(DateTime When, int Unlocked, int Total);

public partial class MainWindow
{
    private readonly DispatcherTimer _presenceTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(16) };
    private SteamGame? _running;
    private bool _checking;
    private AchievementItem? _next;
    private string? _shownHint;
    private string? _lastAccount;
    private Dictionary<string, List<ProgressSample>>? _history;
    private static string HistoryFile => Path.Combine(AppDataDir, "progress.dat");

    private void StartTracking()
    {
        _presenceTimer.Tick += async (_, _) => await ScanGamesAsync();
        _hintTimer.Tick += (_, _) =>
        {
            if (!NextPanel.IsMouseOver && !NextPanel.IsKeyboardFocusWithin) HideHint();
        };
        _presenceTimer.Start();
        _ = ScanGamesAsync();
    }

    internal static uint RunningApp(Dictionary<string,uint> folders, uint preferred)
    {
        uint result = 0;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (result == preferred && preferred != 0) continue;
                    if (process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero ||
                        IsNonGameHelperProcess(process.ProcessName)) continue;
                    string? folder = Path.GetDirectoryName(process.MainModule?.FileName);
                    while (!string.IsNullOrEmpty(folder))
                    {
                        if (folders.TryGetValue(folder, out var id))
                        {
                            if (result == 0 || preferred == id) result = id;
                            break;
                        }
                        folder = Path.GetDirectoryName(folder);
                    }
                }
                catch { } // Other users' windows and protected processes can be inaccessible.
            }
        }
        return result;
    }

    private async Task ScanGamesAsync()
    {
        if (_checking || _disconnecting || _closing || !_settings.AutoTrack || !_isGamesLoaded) return;
        _checking = true;
        try
        {
            var folders = new Dictionary<string,uint>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in _allGames)
                if (game.IsInstalled && !string.IsNullOrEmpty(game.InstallFolder))
                    folders.TryAdd(Path.TrimEndingDirectorySeparator(game.InstallFolder), game.AppId);
            if (folders.Count == 0) return;
            uint preferred = _currentGame?.AppId ?? 0;
            int epoch = _sessionEpoch;
            uint id = await Task.Run(() => RunningApp(folders, preferred));
            if (_closing || _disconnecting || epoch != _sessionEpoch || !_settings.AutoTrack) return;
            if (_manualStopId != 0)
            {
                if (id == _manualStopId) _absentScans = 0;
                else if (id == 0 && ++_absentScans >= 2) _manualStopId = 0;
            }
            var detected = _allGames.FirstOrDefault(g => g.AppId == id);
            if (detected != _running)
            {
                if (_running != null) _running.IsRunning = false;
                _running = detected;
                _shownHint = null;
                HideHint();
                ActiveGameButton.Visibility = detected == null ? Visibility.Collapsed : Visibility.Visible;
                if (detected == null) return;
                detected.IsRunning = true;
                ActiveGameLabel.Text = "▶  " + detected.Name;
                if (id != _manualStopId && !_isConnectingSteam && _steamLock.CurrentCount > 0 && _autoSaveTimer?.IsEnabled != true &&
                    (_connectedAppId == 0 || _connectedAppId == id) && TabAchievements.IsChecked == true &&
                    !SettingsOverlay.IsVisible && !AchievementDetailOverlay.IsVisible && !RouteOverlay.IsVisible &&
                    !UpdateOverlay.IsVisible && !SearchBox.IsKeyboardFocusWithin && !AchSearchBox.IsKeyboardFocusWithin &&
                    (_currentGame?.AppId ?? 0) == preferred)
                    await FollowRunningAsync();
            }
            if (_running == null || _currentGame != _running || !IsSteamConnectedToCurrentGame() ||
                _autoSaveTimer?.IsEnabled == true || !_steamLock.Wait(0)) return;
            try
            {
                if (_achievements.Any(a => a.HasLocalEdit)) return;
                var session = _session!;
                var latest = (await session.SendAsync(new())).Items!;
                if (_closing || _session != session || _currentGame != detected || !IsSteamConnectedToCurrentGame() ||
                    _achievements.Any(a => a.HasLocalEdit)) return;
                if (latest.Count == 0) return;
                var unlocked = latest.Where(a => a.State).Select(a => a.Identifier).ToHashSet();
                if (latest.Count != _achievements.Count || _achievements.Any(a => a.IsUnlocked != unlocked.Contains(a.Id)))
                {
                    FillAchievementsList(latest);
                    RecordProgress();
                    _ = LoadRarityForCurrentAchievementsAsync(id, _iconCts?.Token ?? CancellationToken.None);
                }
                else RefreshProgress();
            }
            finally { _steamLock.Release(); }
        }
        catch (Exception ex) { LogCrash(ex); }
        finally { _checking = false; }
    }

    private async void ActiveGame_Click(object sender, RoutedEventArgs e)
    {
        _manualStopId = 0;
        _shownHint = null;
        await FollowRunningAsync();
    }

    private async Task FollowRunningAsync()
    {
        if (_disconnecting || _running == null || _isConnectingSteam || _closing || _autoSaveTimer?.IsEnabled == true || _steamLock.CurrentCount == 0) return;
        var game = _running;
        if (_currentGame != game)
        {
            if (!GamesList.Items.Contains(game)) ShowAllGames_Click(this, new RoutedEventArgs());
            GamesList.SelectedItem = game;
            GamesList.ScrollIntoView(game);
        }
        if (_currentGame != game) return;
        TabAchievements.IsChecked = true;
        if (!IsSteamConnectedToCurrentGame()) await LoadAchievementsAsync(game.AppId);
        RefreshProgress();
    }

    internal static AchievementItem? Recommend(IEnumerable<AchievementItem> source) =>
        source.Where(a => !a.IsUnlocked && !a.IsHidden && !a.IsDlcAchievement && !string.IsNullOrWhiteSpace(a.Name))
            .OrderByDescending(a => a.RarityPercent).ThenByDescending(a => a.IsPinned).FirstOrDefault();

    private void RecordProgress()
    {
        if (!IsSteamConnectedToCurrentGame() || _achievements.Count == 0) return;
        try
        {
            string account = GetCurrentPinUserKey();
            if (account == "guest") return;
            _lastAccount = account;
            string key = MakePinStorageKey(_lastSelectedAppId, account);
            if (_history == null) return;
            if (!_history.TryGetValue(key, out var samples)) _history[key] = samples = [];
            int count = _achievements.Count(a => a.IsUnlocked);
            if (samples.Count == 0 || samples[0].Unlocked != count || samples[0].Total != _achievements.Count)
            {
                samples.Insert(0, new(DateTime.Now, count, _achievements.Count));
                if (samples.Count > 12) samples.RemoveAt(12);
                PrivacyStorageService.SaveProtectedJson(HistoryFile, _history);
            }
        }
        catch (Exception ex) { LogCrash(ex); }
        RefreshProgress();
    }

    private void RefreshProgress()
    {
        if (NextPanel == null || PersonalStats == null) return;
        bool connected = IsSteamConnectedToCurrentGame();
        var key = _lastAccount == null ? "" : MakePinStorageKey(_lastSelectedAppId, _lastAccount);
        var samples = _history?.GetValueOrDefault(key);
        var sample = samples?.FirstOrDefault();
        _next = connected ? Recommend(_achievements) : null;
        NextFromCard.Visibility = _next == null ? Visibility.Collapsed : Visibility.Visible;
        NextFromCard.ToolTip = _next?.Name;
        int total = connected ? _achievements.Count : sample?.Total ?? 0;
        int count = connected ? _achievements.Count(a => a.IsUnlocked) : sample?.Unlocked ?? 0;
        PersonalBar.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
        PersonalBar.Maximum = Math.Max(1, total);
        PersonalBar.Value = count;
        PersonalStats.Text = total > 0 ? (connected ? (UiLanguage.UseCatalog ? UiLanguage.Text("Unlocked") : "Открыто") : (UiLanguage.UseCatalog ? UiLanguage.Text("Latest record") : "Последняя запись")) + $"   {count} / {total}  ·  {(double)count / total:P0}" :
            connected ? (UiLanguage.UseCatalog ? UiLanguage.Text("No achievement data") : "Нет данных о достижениях") : (UiLanguage.UseCatalog ? UiLanguage.Text("Connect to load your progress") : "Подключитесь к игре для загрузки прогресса");
        HistoryText.Text = samples == null ? "" : string.Join("    ·    ", samples.Take(3).Select(s => $"{s.When:dd.MM HH:mm}   {s.Unlocked}/{s.Total}"));
        HistoryText.ToolTip = samples == null ? null : string.Join("\n", samples.Select(s => $"{s.When:g}   {s.Unlocked}/{s.Total}"));

        if (_next == null || _running == null || _currentGame != _running || !_settings.AutoTrack ||
            TabAchievements.IsChecked != true || AchievementDetailOverlay.IsVisible || RouteOverlay.IsVisible ||
            SettingsOverlay.IsVisible || UpdateOverlay.IsVisible)
        {
            HideHint();
            return;
        }
        string hint = key + ":" + _next.Id;
        ShowHint(_next, hint);
    }

    internal void ShowHint(AchievementItem next, string hint)
    {
        bool same = _shownHint == hint;
        if (same && NextPanel.Visibility != Visibility.Visible) return;
        NextPanel.DataContext = next;
        NextTitle.Text = next.Name;
        NextReason.Text = next.RarityPercent is double rate ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked by {rate:0.##}% of players · estimate by rarity") : $"Получили {rate:0.##}% игроков · оценка по редкости") :
            (UiLanguage.UseCatalog ? UiLanguage.Text("Suggested goal · no rarity data") : "Возможная цель · данных о редкости нет");
        if (same) return;
        _shownHint = hint;
        NextPanel.Visibility = Visibility.Visible;
        if (!_settings.ReducedMotion) NextPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    internal void HideHint()
    {
        _hintTimer.Stop();
        NextPanel.Visibility = Visibility.Collapsed;
        NextPanel.DataContext = null;
    }

    private void HideNext_Click(object sender, RoutedEventArgs e) => HideHint();
    private void NextGuide_Click(object sender, RoutedEventArgs e)
    {
        HideHint();
        if (_next != null) OpenGuide(_next);
    }

    private void GuideForRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AchievementItem item }) OpenGuide(item);
    }
}
