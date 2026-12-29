using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace AchievementLauncher;

public partial class MainWindow
{
    private bool _readingLibrary;
    private SteamClientState? _scannedClient;
    private string? _libraryAccount;
    private bool _publicList;
    private HashSet<uint> _indexedApps = [];
    private bool _checkingClient;
    private readonly DispatcherTimer _steamWatch = new() { Interval = TimeSpan.FromSeconds(6) };

    private bool BusyWithGame => _session != null || _isConnectingSteam || _disconnecting ||
        _autoSaveTimer?.IsEnabled == true || _achievements.Any(a => a.HasLocalEdit);

    private void RefreshLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (BusyWithGame)
        {
            ShowToast(UiLanguage.UseCatalog ? UiLanguage.Text("Save changes and disconnect from the game first.") :
                "Сохраните изменения и отключитесь от игры перед проверкой.");
            return;
        }
        LoadGames();
    }

    private void OpenSteam_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var started = Process.Start(new ProcessStartInfo("steam://open/games") { UseShellExecute = true });
            SteamSyncNote.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Sign in to Steam. The library will refresh automatically.") :
                "Войдите в Steam. Список обновится автоматически.";
            _steamWatch.Tick -= CheckSteamLogin;
            _steamWatch.Tick += CheckSteamLogin;
            _steamWatch.Interval = TimeSpan.FromSeconds(2);
            _steamWatch.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SteamSyncNote.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Open Steam manually, then refresh.") :
                "Откройте Steam вручную и нажмите ↻.";
        }
    }

    private async void CheckSteamLogin(object? sender, EventArgs e)
    {
        if (_closing || _readingLibrary || _checkingClient || BusyWithGame) return;
        _checkingClient = true;
        try
        {
            var state = await Task.Run(SteamLibrary.State);
            if (_closing || _readingLibrary || BusyWithGame || state == _scannedClient) return;
            LoadGames();
        }
        finally { _checkingClient = false; }
    }

    private void SetSyncNote()
    {
        if (_scannedClient is not { } state) return;
        
        OpenSteam.Visibility = state.Running ? Visibility.Collapsed : Visibility.Visible;
        SteamSyncNote.Text = !state.Running
            ? (UiLanguage.UseCatalog ? UiLanguage.Text("Steam is closed. Open it to check your library.") : "Steam закрыт. Запустите его для сверки игр.")
            : state.Active == null
                ? (UiLanguage.UseCatalog ? UiLanguage.Text("Sign in to Steam. The list will refresh automatically.") : "Войдите в Steam. Список обновится сам.")
                : _publicList ? ""
                : SteamLibrary.OnlineEnabled ? (UiLanguage.UseCatalog ? UiLanguage.Text("Steam Web API unavailable · local list") : "Steam Web API недоступен · локальный список")
                : _indexedApps.Count == 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("Check Steam library folders, then press ↻") : "Проверьте папки библиотеки в Steam и нажмите ↻.")
                : "";
        SteamSyncNote.Visibility = SteamSyncNote.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClearMissingSelection()
    {
        if (_currentGame == null) return;
        _currentGame.PropertyChanged -= CurrentGame_PropertyChanged;
        _currentGame = null;
        _lastSelectedAppId = 0;
        _translationCts?.Cancel();
        _iconCts?.Cancel();
        _detailsCts?.Cancel();
        _translationKey = null;
        StopReleaseVideoPlayback();
        ApplyBannerVisual(null);
        ClearAchievementsList();
        SelectedGameTitle.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Select a game") : "Выберите игру";
        DescriptionToggle.IsChecked = false;
        GameDescriptionText.Text = GameMetaText.Text = "";
        GameDescriptionText.ToolTip = null;
        GameFacts.ItemsSource = null;
        UpdateConnectionButtonsState();
    }

    private async void LoadGames()
    {
        if (_readingLibrary || _closing || BusyWithGame) return;
        _readingLibrary = true;
        RefreshLibrary.IsEnabled = false;
        _gameTypeScanCts?.Cancel();
        _gameTypeScanCts?.Dispose();
        _gameTypeScanCts = new CancellationTokenSource();
        var ct = _gameTypeScanCts.Token;
        _catalogScanning = false;
        LibraryStatusText.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Checking Steam library…") : "Проверка библиотеки Steam…";
        try
        {
            var state = await Task.Run(SteamLibrary.State, ct);
            if (ct.IsCancellationRequested || _closing) return;
            string? account = await Task.Run(() => SteamGameLoader.Account(state), ct);
            var online = SteamLibrary.OwnedGames(state.Active, ct);
            _indexedApps = await Task.Run(() => SteamLibrary.InstalledIndexFromClient(SteamGameLoader.GetSteamPath()), ct);
            var games = await Task.Run(() => NormalizeGamesList(SteamGameLoader.LoadAllLibraryGames(account, _indexedApps)), ct);
            if (_closing || ct.IsCancellationRequested || BusyWithGame) return;
            if (!_isGamesLoaded) ReadPlans();
            if (_libraryAccount != account)
            {
                ClearMissingSelection();
                _lastAccount = account;
            }
            _libraryAccount = account;
            _scannedClient = state;
            _publicList = false;
            if (_currentGame is { } selected)
            {
                int index = games.FindIndex(g => g.AppId == selected.AppId);
                if (index >= 0)
                {
                    var updated = games[index];
                    selected.IsInstalled = updated.IsInstalled;
                    selected.InstallFolder = updated.InstallFolder;
                    selected.IsFromOtherAccount = updated.IsFromOtherAccount;
                    selected.OwnerSteamId = updated.OwnerSteamId;
                    if (SteamGameLoader.IsPlaceholderName(selected.Name)) selected.Name = updated.Name;
                    if (updated.ParentStoreId > 0) selected.ParentStoreId = updated.ParentStoreId;
                    if (updated.StoreType.Length > 0) selected.StoreType = updated.StoreType;
                    games[index] = selected;
                }
            }
            if (_running != null)
            {
                _running.IsRunning = false;
                _running = null;
                ActiveGameButton.Visibility = Visibility.Collapsed;
                HideHint();
            }
            BindLibrary(games);
            SetSyncNote();
            if (state.Active != null && SteamLibrary.OnlineEnabled)
            {
                SteamSyncNote.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Checking the Steam profile…") : "Сверяем с профилем Steam…";
                SteamSyncNote.Visibility = Visibility.Visible;
            }
            var published = await online;
            if (ct.IsCancellationRequested || _closing) return;
            if (published != null && (await Task.Run(SteamLibrary.State, ct)) == state)
            {
                // Assemble additions away from the dispatcher. Only merge back into this scan.
                var additions = await Task.Run(() =>
                {
                    var added = new List<SteamGame>();
                    var known = games.Select(g => g.AppId).ToHashSet();
                    SteamLibrary.Merge(added, published.Where(p => !known.Contains(p.Key)).ToDictionary());
                    return added;
                }, ct);
                if (ct.IsCancellationRequested || _closing) return;
                games.AddRange(additions);
                SteamLibrary.Merge(games, published);
                _publicList = true;
            }
            if (_currentGame != null && !games.Contains(_currentGame) && !BusyWithGame)
            {
                var replacement = games.FirstOrDefault(g => g.AppId == _currentGame.AppId);
                if (replacement == null) ClearMissingSelection();
                else
                {
                    _currentGame.IsInstalled = false;
                    _currentGame.InstallFolder = null;
                    _currentGame.IsFromOtherAccount = false;
                    _currentGame.Name = replacement.Name;
                    games[games.IndexOf(replacement)] = _currentGame;
                }
            }
            SetSyncNote();
            RefreshGamesListPreservingView();
            LibraryStatusText.Text = BuildLibrarySummaryText();
            if (!_presenceTimer.IsEnabled) StartTracking();
            else _ = ScanGamesAsync();
            _ = ClassifyLibraryGamesAsync(games.ToList(), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            LogCrash(ex);
            if (_closing) return;
            LibraryStatusText.Text = UiLanguage.UseCatalog ? UiLanguage.Text("Check Steam, then refresh ↻") : "Проверьте Steam и нажмите ↻";
            _scannedClient = SteamLibrary.State();
            _publicList = false;
            SetSyncNote();
        }
        finally
        {
            _readingLibrary = false;
            if (!_closing)
            {
                RefreshLibrary.IsEnabled = true;
                _steamWatch.Interval = TimeSpan.FromSeconds(6);
                if (!_steamWatch.IsEnabled)
                {
                    _steamWatch.Tick += CheckSteamLogin;
                    _steamWatch.Start();
                }
            }
        }
    }
}
