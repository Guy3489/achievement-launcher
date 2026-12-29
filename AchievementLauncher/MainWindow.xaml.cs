using AchievementLauncher.Services;
using Microsoft.Web.WebView2.Core;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AchievementLauncher
{
    public sealed class AchievementVideoLink : INotifyPropertyChanged
    {
        private string _title = string.Empty;
        public string Title
        {
            get => _title;
            set { _title = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title))); }
        }

        private string _subtitle = string.Empty;
        public string Subtitle
        {
            get => _subtitle;
            set { _subtitle = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Subtitle))); }
        }

        private string _url = string.Empty;
        public string Url
        {
            get => _url;
            set { _url = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Url))); }
        }

        private BitmapSource? _thumbnail;
        public BitmapSource? Thumbnail
        {
            get => _thumbnail;
            set { _thumbnail = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class AchievementItem : INotifyPropertyChanged
    {
        private static readonly ConcurrentDictionary<string, SolidColorBrush> _brushCache = new(StringComparer.OrdinalIgnoreCase);
        public bool IsHidden { get; set; }
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        internal bool SteamState { get; set; }
        internal bool HasLocalEdit => SteamState != IsUnlocked;
        private bool _isUnlocked;
        public bool IsUnlocked
        {
            get => _isUnlocked;
            set
            {
                if (_isUnlocked == value) return;
                _isUnlocked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUnlocked)));
            }
        }
        private bool _isPinned;
        public bool IsPinned
        {
            get => _isPinned;
            set
            {
                if (_isPinned == value) return;
                _isPinned = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinGlyph)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinOpacity)));
            }
        }

        public string PinGlyph => IsPinned ? "📌" : "📍";
        public double PinOpacity => IsPinned ? 1.0 : 0.45;

        private bool _isDlcAchievement;
        public bool IsDlcAchievement
        {
            get => _isDlcAchievement;
            set
            {
                if (_isDlcAchievement == value) return;
                _isDlcAchievement = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDlcAchievement)));
            }
        }

        private DateTime? _unlockTime;
        public DateTime? UnlockTime
        {
            get => _unlockTime;
            set
            {
                if (Nullable.Equals(_unlockTime, value)) return;
                _unlockTime = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UnlockTime)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UnlockTimeText)));
            }
        }

        public string UnlockTimeText => UnlockTime.HasValue
            ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked {UnlockTime.Value:dd MMM yyyy}") : $"Получено {UnlockTime.Value:dd.MM.yyyy}")
            : string.Empty;

        private double? _rarityPercent;
        public double? RarityPercent
        {
            get => _rarityPercent;
            set
            {
                if (Nullable.Equals(_rarityPercent, value)) return;
                _rarityPercent = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RarityPercent)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RarityText)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RarityBgBrush)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RarityBorderBrush)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RarityTextBrush)));
            }
        }

        public string RarityText => AchievementRarityService.FormatRarityLabel(RarityPercent);

        public Brush RarityBgBrush => RarityPercent switch
        {
            null => CreateBrush("#1E242D"),
            < 1.0 => CreateBrush("#332611"),
            < 5.0 => CreateBrush("#2B1A3A"),
            < 15.0 => CreateBrush("#16283E"),
            < 40.0 => CreateBrush("#172E24"),
            _ => CreateBrush("#1F2630")
        };

        public Brush RarityBorderBrush => RarityPercent switch
        {
            null => CreateBrush("#313A47"),
            < 1.0 => CreateBrush("#D99B26"),
            < 5.0 => CreateBrush("#9B5DE5"),
            < 15.0 => CreateBrush("#3B82F6"),
            < 40.0 => CreateBrush("#2EA043"),
            _ => CreateBrush("#3A4556")
        };

        public Brush RarityTextBrush => RarityPercent switch
        {
            null => CreateBrush("#8E96A4"),
            < 1.0 => CreateBrush("#FFD166"),
            < 5.0 => CreateBrush("#D8B4FE"),
            < 15.0 => CreateBrush("#93C5FD"),
            < 40.0 => CreateBrush("#6EE7B7"),
            _ => CreateBrush("#A9B4C4")
        };

        private static SolidColorBrush CreateBrush(string hex) =>
            _brushCache.GetOrAdd(hex, h =>
            {
                var brush = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(h));
                brush.Freeze();
                return brush;
            });


        private BitmapSource? _icon;
        public BitmapSource? Icon
        {
            get => _icon;
            set
            {
                if (ReferenceEquals(_icon, value)) return;
                _icon = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private static readonly global::AchievementLauncher.Services.AppSettings _tabSettings = global::AchievementLauncher.Services.AppSettingsStore.Load();

        private void UpdateEmptyAchievementsOverlay(bool requiresLaunchToView = false)
        {
            if (FindName("LaunchRequiredOverlayText") is not TextBlock overlay)
                return;

            overlay.FontSize = 15;
            overlay.FontWeight = FontWeights.SemiBold;
            overlay.TextAlignment = TextAlignment.Center;
            overlay.TextWrapping = TextWrapping.Wrap;
            overlay.Opacity = 0.85;
            overlay.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            overlay.IsHitTestVisible = false;
            overlay.Margin = new Thickness(18);
            bool show = _displayedAchievements.Count == 0;
            overlay.Text = _currentGame == null ? (UiLanguage.UseCatalog ? UiLanguage.Text("Choose a game from the library or open My route.") : "Выберите игру в библиотеке или откройте «Мой маршрут».") :
                _achievements.Count > 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("No matches. Change the search or filter.") : "Совпадений нет. Измените поиск или фильтр.") :
                requiresLaunchToView ? (UiLanguage.UseCatalog ? UiLanguage.Text("Click Connect to load achievements.") : "Нажмите «Подключиться», чтобы запросить достижения.") :
                IsSteamConnectedToCurrentGame() ? (UiLanguage.UseCatalog ? UiLanguage.Text("No achievements available.") : "Нет доступных достижений.") : (UiLanguage.UseCatalog ? UiLanguage.Text("Loading achievements…") : "Загрузка достижений…");
            overlay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ApplyPinnedStateForApp(uint appId, IEnumerable<AchievementItem> items)
        {
            var pinnedIds = GetOrCreatePinnedList(appId, createIfMissing: false);
            if (pinnedIds.Count > 0)
            {
                var set = new HashSet<string>(pinnedIds, StringComparer.OrdinalIgnoreCase);
                foreach (var item in items)
                    item.IsPinned = !string.IsNullOrWhiteSpace(item.Id) && set.Contains(item.Id);
            }
            else
            {
                foreach (var item in items)
                    item.IsPinned = false;
            }
        }

        private string GetCurrentPinUserKey() => _session?.Initial.Account ?? "guest";

        private string MakePinStorageKey(uint appId, string? userKey = null)
        {
            string user = string.IsNullOrWhiteSpace(userKey) ? GetCurrentPinUserKey() : userKey.Trim();
            return $"{user}:{appId}";
        }

        private List<string> GetOrCreatePinnedList(uint appId, bool createIfMissing = false)
        {
            _settings.PinnedAchievementsByUserApp ??= new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            string key = MakePinStorageKey(appId);
            if (_settings.PinnedAchievementsByUserApp.TryGetValue(key, out var list) && list != null)
                return list;

            string guestKey = MakePinStorageKey(appId, "guest");
            if (!string.Equals(key, guestKey, StringComparison.OrdinalIgnoreCase) &&
                _settings.PinnedAchievementsByUserApp.TryGetValue(guestKey, out var guestList) &&
                guestList is { Count: > 0 })
            {
                var copied = new List<string>(guestList);
                if (createIfMissing)
                    _settings.PinnedAchievementsByUserApp[key] = copied;
                return copied;
            }

            if (!createIfMissing)
                return new List<string>();

            var created = new List<string>();
            _settings.PinnedAchievementsByUserApp[key] = created;
            return created;
        }

        private void MigrateLegacyPinnedAchievements()
        {
            _settings.PinnedAchievementsByUserApp = _settings.PinnedAchievementsByUserApp == null
                ? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, List<string>>(_settings.PinnedAchievementsByUserApp, StringComparer.OrdinalIgnoreCase);

            if (_settings.PinnedAchievementsByApp is not { Count: > 0 })
                return;

            foreach (var (appId, ids) in _settings.PinnedAchievementsByApp)
            {
                if (appId == 0 || ids == null || ids.Count == 0)
                    continue;

                string guestKey = MakePinStorageKey(appId, "guest");
                if (!_settings.PinnedAchievementsByUserApp.TryGetValue(guestKey, out var target))
                {
                    target = new List<string>();
                    _settings.PinnedAchievementsByUserApp[guestKey] = target;
                }

                foreach (var id in ids)
                {
                    if (!string.IsNullOrWhiteSpace(id) &&
                        !target.Any(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)))
                    {
                        target.Add(id);
                    }
                }
            }
        }

        private void BtnTogglePinAchievement_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            uint appId = _currentGame?.AppId ?? _lastSelectedAppId;
            if (sender is not Button btn || btn.DataContext is not AchievementItem item || appId == 0)
                return;

            item.IsPinned = !item.IsPinned;
            var list = GetOrCreatePinnedList(appId, createIfMissing: true);

            if (item.IsPinned)
            {
                if (!list.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
                    list.Add(item.Id);
            }
            else
            {
                list.RemoveAll(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase));
            }

            SaveSettings();
            RefreshPinnedAchievementBar();
            RebuildDisplayedAchievements();
        }

        private void BtnUnpinCurrentAchievement_Click(object sender, RoutedEventArgs e)
        {
            uint appId = _currentGame?.AppId ?? _lastSelectedAppId;
            if (_pinnedBarAchievement == null || appId == 0)
                return;

            string pinnedId = _pinnedBarAchievement.Id;
            _pinnedBarAchievement.IsPinned = false;

            var list = GetOrCreatePinnedList(appId, createIfMissing: false);
            if (list.Count > 0)
            {
                list.RemoveAll(id => string.Equals(id, pinnedId, StringComparison.OrdinalIgnoreCase));
                SaveSettings();
            }

            RefreshPinnedAchievementBar();
            RebuildDisplayedAchievements();
        }

        private const double BaseWidth = 1140.0;
        private const double BaseHeight = 720.0;
        private const double MaxFullscreenScale = 1.22;

        private enum AchievementFilterMode
        {
            All,
            Unlocked,
            Locked,
            Dlc,
            RarityUltraRare,
            RarityRare,
            RarityUncommon,
            RarityCommon,
            RarityVeryCommon
        }

        private sealed class AchievementIconManifestEntry
        {
            public string? Closed { get; set; }
            public string? Open { get; set; }
            public string? Name { get; set; }
            public string? Description { get; set; }
        }

        private sealed class CachedGameDetails
        {
            public uint ParentStoreId { get; set; }
            public string? Name { get; set; }
            public string? Developer { get; set; }
            public string? ReleaseDate { get; set; }
            public string? ShortDescription { get; set; }
            public string? HeaderImageUrl { get; set; }
            public Dictionary<string,string>? StoreFacts { get; set; }
            public string? StoreType { get; set; }
        }

        private sealed class AppSettings
        {
            public bool AutomaticUpdates { get; set; } = true;
            public bool StartLogo { get; set; } = true;
            public bool TabSidebar { get; set; } = _tabSettings.General.ToggleSidebarWithTab;
            public bool FastDiscussion { get; set; } = _tabSettings.Discussions.FastModeBlockHeavyAssets &&
                _tabSettings.Discussions.Mode != DiscussionsMode.WebViewFull;
            public bool AutoTrack { get; set; } = true;
            public string Language { get; set; } = "ru";
            public string DescriptionLocale { get; set; } = "off";
            public string GuideSource { get; set; } = "auto";
            public string TrailerSource { get; set; } = "auto";
            public bool AllowFullscreen { get; set; } = false;
            public Dictionary<string, List<string>> PinnedAchievementsByUserApp { get; set; } = new(StringComparer.OrdinalIgnoreCase);
            public bool PinAchievementsToTopOfList { get; set; } = true;
            public Dictionary<uint, List<string>> PinnedAchievementsByApp { get; set; } = new();
            public bool OpenLinksInSteam { get; set; } = false;
            public string ThemeMode { get; set; } = "dark";
            public int EffectsFps { get; set; } = 60;
            public string ParticleDensity { get; set; } = "medium";
            public string BitmapQuality { get; set; } = "high";
            public bool ShowAppIds { get; set; } = true;
            public bool CompactGamesList { get; set; } = false;
            public bool ShowAchievementDescriptions { get; set; } = true;
            public bool ReducedMotion { get; set; } = false;
            public bool ConfirmBulkActions { get; set; } = true;
            public bool RestoreLastGame { get; set; } = true;
            public bool DisconnectOnGameChange { get; set; } = true;
            public bool SidebarCollapsed { get; set; }
            public uint LastOpenedAppId { get; set; } = 0;
        }

        private sealed class SeasonParticle
        {
            public TranslateTransform Offset { get; init; } = null!;
            public RotateTransform Rotate { get; init; } = null!;
            public double X { get; set; }
            public double Y { get; set; }
            public double SpeedY { get; set; }
            public double SwayAmplitude { get; set; }
            public double SwaySpeed { get; set; }
            public double Phase { get; set; }
            public double Angle { get; set; }
            public double SpinSpeed { get; set; }
        }

        private sealed record ThemePalette(
            string BgMain, string BgPanel, string BgElevated, string BgHover, string BgSelected,
            string BgAchItem, string BgAchUnlocked, string BgAchUnlockedHover, string BgBannerSlot, string BgOverlay,
            string BorderSubtle, string BorderControl, string TextPrimary, string TextSecondary, string TextDescription,
            string AccentBlue, string AccentGreen, string AccentRed, string ScrollThumb, string ScrollThumbHover,
            string ScrollThumbDrag, string Label, string EffectKind);

        private static readonly HttpClient _iconHttpClient = CreateIconHttpClient();
        private static readonly string AppDataDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AchievementLauncher");
        private static readonly string IconsCacheDir = System.IO.Path.Combine(AppDataDir, "cache", "icons");
        private static readonly string RarityCacheDir = System.IO.Path.Combine(AppDataDir, "cache", "rarity");
        private static readonly string DetailsCacheDir = System.IO.Path.Combine(AppDataDir, "cache", "details");
        private static readonly string ProtectedSettingsPath = System.IO.Path.Combine(AppDataDir, "settings.dat");
        private static readonly string LegacySettingsPath = System.IO.Path.Combine(AppDataDir, "settings.json");
        private static readonly string CrashLogPath = System.IO.Path.Combine(AppDataDir, "crash.log");

        private static readonly ThemePalette DarkPalette = new(
            "#121417", "#181B20", "#1F2329", "#282D35", "#252C36", "#1C2026", "#1B2536", "#202D42", "#0F1115", "#99000000",
            "#262B33", "#323B48", "#F0F2F5", "#8E96A4", "#B5BCC7", "#3B82F6", "#2EA043", "#B62324",
            "#323842", "#4A5260", "#636D7E", (UiLanguage.UseCatalog ? UiLanguage.Text("Dark") : "Тёмная"), "none");

        private static readonly ThemePalette LightPalette = new(
            "#F3F5F8", "#FFFFFF", "#EAEFF5", "#DFE6EE", "#D5DFEC", "#F8FAFC", "#E6F0FF", "#D6E6FF", "#E2E8F0", "#660F172A",
            "#CBD5E1", "#94A3B8", "#0F172A", "#475569", "#334155", "#2563EB", "#16A34A", "#DC2626",
            "#94A3B8", "#64748B", "#475569", (UiLanguage.UseCatalog ? UiLanguage.Text("Light") : "Светлая"), "none");

        private static readonly ThemePalette SpringPalette = new(
            "#111916", "#16211D", "#1E2D27", "#273A32", "#23362E", "#192621", "#172C33", "#1D3740", "#0D1411", "#9909120F",
            "#263830", "#354F44", "#ECFDF5", "#8FB3A3", "#BCE0D0", "#34D399", "#22C55E", "#D9534F",
            "#354F44", "#4D7061", "#68917F", (UiLanguage.UseCatalog ? UiLanguage.Text("Spring") : "Весна"), "spring");

        private static readonly ThemePalette SummerPalette = new(
            "#10171D", "#15202A", "#1C2C39", "#253A4B", "#213647", "#182632", "#142B3E", "#19364E", "#0B1218", "#9909121A",
            "#253848", "#345066", "#F0F9FF", "#8EB2C9", "#BAE0F5", "#0EA5E9", "#10B981", "#E11D48",
            "#345066", "#4B718F", "#6691B3", (UiLanguage.UseCatalog ? UiLanguage.Text("Summer") : "Лето"), "summer");

        private static readonly ThemePalette AutumnPalette = new(
            "#191411", "#221B17", "#2D231D", "#3B2D25", "#362921", "#261E19", "#1E2633", "#243042", "#130F0C", "#99120D0A",
            "#3A2D24", "#544134", "#FDF6EE", "#B89D8A", "#DEC8B8", "#EA580C", "#65A30D", "#C2410C",
            "#544134", "#735947", "#91725B", (UiLanguage.UseCatalog ? UiLanguage.Text("Autumn") : "Осень"), "autumn");

        private static readonly ThemePalette WinterPalette = new(
            "#0F151E", "#141D29", "#1B2737", "#243449", "#203044", "#172230", "#172A40", "#1D3550", "#0A1018", "#99080E17",
            "#233347", "#334A66", "#F1F7FF", "#8FA8C4", "#C3D7EC", "#60A5FA", "#2DD4BF", "#E11D48",
            "#334A66", "#4A6A91", "#658BB8", (UiLanguage.UseCatalog ? UiLanguage.Text("Winter") : "Зима"), "winter");

        private readonly Dictionary<uint, BitmapImage> _bannerCache = new();
        private readonly ConcurrentDictionary<(uint AppId, string AchId, bool Unlocked), BitmapSource> _iconCache = new();
        private readonly ConcurrentDictionary<uint, Dictionary<string, AchievementIconManifestEntry>> _manifestCache = new();
        private readonly ConcurrentDictionary<uint, SemaphoreSlim> _manifestLocks = new();
        private readonly ConcurrentDictionary<string, byte> _inFlightIcons = new();
        private readonly ConcurrentDictionary<uint, LicenseCheckResult> _licenseCache = new();
        private readonly ConcurrentDictionary<uint, byte> _gameNameRefreshInProgress = new();
        private readonly SemaphoreSlim _steamLock = new(1, 1);
        private readonly SemaphoreSlim _visibleIconSemaphore = new(12);
        private readonly SemaphoreSlim _bgIconSemaphore = new(4);
        private readonly GitHubUpdateService _updateService = new();
        private readonly AchievementRarityService _rarityService = new(RarityCacheDir);
        private readonly List<SeasonParticle> _seasonParticles = new();
        private readonly Stopwatch _seasonStopwatch = new();

        private List<SteamGame> _allGames = new();
        private readonly List<AchievementItem> _achievements = new();
        private List<AchievementItem> _displayedAchievements = new();
        private SteamGame? _currentGame;
        private AchievementItem? _selectedDetailAchievement;
        private AchievementItem? _pinnedBarAchievement;
        private CancellationTokenSource? _achDetailCts;
        private AppSettings _settings = new();
        private uint _lastSelectedAppId;
        private uint _connectedAppId;
        private uint _autoSaveAppId;
        private long _connectGeneration;
        private bool _isConnectingSteam;
        private AchievementFilterMode _achFilter = AchievementFilterMode.All;
        private string _achSortMode = "Default";
        private Shelf _shelf = Shelf.All;
        private bool _descending;
        private CancellationTokenSource? _gameTypeScanCts;
        private bool _isSidebarOpen = true;
        private bool _isGamesLoaded;
        private bool _isLoadingSettings = true;
        private bool _restoredLastGame;
        private bool _isSyncingAchievements;
        private bool _isDownloadingUpdate;
        private UpdateCheckResult? _pendingUpdateInfo;
        private uint _statsReadyAppId;
        private bool _closing;
        private bool _currentGameHasLicense = true;
        private double _lastSeasonSeconds;
        private string _activeEffectKind = "none";
        private CancellationTokenSource? _iconCts;
        private CancellationTokenSource? _detailsCts;
        private CancellationTokenSource? _updateCts;
        private CancellationTokenSource? _connectCts;
        private CancellationTokenSource? _videoLoadCts;
        private ScrollViewer? _achievementsScrollViewer;
        private DispatcherTimer? _gameProcessMonitorTimer;

        private uint _monitoredGameAppId;
        private string? _monitoredGameInstallDirectory;
        private bool _gameProcessWasSeen;
        private bool _isCheckingGameProcesses;
        private DispatcherTimer? _toastTimer;
        private DispatcherTimer? _seasonTimer;
        private DispatcherTimer? _autoSaveTimer;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool ShowAppIds
        {
            get => _settings.ShowAppIds;
            set { _settings.ShowAppIds = value; OnPropertyChanged(nameof(ShowAppIds)); }
        }

        public bool ShowAchievementDescriptions
        {
            get => _settings.ShowAchievementDescriptions;
            set { _settings.ShowAchievementDescriptions = value; OnPropertyChanged(nameof(ShowAchievementDescriptions)); }
        }

        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private static HttpClient CreateIconHttpClient()
        {
            var handler = new SocketsHttpHandler
            {
                MaxConnectionsPerServer = 16,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(18) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xml,application/xhtml+xml,image/avif,image/webp,*/*;q=0.8");
            return client;
        }

        private static void LogCrash(Exception? ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(AppDataDir);
                string safeDetails = ex.ToString();
                safeDetails = Regex.Replace(safeDetails, @"(?<!\d)\d{17}(?!\d)", "[STEAM_ID]");
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(userProfile))
                    safeDetails = safeDetails.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
                string existingLog = PrivacyStorageService.LoadProtectedJson<string>(CrashLogPath) ?? string.Empty;
                string updatedLog = existingLog + $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {safeDetails}\n---\n";
                if (updatedLog.Length > 500_000)
                    updatedLog = updatedLog[^500_000..];
                PrivacyStorageService.SaveProtectedJson(CrashLogPath, updatedLog);
            }
            catch { }
        }

        public MainWindow()
        {
            UiLanguage.Apply(this, "ru");
            InitializeComponent();
            PopulateInterfaceLanguages();
            var workArea = SystemParameters.WorkArea;
            Width = Math.Min(Width, workArea.Width);
            Height = Math.Min(Height, workArea.Height);
            DataContext = this;
            foreach (var dir in new[] { IconsCacheDir, RarityCacheDir, DetailsCacheDir })
            {
                try { Directory.CreateDirectory(dir); }
                catch (Exception ex) { LogCrash(ex); }
            }

            if (AchievementsList != null)
            {
                AchievementsList.ItemsSource = _displayedAchievements;
                AchievementsList.Loaded += AchievementsList_Loaded;
            }

            if (GamesList != null)
            {
                GamesList.AddHandler(
                    ScrollViewer.ScrollChangedEvent,
                    new ScrollChangedEventHandler(GamesList_ScrollChanged));
            }

            SizeChanged += MainWindow_SizeChanged;
            StateChanged += MainWindow_StateChanged;
            SourceInitialized += (_, _) => ApplyWindowMaximizePolicy();
            WindowViewport.SizeChanged += (_, _) => UpdateFullscreenScaling();
            Loaded += (_, _) => UpdateFullscreenScaling();

            Application.Current.DispatcherUnhandledException += (_, args) =>
            {
                args.Handled = true;
                var ex = args.Exception;
                LogCrash(ex);
                _isConnectingSteam = false;
                UpdateConnectionButtonsState();

                var root = ex;
                while (root?.InnerException != null) root = root.InnerException;
                if (StatusText != null)
                    StatusText.Text = $"Ошибка ({root?.GetType().Name ?? "Exception"}): {root?.Message ?? "Unknown error"}";
                if (FindName("CrashWarningText") is TextBlock warn)
                    warn.Visibility = Visibility.Visible;
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                args.SetObserved();
                LogCrash(args.Exception);
            };

            SettingsVersion.Text = $"Achievement Launcher   ·   v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
            UpdateSearchPlaceholderVisibility();
            UpdateEmptyAchievementsOverlay();
            LoadSettings();
            ContentRendered += StartupMaintenance;
            if (_settings.StartLogo)
            {
                PrepareIntro();
                ContentRendered += FirstFrameReady;
            }
            if (_settings.SidebarCollapsed) SetSidebarOpen(false, animate: false);
            UpdateConnectionButtonsState();
            try
            {
                _history = File.Exists(HistoryFile) ? PrivacyStorageService.LoadProtectedJson<Dictionary<string,List<ProgressSample>>>(HistoryFile) : new();
            }
            catch (Exception ex) { LogCrash(ex); }
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && !_isGamesLoaded) LoadGames();
            }), DispatcherPriority.Background);
        }

        private TimeSpan? _lastIntroFrame;
        private double _introMs;
        private bool _simpleIntro;

        private void PrepareIntro()
        {
            _simpleIntro = _settings.ReducedMotion || !SystemParameters.ClientAreaAnimation;
            _introMs = 0;
            _lastIntroFrame = null;
            DrawIntro(0);
            LaunchIntro.Visibility = Visibility.Visible;
        }

        private void FirstFrameReady(object? sender, EventArgs e)
        {
            ContentRendered -= FirstFrameReady;
            if (!_closing && LaunchIntro.Visibility == Visibility.Visible)
                CompositionTarget.Rendering += AdvanceIntro;
        }

        private void AdvanceIntro(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized || !IsVisible)
            {
                _lastIntroFrame = null;
                return;
            }
            // Count presented frames. A slow startup or a stalled UI must not consume the whole animation.
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (_lastIntroFrame is TimeSpan previous)
                _introMs += Math.Clamp((now - previous).TotalMilliseconds, 0, 80);
            _lastIntroFrame = now;
            if (_introMs >= 1650) StopIntro();
            else DrawIntro(_introMs);
        }

        private void DrawIntro(double ms)
        {
            static double Ease(double t)
            {
                t = Math.Clamp(t, 0, 1);
                return t * t * (3 - 2 * t);
            }
            double entrance = Ease(ms / 520);
            double pulse = Ease((ms - 280) / 800);
            double caption = Ease((ms - 340) / 450);
            IntroLogo.Opacity = 0.28 + 0.72 * entrance;
            IntroScale.ScaleX = IntroScale.ScaleY = _simpleIntro ? 1 :
                0.62 + 0.44 * entrance - 0.06 * Ease((ms - 520) / 260);
            IntroRing.Opacity = _simpleIntro ? 0 : Ease((ms - 270) / 160) * (1 - pulse);
            IntroPulse.ScaleX = IntroPulse.ScaleY = 1 + 0.58 * pulse;
            IntroCaption.Opacity = caption;
            IntroLine.ScaleX = _simpleIntro ? 1 : Ease((ms - 560) / 530);
            LaunchIntro.Opacity = 1 - Ease((ms - 1300) / 350);
        }

        private void StopIntro()
        {
            ContentRendered -= FirstFrameReady;
            CompositionTarget.Rendering -= AdvanceIntro;
            LaunchIntro.Visibility = Visibility.Collapsed;
        }

        private void PreviewIntro_Click(object sender, RoutedEventArgs e)
        {
            StopIntro();
            PrepareIntro();
            CompositionTarget.Rendering += AdvanceIntro;
        }

        private void SkipIntro_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            StopIntro();
        }

        private readonly HashSet<ContextMenu> _hookedActionsMenus = new();
        private long _actionsMenuClosedTick;

        private void BtnActionsMenu_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not Button btn || btn.ContextMenu == null) return;

                var menu = btn.ContextMenu;
                if (_hookedActionsMenus.Add(menu))
                {
                    menu.Closed += (s, _) =>
                    {
                        if (s is ContextMenu cm &&
                            cm.PlacementTarget is Button target &&
                            target.IsLoaded && target.IsVisible)
                        {
                            Point pos = Mouse.GetPosition(target);
                            bool overButton = pos.X >= 0 && pos.X <= target.ActualWidth &&
                                              pos.Y >= 0 && pos.Y <= target.ActualHeight;
                            if (overButton)
                                _actionsMenuClosedTick = Environment.TickCount64;
                        }
                    };
                }

                if (menu.IsOpen)
                {
                    menu.IsOpen = false;
                    return;
                }

                if (_actionsMenuClosedTick != 0 && Environment.TickCount64 - _actionsMenuClosedTick < 300)
                {
                    _actionsMenuClosedTick = 0;
                    return;
                }

                menu.PlacementTarget = btn;
                menu.Placement = PlacementMode.Custom;
                menu.CustomPopupPlacementCallback = ActionsMenu_CustomPopupPlacement;
                menu.IsOpen = true;
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Could not open the actions menu: {ex.Message}") : $"Не удалось открыть меню действий: {ex.Message}"), isError: true);
            }
        }

        private const int GwlStyle = -16;
        private const int WsThickFrame = 0x00040000; // WS_THICKFRAME enables dragging borders and corners.
        private const int WsMaximizeBox = 0x00010000;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpFrameChanged = 0x0020;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        private void ApplyWindowMaximizePolicy()
        {
            bool allow = _settings.AllowFullscreen;

            if (!allow && WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int style = GetWindowLong(hwnd, GwlStyle);
            int newStyle = (allow ? (style | WsMaximizeBox) : (style & ~WsMaximizeBox)) & ~WsThickFrame;
            if (newStyle != style)
            {
                SetWindowLong(hwnd, GwlStyle, newStyle);
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoZOrder | SwpFrameChanged);
            }
        }

        private void BtnAuthorLink_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://github.com/Guy3489/achievement-launcher",
                    UseShellExecute = true
                });
            }
            catch (System.Exception ex)
            {
                MessageBox.Show(
                    (UiLanguage.UseCatalog ? UiLanguage.Text("Could not open the link in your browser:\n") : "Не удалось открыть ссылку в браузере:\n") + ex.Message,
                    (UiLanguage.UseCatalog ? UiLanguage.Text("Error") : "Ошибка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private bool _discussionsWebViewReady;
        private bool _releaseVideoWebViewReady;
        private bool _releaseVideoMessageHooked;
        private uint _loadedVideoAppId;
        private uint _activeVideoAppId;
        private int _videoLoadGen;

        private bool VideoVisible => TabVideos?.IsChecked == true &&
            RouteOverlay?.IsVisible != true &&
            SettingsOverlay?.IsVisible != true && UpdateOverlay?.IsVisible != true &&
            AchievementDetailOverlay?.IsVisible != true && !_closing;

        private void VideoRetry_Click(object sender, RoutedEventArgs e) =>
            _ = OpenOfficialReleaseVideoInsideAreaAsync(forceReload: true);

        private void VideoStore_Click(object sender, RoutedEventArgs e)
        {
            uint id = GetSelectedGameAppId();
            if (id != 0) OpenSteamOrWebUrl(_settings.OpenLinksInSteam
                ? $"steam://store/{id}" : $"https://store.steampowered.com/app/{id}/");
        }

        private async void MainAreaTab_Changed(object sender, RoutedEventArgs e)
        {
            if (AchievementsTabContent == null || DiscussionsTabContent == null)
                return;

            bool showInfo = TabGameInfo?.IsChecked == true;
            bool showDiscussions = showInfo && TabDiscussions?.IsChecked == true;
            bool showVideos = (FindName("TabVideos") as RadioButton)?.IsChecked == true;
            bool showAchievements = !showInfo && !showVideos;
            CoverSlot.Visibility = GameDescriptionText.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;
            RefreshPinnedAchievementBar();
            ApplySeasonEffect(_activeEffectKind);

            AchievementsTabContent.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;
            if (AchInlineToolbar != null)
                AchInlineToolbar.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;
            if (AchievementsBottomBar != null)
                AchievementsBottomBar.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;

            GameInfoContent.Visibility = showInfo ? Visibility.Visible : Visibility.Collapsed;

            if (FindName("VideosTabContent") is FrameworkElement videosPanel)
                videosPanel.Visibility = showVideos ? Visibility.Visible : Visibility.Collapsed;

            RefreshProgress();
            if (!showVideos)
                StopReleaseVideoPlayback();

            if (showDiscussions)
                await OpenDiscussionsInsideAreaAsync();
            else if (showVideos)
                await OpenOfficialReleaseVideoInsideAreaAsync(forceReload: false);
        }

        private void StopReleaseVideoPlayback()
        {
            CloseSite();
            if (_loadedVideoAppId == 0 && !_closing) _videoLoadCts?.Cancel();
            if (_onYouTube) _ = YouTubeCommandAsync("launcherPause");
            _ = RunVideoCommandAsync("window.launcherPause?.()");
        }

        private async Task RunVideoCommandAsync(string command)
        {
            try
            {
                if (ReleaseVideoWebView?.CoreWebView2 != null)
                    await ReleaseVideoWebView.ExecuteScriptAsync(command);
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private uint GetSelectedGameAppId()
        {
            if (_currentGame?.AppId > 0)
                return _currentGame.AppId;
            if (_lastSelectedAppId > 0)
                return _lastSelectedAppId;

            var selected = GamesList?.SelectedItem;
            if (selected == null)
                return 0;

            if (selected is SteamGame sg)
                return sg.AppId;

            var prop = selected.GetType().GetProperty("AppId");
            if (prop?.GetValue(selected) is uint u)
                return u;
            return 0;
        }

        private static readonly Lazy<string> PlayerTemplate = new(() =>
        {
            using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("ReleaseVideoPlayer.html");
            using var reader = new StreamReader(stream ?? throw new InvalidDataException((UiLanguage.UseCatalog ? UiLanguage.Text("Missing player template.") : "Нет шаблона плеера.")), Encoding.UTF8);
            string html = reader.ReadToEnd();
            using var hls = typeof(MainWindow).Assembly.GetManifestResourceStream("hls.min.js");
            if (hls == null) return html;
            using var bytes = new MemoryStream();
            hls.CopyTo(bytes);
            return html.Replace("/*__HLS_BASE64__*/", Convert.ToBase64String(bytes.ToArray()));
        });

        private void AnyOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            bool overlayOpen =
                (RouteOverlay?.Visibility == Visibility.Visible) ||
                (SettingsOverlay?.Visibility == Visibility.Visible) ||
                (UpdateOverlay?.Visibility == Visibility.Visible) ||
                (AchievementDetailOverlay?.Visibility == Visibility.Visible);

            var webVis = overlayOpen ? Visibility.Hidden : Visibility.Visible;

            if (DiscussionsWebView != null)
                DiscussionsWebView.Visibility = webVis;

            if (FindName("ReleaseVideoWebView") is UIElement videoView)
                videoView.Visibility = _onYouTube ? Visibility.Hidden : webVis;
            if (YouTubeSlot != null && _onYouTube) YouTubeSlot.Visibility = webVis;
            if (TabVideos?.IsChecked != true) return;
            if (overlayOpen) StopReleaseVideoPlayback();
            else _ = OpenOfficialReleaseVideoInsideAreaAsync();
        }

        internal static string BuildReleaseVideoPlayerHtml(Trailer video, int session) =>
            PlayerTemplate.Value
                .Replace("__VIDEO_URL_JSON__", JsonSerializer.Serialize(video.Candidates))
                .Replace("/*__VIDEO_META_JSON__*/null",
                    JsonSerializer.Serialize(new { title = video.Title, poster = video.PosterUrl, session }));

        private async Task EnsureReleaseVideoWebViewAsync(Microsoft.Web.WebView2.Wpf.WebView2 videoView, CancellationToken ct = default)
        {
            if (_releaseVideoWebViewReady && videoView.CoreWebView2 != null)
                return;

            await _webViewInitLock.WaitAsync(ct);
            try
            {
                if (!_releaseVideoWebViewReady || videoView.CoreWebView2 == null)
                {
                    var env = await GetSharedWebViewEnvAsync();
                    await videoView.EnsureCoreWebView2Async(env);
                    _releaseVideoWebViewReady = videoView.CoreWebView2 != null;
                }

                if (videoView.CoreWebView2 != null)
                {
                    try
                    {
                        videoView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                        videoView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                    }
                    catch { }
                }

                if (!_releaseVideoMessageHooked && videoView.CoreWebView2 != null)
                {
                    _releaseVideoMessageHooked = true;
                    videoView.CoreWebView2.WebMessageReceived += (_, args) =>
                    {
                        if (_onYouTube || !VideoVisible || _activeVideoAppId != GetSelectedGameAppId()) return;
                        string message;
                        try { message = args.TryGetWebMessageAsString(); }
                        catch (ArgumentException) { return; }
                        if (message == $"retry:{_videoLoadGen}") VideoRetry_Click(this, new RoutedEventArgs());
                        else if (message == $"open_external:{_videoLoadGen}") VideoStore_Click(this, new RoutedEventArgs());
                    else if (message == $"failed:{_videoLoadGen}") RecoverVideo(_videoLoadGen);
                    else if (message == $"playing:{_videoLoadGen}" || message == $"ready:{_videoLoadGen}")
                    {
                        if (_movies.Length == 0 || _videoLoadCts?.IsCancellationRequested != false) return;
                        ++_autoAttempt;
                        _loadedVideoAppId = _activeVideoAppId;
                        VideoStatusText.Text = "";
                        RememberMovies(_activeVideoAppId, _movies.Skip(_movieIndex).ToArray());
                    }
                };
                videoView.CoreWebView2.NavigationStarting += (_, args) => _lastVideoNavigation = args.NavigationId;
                videoView.CoreWebView2.NavigationCompleted += (_, args) =>
                {
                    if (!args.IsSuccess && args.NavigationId == _lastVideoNavigation &&
                        args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                        RecoverVideo(_videoLoadGen);
                        if (!VideoVisible) _ = RunVideoCommandAsync("window.launcherPause?.()");
                    };
                }
            }
            catch
            {
                _releaseVideoWebViewReady = false;
                throw;
            }
            finally
            {
                _webViewInitLock.Release();
            }
        }

        private readonly Dictionary<uint, (Trailer[] Movies, DateTimeOffset Expires)> _videoCache = new();
        private Trailer[] _movies = [];
        private int _movieIndex;
        private bool _refetched;
        private ulong _lastVideoNavigation;

        private void RememberMovies(uint id, Trailer[] movies)
        {
            if (_videoCache.Count >= 48 && !_videoCache.ContainsKey(id))
                _videoCache.Remove(_videoCache.MinBy(pair => pair.Value.Expires).Key);
            _videoCache[id] = (movies, DateTimeOffset.UtcNow.AddMinutes(15));
        }

        private Task OpenOfficialReleaseVideoInsideAreaAsync(bool forceReload = false)
        {
            uint id = GetSelectedGameAppId();
            if (id == 0 || !VideoVisible || ReleaseVideoWebView == null) return Task.CompletedTask;
            if (_activeVideoAppId != id)
            {
                _sourceOverride = null;
                CustomVideoUrl.Clear();
            }
            _syncingSource = true;
            try { SelectComboItemByTag(SourcePicker, VideoSource); }
            finally { _syncingSource = false; }
            if (!forceReload && _onYouTube && _loadedVideoAppId == id && _activeVideoAppId == id)
                return YouTubeCommandAsync("launcherResume");
            if (!forceReload && _loadedVideoAppId == id && _activeVideoAppId == id &&
                _releaseVideoWebViewReady && ReleaseVideoWebView.CoreWebView2 != null)
                return RunVideoCommandAsync("window.launcherResume?.()");

            StopReleaseVideoPlayback();
            _activeVideoAppId = id;
            VideoRecovery.Visibility = YouTubeSlot.Visibility = Visibility.Collapsed;
            _onYouTube = false;
            if (VideoSite.All.FirstOrDefault(x => x.Id == VideoSource) is { } site) return ShowSitesAsync(id, [site]);
            if (VideoSource == "youtube") return ShowYouTubeAsync(id);
            int attempt = ++_autoAttempt;
            if (VideoSource == "auto") _ = AutoFallbackAsync(id, attempt);
            _refetched = false;
            _movieIndex = 0;
            if (forceReload) _videoCache.Remove(id);
            _movies = _videoCache.TryGetValue(id, out var entry) && entry.Expires > DateTimeOffset.UtcNow
                ? entry.Movies : [];
            return ShowMovieAsync(id);
        }

        private void RecoverVideo(int session)
        {
            if (_onYouTube || session != _videoLoadGen || !VideoVisible || _activeVideoAppId != GetSelectedGameAppId() ||
                _videoLoadCts?.IsCancellationRequested != false) return;
            _loadedVideoAppId = 0;
            _videoCache.Remove(_activeVideoAppId);
            if (_movieIndex + 1 < Math.Min(3, _movies.Length))
                ++_movieIndex;
            else if (!_refetched)
            {
                _refetched = true;
                _movies = [];
                _movieIndex = 0;
            }
            else
            {
                _videoLoadCts.Cancel();
                if (VideoSource == "auto") _ = ShowYouTubeAsync(_activeVideoAppId);
                else VideoStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Steam video unavailable. Try another source.") : "Видео Steam недоступно. Выберите другой источник.");
                return;
            }
            _ = ShowMovieAsync(_activeVideoAppId);
        }

        private async Task ShowMovieAsync(uint id)
        {
            _videoLoadCts?.Cancel();
            _videoLoadCts?.Dispose();
            _videoLoadCts = new CancellationTokenSource();
            var ct = _videoLoadCts.Token;
            int session = ++_videoLoadGen;
            _loadedVideoAppId = 0;
            var view = ReleaseVideoWebView;
            view.Visibility = Visibility.Hidden;
            VideoStatusText.Text = _movieIndex > 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("Trying another trailer…") : "Другой ролик этой игры…") :
                _refetched ? (UiLanguage.UseCatalog ? UiLanguage.Text("Refreshing links…") : "Обновление ссылок…") : (UiLanguage.UseCatalog ? UiLanguage.Text("Loading trailer…") : "Загрузка трейлера…");
            bool Current() => !ct.IsCancellationRequested && session == _videoLoadGen &&
                id == GetSelectedGameAppId() && VideoVisible;
            try
            {
                await EnsureReleaseVideoWebViewAsync(view, ct);
                if (!Current()) return;
                if (_movies.Length == 0)
                {
                    var found = await Trailer.FetchAllAsync(_iconHttpClient, id, ct, _refetched);
                    if (!Current()) return;
                    _movies = found;
                    if (found.Length == 0) { RecoverVideo(session); return; }
                }
                var movie = _movies[_movieIndex];
                string html = await Task.Run(() => BuildReleaseVideoPlayerHtml(movie, session), ct);
                if (!Current()) return;
                view.NavigateToString(html);
                view.Visibility = Visibility.Visible;
                await Task.Delay(TimeSpan.FromSeconds(25), ct);
                if (Current() && _loadedVideoAppId != id) RecoverVideo(session);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!Current()) return;
                LogCrash(ex);
                if (view.CoreWebView2 != null) RecoverVideo(session);
                else VideoStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Player unavailable. Check WebView2.") : "Плеер недоступен. Проверьте WebView2.");
            }
        }

        private readonly SemaphoreSlim _webViewInitLock = new(1, 1);
private CoreWebView2Environment? _sharedWebViewEnv;

private async Task<CoreWebView2Environment> GetSharedWebViewEnvAsync()
{
    if (_sharedWebViewEnv != null)
        return _sharedWebViewEnv;

    string userDataDir = System.IO.Path.Combine(AppDataDir, "webview2");
    Directory.CreateDirectory(userDataDir);

    _sharedWebViewEnv = await CoreWebView2Environment.CreateAsync(
        browserExecutableFolder: null,
        userDataFolder: userDataDir);

    return _sharedWebViewEnv;
}

private async Task OpenDiscussionsInsideAreaAsync()
        {
            uint appId = GetSelectedGameAppId();
            if (appId == 0)
                return;

            string url = $"https://steamcommunity.com/app/{appId}/discussions/";

            await _webViewInitLock.WaitAsync();
            try
            {
                if (!DiscussionsCurrent(appId)) return;
                if (!_discussionsWebViewReady)
                {
                    var env = await GetSharedWebViewEnvAsync();
                    await DiscussionsWebView.EnsureCoreWebView2Async(env);
        if (_settings.FastDiscussion)
            WebView2Optimizer.AttachDiscussionsFastMode(DiscussionsWebView.CoreWebView2, new Services.AppSettings());
                    _discussionsWebViewReady = true;
                }

                if (DiscussionsCurrent(appId) && DiscussionsWebView.CoreWebView2 != null &&
                    DiscussionsWebView.Source?.AbsoluteUri != url)
                {
                    DiscussionsWebView.Source = new Uri(url);
                }
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                _discussionsWebViewReady = false;
                if (!DiscussionsCurrent(appId)) return;
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Opening discussions in the browser.") : "Встроенные обсуждения недоступны, открываю в браузере"), isError: true);
                OpenSteamOrWebUrl(_settings.OpenLinksInSteam ? $"steam://openurl/{url}" : url);
            }
            finally
            {
                _webViewInitLock.Release();
            }
        }
        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (!_settings.AllowFullscreen && WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                return;
            }
            UpdateFullscreenScaling();
        }

        private CustomPopupPlacement[] ActionsMenu_CustomPopupPlacement(
            Size popupSize, Size targetSize, Point offset)
        {
            double x = targetSize.Width - popupSize.Width;
            double yBelow = targetSize.Height + 4;
            double yAbove = -popupSize.Height - 4;
            return new[]
            {
                new CustomPopupPlacement(new Point(x, yBelow), PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(x, yAbove), PopupPrimaryAxis.Horizontal)
            };
        }

        private bool DiscussionsCurrent(uint id) => !_closing && GetSelectedGameAppId() == id &&
            TabGameInfo.IsChecked == true && TabDiscussions.IsChecked == true;

        private bool MatchesAchievementFilter(AchievementItem item, string q, bool connected)
        {
            if (!connected && item.IsHidden)
                return false;

            double? rarity = item.RarityPercent;
            bool passFilter = _achFilter switch
            {
                AchievementFilterMode.Unlocked => item.IsUnlocked,
                AchievementFilterMode.Locked => !item.IsUnlocked,
                AchievementFilterMode.Dlc => item.IsDlcAchievement,
                AchievementFilterMode.RarityUltraRare => rarity is < 1.0,
                AchievementFilterMode.RarityRare => rarity is >= 1.0 and < 5.0,
                AchievementFilterMode.RarityUncommon => rarity is >= 5.0 and < 15.0,
                AchievementFilterMode.RarityCommon => rarity is >= 15.0 and < 40.0,
                AchievementFilterMode.RarityVeryCommon => rarity is >= 40.0,
                _ => true
            };
            if (!passFilter) return false;

            if (string.IsNullOrEmpty(q)) return true;

            return (item.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || (item.Description?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || (item.Id?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        private void RefreshPinnedAchievementBar()
        {
            if (FindName("PinnedAchievementBar") is not FrameworkElement bar) return;

            var pinned = _achievements.FirstOrDefault(a => a.IsPinned);
            _pinnedBarAchievement = pinned;

            if (pinned == null || TabAchievements?.IsChecked != true)
            {
                bar.Visibility = Visibility.Collapsed;
                bar.DataContext = null;
                return;
            }

            bar.DataContext = pinned;
            bar.Visibility = Visibility.Visible;
        }

        private void BtnOpenPinnedAchievementDetails_Click(object sender, RoutedEventArgs e)
        {
            if (_pinnedBarAchievement != null)
                OpenGuide(_pinnedBarAchievement);
        }

        private void RebuildDisplayedAchievements(bool resetScroll = false)
        {
            if (AchievementsList == null) return;

            // Read WPF state and check the Steam session once per query, not for each row.
            bool connected = IsSteamConnectedToCurrentGame();
            string query = AchSearchBox?.Text?.Trim() ?? "";
            var matches = _achievements.Where(i => MatchesAchievementFilter(i, query, connected));
            bool pin = _settings.PinAchievementsToTopOfList;
            IEnumerable<AchievementItem> ordered = matches;
            if (pin || _achSortMode is "UnlockTimeDesc" or "RarityAsc" or "RarityDesc" or "NameAsc")
            {
                var byPin = matches.OrderByDescending(i => pin && i.IsPinned);
                ordered = _achSortMode switch
                {
                    "UnlockTimeDesc" => byPin.ThenByDescending(i => i.UnlockTime ?? DateTime.MinValue),
                    "RarityAsc" => byPin.ThenBy(i => i.RarityPercent ?? double.MaxValue),
                    "RarityDesc" => byPin.ThenByDescending(i => i.RarityPercent ?? double.MinValue),
                    "NameAsc" => byPin.ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
                    _ => byPin
                };
            }
            var sorted = ordered.ToList();
            if (!_displayedAchievements.SequenceEqual(sorted))
                _displayedAchievements = sorted;
            if (!ReferenceEquals(AchievementsList.ItemsSource, _displayedAchievements))
                AchievementsList.ItemsSource = _displayedAchievements;

            RefreshPinnedAchievementBar();
            UpdateEmptyAchievementsOverlay(requiresLaunchToView: false);

            if (resetScroll && _achievementsScrollViewer != null)
            {
                Dispatcher.BeginInvoke(
                    new Action(() => _achievementsScrollViewer?.ScrollToTop()),
                    DispatcherPriority.ContextIdle);
            }
        }

        private void AchSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (AchSearchPlaceholder != null && AchSearchBox != null)
                AchSearchPlaceholder.Visibility = string.IsNullOrEmpty(AchSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (ClearAchievementsSearch != null) ClearAchievementsSearch.Visibility = string.IsNullOrEmpty(AchSearchBox?.Text) ? Visibility.Collapsed : Visibility.Visible;
            RebuildDisplayedAchievements(resetScroll: true);
        }

        private void ChkGlobalStats_Changed(object sender, RoutedEventArgs e)
        {
            if (_lastSelectedAppId == 0) return;
            var ct = _iconCts?.Token ?? CancellationToken.None;
            _ = LoadRarityForCurrentAchievementsAsync(_lastSelectedAppId, ct);
            if (_achievements.Count > 0)
                _ = LoadAchievementIconsAsync(_lastSelectedAppId, _achievements.ToList(), ct);
        }

        private static bool DetectDlcAchievement(string id, string description)
        {
            string combined = $"{id} {description}".ToLowerInvariant();
            return combined.Contains("dlc") || combined.Contains("expansion") || combined.Contains("season pass") || combined.Contains("дополнен");
        }

        private void AchFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;
            _achFilter = (item.Tag?.ToString()) switch
            {
                "Unlocked" or "FilterUnlocked" => AchievementFilterMode.Unlocked,
                "Locked" or "FilterLocked" => AchievementFilterMode.Locked,
                "Dlc" or "FilterDlc" => AchievementFilterMode.Dlc,
                "RarityUltraRare" or "FilterUltraRare" => AchievementFilterMode.RarityUltraRare,
                "RarityRare" or "FilterRare" => AchievementFilterMode.RarityRare,
                "RarityUncommon" or "FilterUncommon" => AchievementFilterMode.RarityUncommon,
                "RarityCommon" or "FilterCommon" => AchievementFilterMode.RarityCommon,
                "RarityVeryCommon" or "FilterVeryCommon" => AchievementFilterMode.RarityVeryCommon,
                _ => AchievementFilterMode.All
            };
            RebuildDisplayedAchievements(resetScroll: true);
        }

        private void AchSortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;
            string tag = item.Tag?.ToString() ?? "Default";

            switch (tag)
            {
                case "FilterUnlocked":
                    _achFilter = AchievementFilterMode.Unlocked;
                    _achSortMode = "Default";
                    break;
                case "FilterLocked":
                    _achFilter = AchievementFilterMode.Locked;
                    _achSortMode = "Default";
                    break;
                case "FilterDlc":
                    _achFilter = AchievementFilterMode.Dlc;
                    _achSortMode = "Default";
                    break;
                case "FilterUltraRare":
                    _achFilter = AchievementFilterMode.RarityUltraRare;
                    _achSortMode = "RarityAsc";
                    break;
                case "FilterRare":
                    _achFilter = AchievementFilterMode.RarityRare;
                    _achSortMode = "RarityAsc";
                    break;
                case "FilterUncommon":
                    _achFilter = AchievementFilterMode.RarityUncommon;
                    _achSortMode = "RarityAsc";
                    break;
                case "FilterCommon":
                    _achFilter = AchievementFilterMode.RarityCommon;
                    _achSortMode = "RarityAsc";
                    break;
                case "FilterVeryCommon":
                    _achFilter = AchievementFilterMode.RarityVeryCommon;
                    _achSortMode = "RarityDesc";
                    break;
                default:
                    _achFilter = AchievementFilterMode.All;
                    _achSortMode = tag;
                    break;
            }

            RebuildDisplayedAchievements(resetScroll: true);
        }

        private void BtnSelectVisibleAchievements_Click(object sender, RoutedEventArgs e)
        {
            if (AchievementsList == null) return;
            AchievementsList.SelectedItems.Clear();
            foreach (var item in _displayedAchievements)
                AchievementsList.SelectedItems.Add(item);
        }

        private void BtnClearAchievementsSelection_Click(object sender, RoutedEventArgs e) =>
            AchievementsList?.SelectedItems.Clear();

        private List<AchievementItem> GetSelectedAchievements() =>
            AchievementsList?.SelectedItems.OfType<AchievementItem>().ToList() ?? new List<AchievementItem>();

        private void BtnUnlockSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = GetSelectedAchievements();
            if (selected.Count == 0)
            {
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Select achievements or click Select visible") : "Выделите строки достижений или нажмите «Выбрать видимые»"), isError: true);
                return;
            }
            _isSyncingAchievements = true;
            try
            {
                foreach (var item in selected) item.IsUnlocked = true;
            }
            finally { _isSyncingAchievements = false; }

            _ = LoadAchievementIconsAsync(_lastSelectedAppId, selected, _iconCts?.Token ?? CancellationToken.None);
            RebuildDisplayedAchievements();
            if (IsSteamConnectedToCurrentGame())
                ScheduleAutoSave(_lastSelectedAppId);
        }

        private static void OpenSteamOrWebUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "rundll32.exe",
                        Arguments = $"url.dll,FileProtocolHandler \"{url}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    return;
                }
                catch { }
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return;
            }
            catch { }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c start \"\" \"{url.Replace("&", "^&")}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                MessageBox.Show((UiLanguage.UseCatalog ? UiLanguage.Format($"Could not open link: {ex.Message}") : $"Не удалось открыть ссылку: {ex.Message}"));
            }
        }


        private LicenseCheckResult CheckGameLicenseCached(uint appId, bool forceRefresh = false)
        {
            if (!forceRefresh && _licenseCache.TryGetValue(appId, out var cached)) return cached;
            try
            {
                var check = SteamLicenseService.CheckLicense(appId.ToString());
                _licenseCache[appId] = check;
                return check;
            }
            catch (Exception ex) { LogCrash(ex); return new LicenseCheckResult(true, (UiLanguage.UseCatalog ? UiLanguage.Text("Check skipped") : "Проверка пропущена")); }
        }

        private static void ApplyLicenseToGame(SteamGame game, LicenseCheckResult result)
        {
            game.HasLicense = result.HasLicense;
            game.LicenseReason = result.Reason;
        }


        private void RefreshCurrentGameLicenseState()
        {
            if (_currentGame == null) { _currentGameHasLicense = false; return; }
            uint appId = _currentGame.AppId;
            if (_session is { Alive: true } session && session.AppId == appId)
            {
                try
                {
                    if (session.Initial.Shared)
                    {
                        _currentGame.IsFromOtherAccount = true;
                        RefreshGamesListPreservingView();
                        _currentGameHasLicense = true;
                        ApplyLicenseToGame(_currentGame, new LicenseCheckResult(true, (UiLanguage.UseCatalog ? UiLanguage.Text("Steam Family access") : "Доступ через семейную библиотеку Steam")));
                        _licenseCache[appId] = new LicenseCheckResult(true, (UiLanguage.UseCatalog ? UiLanguage.Text("Steam Family access") : "Доступ через семейную библиотеку Steam"));
                        return;
                    }
                    if (session.Initial.Subscribed)
                    {
                        _currentGame.IsFromOtherAccount = false;
                        _currentGameHasLicense = true;
                        ApplyLicenseToGame(_currentGame, new LicenseCheckResult(true, (UiLanguage.UseCatalog ? UiLanguage.Text("Steam license verified") : "Лицензия подтверждена Steam")));
                        _licenseCache[appId] = new LicenseCheckResult(true, (UiLanguage.UseCatalog ? UiLanguage.Text("Steam license verified") : "Лицензия подтверждена Steam"));
                        return;
                    }
                }
                catch (Exception ex) { LogCrash(ex); }
            }

            var check = CheckGameLicenseCached(appId);
            _currentGameHasLicense = check.HasLicense;
            ApplyLicenseToGame(_currentGame, check);
        }

        private void BtnLaunchGameManual_Click(object sender, RoutedEventArgs e)
        {
            if (_currentGame == null) return;
            RefreshCurrentGameLicenseState();
            UpdateConnectionButtonsState();
            if (!_currentGameHasLicense)
            {
                if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No game license on this account.") : "Нельзя запустить: на текущем аккаунте нет лицензии этой игры.");
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("No license to launch") : "Нельзя запустить: нет лицензии"), isError: true);
                return;
            }
            if (_manualStopId == _currentGame.AppId) _manualStopId = 0;
            OpenSteamOrWebUrl($"steam://rungameid/{_currentGame.AppId}");
        }

        private void BtnOpenSteamLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_currentGame == null) return;
            OpenSteamOrWebUrl($"steam://nav/games/details/{_currentGame.AppId}");
        }

        private void BtnOpenStorePage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentGame == null) return;
            string url = _settings.OpenLinksInSteam
                ? $"steam://store/{_currentGame.AppId}"
                : $"https://store.steampowered.com/app/{_currentGame.AppId}/";
            OpenSteamOrWebUrl(url);
        }

        private bool IsSteamConnectedToCurrentGame() =>
            _currentGame != null &&
            _statsReadyAppId == _currentGame.AppId &&
            _session is { Alive: true } &&
            _connectedAppId != 0 &&
            _connectedAppId == _currentGame.AppId &&
            _lastSelectedAppId == _currentGame.AppId;

        private void UpdateConnectionButtonsState()
        {
            bool hasGame = _currentGame != null;
            bool isConnected = IsSteamConnectedToCurrentGame();
            if (BtnSave != null) BtnSave.IsEnabled = IsSteamConnectedToCurrentGame();
            if (!hasGame) _currentGameHasLicense = false;
            else if (_licenseCache.TryGetValue(_currentGame!.AppId, out var cachedLicense)) _currentGameHasLicense = cachedLicense.HasLicense;
            else _currentGameHasLicense = true;

            bool canLaunch = hasGame && _currentGameHasLicense;
            string launchLabel = !hasGame || _currentGameHasLicense ? (UiLanguage.UseCatalog ? UiLanguage.Text("Launch game") : "Запустить игру") : (UiLanguage.UseCatalog ? UiLanguage.Text("Cannot launch") : "Нельзя запустить");

            TabVideos.IsEnabled = TabGameInfo.IsEnabled = CoverSlot.IsEnabled = hasGame;
            BtnSelection.IsEnabled = BtnLockAll.IsEnabled = BtnUnlockAll.IsEnabled = isConnected;
            if (FindName("BtnConnectGame") is Button connectBtn)
            {
                connectBtn.IsEnabled = hasGame && !_disconnecting;
                connectBtn.Content = _isConnectingSteam ? (UiLanguage.UseCatalog ? UiLanguage.Text("Cancel") : "Отменить") : (isConnected ? (UiLanguage.UseCatalog ? UiLanguage.Text("Disconnect") : "Отключиться") : (UiLanguage.UseCatalog ? UiLanguage.Text("Connect") : "Подключиться"));
            }
            if (FindName("BtnLaunchManual") is Button launchBtn) { launchBtn.IsEnabled = canLaunch && !_disconnecting; launchBtn.Content = launchLabel; }
            if (hasGame && !_currentGameHasLicense && StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No license on the current account.") : "Нельзя запустить: нет лицензии на текущем аккаунте.");
            RefreshProgress();
        }

        internal static string? ResolveGameInstallDirectory(uint appId)
        {
            if (appId == 0)
                return null;

            string? manifestPath = SteamGameLoader.GetInstallDirectory(appId);
            if (!string.IsNullOrWhiteSpace(manifestPath) && Directory.Exists(manifestPath))
                return System.IO.Path.GetFullPath(manifestPath);

            if (!SteamClient.IsValid)
                return null;

            try
            {
                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

                var appInstallMethod = typeof(SteamApps).GetMethods(flags)
                    .FirstOrDefault(m =>
                        m.Name == "AppInstallDir" &&
                        m.GetParameters().Length == 1);

                if (appInstallMethod == null)
                    return null;

                Type appIdParameterType = appInstallMethod.GetParameters()[0].ParameterType;
                object? appIdArgument = CreateSteamAppIdArgumentForDirectoryLookup(appIdParameterType, appId);
                if (appIdArgument == null)
                    return null;

                var isInstalledMethod = typeof(SteamApps).GetMethods(flags)
                    .FirstOrDefault(m =>
                        m.Name == "IsAppInstalled" &&
                        m.GetParameters().Length == 1 &&
                        m.GetParameters()[0].ParameterType == appIdParameterType);

                if (isInstalledMethod == null)
                    return null;

                object? installedResult = isInstalledMethod.Invoke(null, new[] { appIdArgument });
                if (installedResult is not bool isInstalled || !isInstalled)
                    return null;

                string? apiPath = appInstallMethod.Invoke(null, new[] { appIdArgument }) as string;
                if (string.IsNullOrWhiteSpace(apiPath) || !Directory.Exists(apiPath))
                    return null;

                return System.IO.Path.GetFullPath(apiPath);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                return null;
            }
        }

        private static object? CreateSteamAppIdArgumentForDirectoryLookup(Type targetType, uint appId)
        {
            if (targetType == typeof(uint))
                return appId;

            if (targetType == typeof(int))
                return appId <= int.MaxValue ? (object)(int)appId : null;

            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

            try
            {
                var uintConstructor = targetType.GetConstructor(new[] { typeof(uint) });
                if (uintConstructor != null)
                    return uintConstructor.Invoke(new object[] { appId });
            }
            catch { }

            foreach (var conversion in targetType.GetMethods(flags).Where(m =>
                         (m.Name == "op_Implicit" || m.Name == "op_Explicit") &&
                         m.ReturnType == targetType &&
                         m.GetParameters().Length == 1))
            {
                Type sourceType = conversion.GetParameters()[0].ParameterType;
                object? sourceValue = null;

                if (sourceType == typeof(uint))
                    sourceValue = appId;
                else if (sourceType == typeof(int) && appId <= int.MaxValue)
                    sourceValue = (int)appId;
                else if (sourceType == typeof(long))
                    sourceValue = (long)appId;
                else if (sourceType == typeof(ulong))
                    sourceValue = (ulong)appId;

                if (sourceValue != null)
                {
                    try
                    {
                        return conversion.Invoke(null, new[] { sourceValue });
                    }
                    catch { }
                }
            }

            try
            {
                if (!targetType.IsValueType)
                    return null;

                object boxed = Activator.CreateInstance(targetType)!;
                var valueProperty = targetType.GetProperty("Value");
                if (valueProperty?.CanWrite == true)
                {
                    Type valueType = Nullable.GetUnderlyingType(valueProperty.PropertyType) ?? valueProperty.PropertyType;
                    object converted = Convert.ChangeType(appId, valueType);
                    valueProperty.SetValue(boxed, converted);
                    return boxed;
                }

                var valueField = targetType.GetField("Value");
                if (valueField != null && !valueField.IsInitOnly)
                {
                    object converted = Convert.ChangeType(appId, valueField.FieldType);
                    valueField.SetValue(boxed, converted);
                    return boxed;
                }
            }
            catch { }

            return null;
        }


        private static bool IsNonGameHelperProcess(string processName)
        {
            string name = (processName ?? string.Empty).Trim();
            return name.Equals("CrashReportClient", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase)
                || name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase)
                || name.Equals("EOSOverlayRenderer", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("EasyAntiCheat", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("BEService", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("BattleEye", StringComparison.OrdinalIgnoreCase)
                || name.Equals("unins000", StringComparison.OrdinalIgnoreCase);
        }

        private static List<int> GetGameProcessIds(string installDirectory)
        {
            var result = new List<int>();
            try
            {
                string prefix = System.IO.Path.GetFullPath(installDirectory).TrimEnd(
                    System.IO.Path.DirectorySeparatorChar,
                    System.IO.Path.AltDirectorySeparatorChar)
                    + System.IO.Path.DirectorySeparatorChar;

                foreach (Process process in Process.GetProcesses())
                {
                    try
                    {
                        if (process.Id == Environment.ProcessId || IsNonGameHelperProcess(process.ProcessName))
                            continue;

                        string? executable = process.MainModule?.FileName;
                        if (string.IsNullOrWhiteSpace(executable))
                            continue;

                        string fullPath = System.IO.Path.GetFullPath(executable);
                        if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            result.Add(process.Id);
                    }
                    catch { }
                    finally { process.Dispose(); }
                }
            }
            catch { }
            return result;
        }

        private SteamSession? _session;
        private uint _manualStopId;
        private int _absentScans;
        private bool _disconnecting;
        private int _sessionEpoch;

        private void SuppressAutoConnect(uint id)
        {
            _manualStopId = id;
            _absentScans = 0;
            ++_sessionEpoch;
        }

        private void StartGameProcessMonitor(uint appId)
        {
            _monitoredGameAppId = appId;
            _monitoredGameInstallDirectory = _session?.Initial.Directory ?? _currentGame?.InstallFolder;
            _gameProcessWasSeen = _running?.AppId == appId || _currentGame?.IsRunning == true;
            if (_gameProcessMonitorTimer == null)
            {
                _gameProcessMonitorTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                    { Interval = TimeSpan.FromSeconds(3) };
                _gameProcessMonitorTimer.Tick += async (_, _) => await CheckGameProcessAsync();
            }
            _gameProcessMonitorTimer.Start();
            _ = CheckGameProcessAsync();
        }

        private async Task CheckGameProcessAsync()
        {
            if (_isCheckingGameProcesses || _closing || _disconnecting || _session is not { } session) return;
            _isCheckingGameProcesses = true;
            try
            {
                uint id = _monitoredGameAppId;
                if (id == 0 || session.AppId != id) return;
                if (!session.Alive)
                {
                    await DisconnectFromGameAsync((UiLanguage.UseCatalog ? UiLanguage.Text("Steam ended the session.") : "Steam завершил сеанс."), false, target: session);
                    return;
                }
                string? directory = _monitoredGameInstallDirectory;
                if (string.IsNullOrWhiteSpace(directory)) return;
                bool running = await Task.Run(() => GetGameProcessIds(directory).Count > 0);
                if (_session != session || _disconnecting || _closing) return;
                if (_currentGame?.AppId == id) _currentGame.IsRunning = running;
                if (running) { _gameProcessWasSeen = true; return; }
                // A manual SAM session without a running game is intentional.
                if (_gameProcessWasSeen)
                    await DisconnectFromGameAsync((UiLanguage.UseCatalog ? UiLanguage.Text("Game closed. Steam session ended.") : "Игра закрыта. Сеанс Steam завершён."), false, target: session);
            }
            catch (Exception ex) { LogCrash(ex); }
            finally { _isCheckingGameProcesses = false; }
        }

        private void SessionExited(SteamSession session)
        {
            if (Dispatcher.HasShutdownStarted) return;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (!_closing && _session == session)
                    await DisconnectFromGameAsync((UiLanguage.UseCatalog ? UiLanguage.Text("Steam ended the session. The launcher is still open.") : "Steam завершил сеанс. Лаунчер остаётся открыт."), false, target: session);
            });
        }

        private async Task CloseGameAndDisconnectAsync(uint appId, string gameName)
        {
            if (_disconnecting || _session is not { } session || session.AppId != appId) return;
            _disconnecting = true;
            UpdateConnectionButtonsState();
            try
            {
                var directory = session.Initial.Directory ?? _currentGame?.InstallFolder;
                var ids = string.IsNullOrWhiteSpace(directory) ? new List<int>() :
                    await Task.Run(() => GetGameProcessIds(directory));
                if (_closing || _session != session || _currentGame?.AppId != appId) return;
                if (ids.Count > 0 && MessageBox.Show((UiLanguage.UseCatalog ? UiLanguage.Format($"Close {gameName} and disconnect from Steamworks? Save your progress first.") : $"Закрыть игру «{gameName}» и отключиться от Steamworks? Сначала сохраните прогресс."),
                    (UiLanguage.UseCatalog ? UiLanguage.Text("Disconnect") : "Отключение"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                if (_closing || _session != session) return;
                SuppressAutoConnect(appId);
                foreach (int pid in ids)
                {
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        var file = process.MainModule?.FileName;
                        if (!process.HasExited && file != null && file.StartsWith(
                            System.IO.Path.TrimEndingDirectorySeparator(directory!) + System.IO.Path.DirectorySeparatorChar,
                            StringComparison.OrdinalIgnoreCase)) process.CloseMainWindow();
                    }
                    catch (ArgumentException) { } // Exited since enumeration.
                    catch (InvalidOperationException) { }
                    catch (Exception ex) { LogCrash(ex); }
                }
                await DisconnectFromGameAsync((UiLanguage.UseCatalog ? UiLanguage.Text("Steam session ended.") : "Сеанс Steam завершён."), target: session);
                if (ids.Count > 0 && _currentGame?.AppId == appId && !_closing)
                {
                    await Task.Delay(1500);
                    bool running = await Task.Run(() => GetGameProcessIds(directory!).Count > 0);
                    if (!_closing && _currentGame?.AppId == appId && _session == null)
                    {
                        _currentGame.IsRunning = running;
                        StatusText.Text = running ? (UiLanguage.UseCatalog ? UiLanguage.Text("Disconnected. The game is still running. Confirm exit in the game or stop it in Steam.") : "Лаунчер отключён. Игра ещё работает. Подтвердите выход в игре или остановите её в Steam.")
                            : (UiLanguage.UseCatalog ? UiLanguage.Text("Game closed. Steam session ended.") : "Игра закрыта. Сеанс Steam завершён.");
                    }
                }
            }
            catch (Exception ex) { LogCrash(ex); }
            finally
            {
                _disconnecting = false;
                if (!_closing) UpdateConnectionButtonsState();
            }
        }

        private async Task EndSessionLockedAsync(SteamSession session)
        {
            if (_session != session) return;
            _session = null;
            session.Exited -= SessionExited;
            _statsReadyAppId = _connectedAppId = _monitoredGameAppId = _autoSaveAppId = 0;
            _gameProcessMonitorTimer?.Stop();
            _autoSaveTimer?.Stop();
            _monitoredGameInstallDirectory = null;
            _gameProcessWasSeen = false;
            try { if (!_closing) UpdateConnectionButtonsState(); }
            finally { await session.DisposeAsync(); }
        }

        private async Task DisconnectFromGameAsync(string? reasonStatus = null, bool showToast = true,
            uint? expectedAppId = null, SteamSession? target = null)
        {
            target ??= _session;
            if (target == null) return;
            await _steamLock.WaitAsync();
            try
            {
                if (_session != target || _closing) return;
                if (expectedAppId.HasValue && (target.AppId != expectedAppId || _currentGame?.AppId == expectedAppId)) return;
                if (!expectedAppId.HasValue) SuppressAutoConnect(target.AppId);
                await EndSessionLockedAsync(target);
                if (_closing || _currentGame?.AppId != target.AppId) return;
                if (!string.IsNullOrWhiteSpace(reasonStatus)) StatusText.Text = reasonStatus;
                if (showToast) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Steam session ended") : "Сеанс Steam завершён"));
            }
            catch (Exception ex) { LogCrash(ex); }
            finally { _steamLock.Release(); }
        }

        private async void BtnConnectGame_Click(object sender, RoutedEventArgs e)
        {
            if (_currentGame == null || _disconnecting) return;

            if (_isConnectingSteam)
            {
                SuppressAutoConnect(_currentGame.AppId);
                _connectCts?.Cancel();
                Interlocked.Increment(ref _connectGeneration);
                _isConnectingSteam = false;
                UpdateConnectionButtonsState();
                if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Connection cancelled.") : "Подключение отменено.");
                if (_achievements.Count == 0)
                    await LoadAchievementsFallbackPreviewAsync(_currentGame.AppId);
                return;
            }

            uint appId = _currentGame.AppId;

            if (_session?.AppId == appId)
            {
                await CloseGameAndDisconnectAsync(appId, _currentGame.Name);
                return;
            }

            await LoadAchievementsAsync(appId);
        }

        private void MainWindow_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            UpdateFullscreenScaling();
            if (_activeEffectKind != "none" && !_settings.ReducedMotion)
                RebuildSeasonParticles(_activeEffectKind);
        }

        private void UpdateFullscreenScaling()
        {
            if (WindowViewport == null || RootLayoutGrid == null) return;
            FitViewport(WindowViewport.ActualWidth, WindowViewport.ActualHeight, WindowState == WindowState.Maximized);
        }

        // WPF's content area excludes the title bar and frame. Let the grid stretch inside it
        // instead of sizing the content to the outer window and clipping the bottom actions.
        internal void FitViewport(double width, double height, bool maximized)
        {
            if (width <= 0 || height <= 0) return;
            double inset = maximized ? 12 : 0;
            double target = Math.Min(width / BaseWidth, (height - inset) / BaseHeight);
            double scale = maximized ? Math.Clamp(1 + (target - 1) * 0.45, 1, MaxFullscreenScale) : 1;
            RootLayoutGrid.Margin = new Thickness(0, 0, 0, inset);
            RootScaleTransform.ScaleX = RootScaleTransform.ScaleY = scale;
        }

        private static string GetCurrentSeasonKey() => DateTime.Now.Month switch
        {
            3 or 4 or 5 => "spring",
            6 or 7 or 8 => "summer",
            9 or 10 or 11 => "autumn",
            _ => "winter"
        };

        private static ThemePalette ResolvePalette(string mode, out bool isSeasonalAuto)
        {
            isSeasonalAuto = false;
            string normalized = (mode ?? "dark").Trim().ToLowerInvariant();
            if (normalized == "seasonal") { isSeasonalAuto = true; normalized = GetCurrentSeasonKey(); }
            return normalized switch
            {
                "light" => LightPalette,
                "spring" => SpringPalette,
                "summer" => SummerPalette,
                "autumn" => AutumnPalette,
                "winter" => WinterPalette,
                _ => DarkPalette
            };
        }

        private void SetBrushResource(string key, string hex)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(hex)) return;
            Resources[key] = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
        }

        private void ApplyTheme()
        {
            var palette = ResolvePalette(_settings.ThemeMode, out bool isAuto);
            SetBrushResource("BgMain", palette.BgMain); SetBrushResource("BgPanel", palette.BgPanel);
            SetBrushResource("BgElevated", palette.BgElevated); SetBrushResource("BgHover", palette.BgHover);
            SetBrushResource("BgSelected", palette.BgSelected); SetBrushResource("BgAchItem", palette.BgAchItem);
            SetBrushResource("BgAchUnlocked", palette.BgAchUnlocked); SetBrushResource("BgAchUnlockedHover", palette.BgAchUnlockedHover);
            SetBrushResource("BgBannerSlot", palette.BgBannerSlot); SetBrushResource("BgOverlay", palette.BgOverlay);
            SetBrushResource("BorderSubtle", palette.BorderSubtle); SetBrushResource("BorderControl", palette.BorderControl);
            SetBrushResource("TextPrimary", palette.TextPrimary); SetBrushResource("TextSecondary", palette.TextSecondary);
            SetBrushResource("TextDescription", palette.TextDescription); SetBrushResource("AccentBlue", palette.AccentBlue);
            SetBrushResource("AccentGreen", palette.AccentGreen); SetBrushResource("AccentRed", palette.AccentRed);
            SetBrushResource("ScrollThumbBrush", palette.ScrollThumb); SetBrushResource("ScrollThumbHoverBrush", palette.ScrollThumbHover);
            SetBrushResource("ScrollThumbDragBrush", palette.ScrollThumbDrag);

            if (ThemeHintText != null)
                ThemeHintText.Text = isAuto ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Seasonal theme: {UiLanguage.Translate(palette.Label)}") : $"По сезону: сейчас {palette.Label.ToLowerInvariant()}") : (UiLanguage.UseCatalog ? UiLanguage.Format($"Theme: {UiLanguage.Translate(palette.Label)}") : $"Активна тема: {palette.Label}");
            ApplySeasonEffect(palette.EffectKind);

        }

        private int NormalizeFps(int fps) => fps switch { <= 30 => 30, <= 60 => 60, _ => 120 };
        private static double GetParticleDensityMultiplier(string? density) => (density ?? "medium").Trim().ToLowerInvariant() switch { "low" => 0.5, "high" => 1.7, _ => 1.0 };
        private static BitmapScalingMode GetBitmapScalingMode(string? quality) => string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase) ? BitmapScalingMode.LowQuality : BitmapScalingMode.HighQuality;

        private void ApplySeasonEffect(string kind)
        {
            _activeEffectKind = kind;
            _seasonTimer?.Stop(); _seasonTimer = null; _seasonStopwatch.Stop();
            if (SeasonEffectsCanvas == null) return;
            SeasonEffectsCanvas.Children.Clear(); _seasonParticles.Clear();
            if (TabAchievements?.IsChecked != true || kind == "none" || _settings.ReducedMotion) return;

            RebuildSeasonParticles(kind);
            int targetFps = NormalizeFps(_settings.EffectsFps);
            _seasonStopwatch.Restart();
            _seasonTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000.0 / targetFps), DispatcherPriority.Render, (_, _) => UpdateSeasonParticles(), Dispatcher);
            _seasonTimer.Start();
        }

        private void RebuildSeasonParticles(string kind)
        {
            if (SeasonEffectsCanvas == null) return;
            SeasonEffectsCanvas.Children.Clear(); _seasonParticles.Clear();
            if (_settings.ReducedMotion) return;
            double width = CoverSlot.Width, height = CoverSlot.Height;
            if (width <= 1 || height <= 1) return;

            int baseCount = kind == "winter" ? 7 : 4;
            int count = Math.Max(2, (int)Math.Round(baseCount * GetParticleDensityMultiplier(_settings.ParticleDensity)));
            var rng = Random.Shared;

            for (int i = 0; i < count; i++)
            {
                var rotate = new RotateTransform(rng.Next(0, 360));
                FrameworkElement visual = kind switch
                {
                    "winter" => CreateSnowflake(rng, rotate),
                    "autumn" => CreateLeaf(rng, rotate, new[] { "#E07A22", "#D94E28", "#EAB308", "#B45309" }),
                    "summer" => CreateLeaf(rng, rotate, new[] { "#34D399", "#22C55E", "#38BDF8", "#A3E635" }),
                    _ => CreateLeaf(rng, rotate, new[] { "#F9A8D4", "#86EFAC", "#FDE68A", "#6EE7B7" })
                };
                double x = rng.NextDouble() * width, y = rng.NextDouble() * height;
                var offset = new TranslateTransform(x, y);
                var motion = new TransformGroup();
                motion.Children.Add(rotate);
                motion.Children.Add(offset);
                visual.RenderTransform = motion;
                SeasonEffectsCanvas.Children.Add(visual);
                _seasonParticles.Add(new SeasonParticle
                {
                    Offset = offset,
                    Rotate = rotate,
                    X = x,
                    Y = y,
                    SpeedY = kind == "winter" ? 28 + rng.NextDouble() * 42 : 22 + rng.NextDouble() * 34,
                    SwayAmplitude = kind == "winter" ? 18 + rng.NextDouble() * 24 : 26 + rng.NextDouble() * 36,
                    SwaySpeed = 1.2 + rng.NextDouble() * 1.6,
                    Phase = rng.NextDouble() * Math.PI * 2,
                    Angle = rotate.Angle,
                    SpinSpeed = kind == "winter" ? (rng.NextDouble() - 0.5) * 35 : (rng.NextDouble() - 0.5) * 110
                });
            }
            _lastSeasonSeconds = _seasonStopwatch.Elapsed.TotalSeconds;
        }

        private static FrameworkElement CreateSnowflake(Random rng, RotateTransform rotate) => new Ellipse
        {
            Width = 4 + rng.NextDouble() * 5,
            Height = 4 + rng.NextDouble() * 5,
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 226, 242, 255)),
            RenderTransform = rotate,
            RenderTransformOrigin = new Point(0.5, 0.5)
        };

        private static FrameworkElement CreateLeaf(Random rng, RotateTransform rotate, string[] palette)
        {
            var color = (System.Windows.Media.Color)ColorConverter.ConvertFromString(palette[rng.Next(palette.Length)]);
            return new Ellipse
            {
                Width = 10 + rng.NextDouble() * 6,
                Height = 5 + rng.NextDouble() * 4,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(155, color.R, color.G, color.B)),
                RenderTransform = rotate,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
        }

        private void UpdateSeasonParticles()
        {
            if (!IsVisible || WindowState == WindowState.Minimized || !SeasonEffectsCanvas.IsVisible ||
                SettingsOverlay.IsVisible || RouteOverlay.IsVisible || AchievementDetailOverlay.IsVisible || UpdateOverlay.IsVisible) return;
            double now = _seasonStopwatch.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastSeasonSeconds, 0.001, 0.1);
            _lastSeasonSeconds = now;
            double width = CoverSlot.Width, height = CoverSlot.Height;
            if (_seasonParticles.Count == 0 || width <= 1 || height <= 1) return;

            foreach (var p in _seasonParticles)
            {
                p.Phase += p.SwaySpeed * dt; p.Y += p.SpeedY * dt; p.X += Math.Cos(p.Phase) * p.SwayAmplitude * dt;
                p.Angle = (p.Angle + p.SpinSpeed * dt) % 360; p.Rotate.Angle = p.Angle;
                if (p.Y > height + 24) { p.Y = -18; p.X = Random.Shared.NextDouble() * width; }
                if (p.X < -24) p.X = width + 16; else if (p.X > width + 24) p.X = -16;
                p.Offset.X = p.X; p.Offset.Y = p.Y;
            }
        }

        private void SelectComboItemByTag(ComboBox? comboBox, string? tag, int fallbackIndex = 0)
        {
            if (comboBox == null) return;
            string target = (tag ?? string.Empty).Trim().ToLowerInvariant();
            foreach (ComboBoxItem item in comboBox.Items)
                if (string.Equals(item.Tag?.ToString(), target, StringComparison.OrdinalIgnoreCase)) { comboBox.SelectedItem = item; return; }
            if (comboBox.Items.Count > 0) comboBox.SelectedIndex = Math.Clamp(fallbackIndex, 0, comboBox.Items.Count - 1);
        }

        private void SelectThemeComboItem(string mode) => SelectComboItemByTag(ThemeComboBox, mode, 0);
        private void SelectFpsComboItem(int fps) => SelectComboItemByTag(FpsComboBox, NormalizeFps(fps).ToString(), 1);

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || ThemeComboBox?.SelectedItem is not ComboBoxItem item) return;
            _settings.ThemeMode = item.Tag?.ToString() ?? "dark";
            ApplyTheme(); SaveSettings();
        }

        private void FpsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || FpsComboBox?.SelectedItem is not ComboBoxItem item) return;
            if (int.TryParse(item.Tag?.ToString(), out int fps))
            {
                _settings.EffectsFps = NormalizeFps(fps);
                if (_activeEffectKind != "none" && !_settings.ReducedMotion) ApplySeasonEffect(_activeEffectKind);
                SaveSettings(); ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Effects FPS: {_settings.EffectsFps}") : $"FPS эффектов: {_settings.EffectsFps}"));
            }
        }

        private void ParticleDensityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || ParticleDensityComboBox?.SelectedItem is not ComboBoxItem item) return;
            _settings.ParticleDensity = item.Tag?.ToString() ?? "medium";
            if (_activeEffectKind != "none" && !_settings.ReducedMotion) RebuildSeasonParticles(_activeEffectKind);
            SaveSettings(); ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Particle density: {item.Content}") : $"Плотность частиц: {item.Content}"));
        }

        private void BitmapQualityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || BitmapQualityComboBox?.SelectedItem is not ComboBoxItem item) return;
            _settings.BitmapQuality = item.Tag?.ToString() ?? "high";
            ApplyBitmapScalingSettings(); SaveSettings(); ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Image scaling: {item.Content}") : $"Масштабирование: {item.Content}"));
        }

        private void ApplyBitmapScalingSettings()
        {
            var mode = GetBitmapScalingMode(_settings.BitmapQuality);
            if (GameBanner != null)
                RenderOptions.SetBitmapScalingMode(GameBanner, mode);
            if (FindName("GameBannerBackdrop") is System.Windows.Controls.Image backdrop)
                RenderOptions.SetBitmapScalingMode(backdrop, BitmapScalingMode.LowQuality);
            if (AchievementsList != null)
                RenderOptions.SetBitmapScalingMode(AchievementsList, mode);
        }

        private void SyncSettingsCheckboxes()
        {
            UiLanguage.Apply(this, _settings.Language);
            _settings.Language = UiLanguage.Code;
            SelectComboItemByTag(InterfaceLanguage, _settings.Language);
            SelectComboItemByTag(DescriptionLanguage, _settings.DescriptionLocale);
            RefreshSortLabel();
            UpdateEmptyAchievementsOverlay();
            if (_currentGame != null) RefreshDescription(_currentGame, false);
            _sourceOverride = null;
            SelectComboItemByTag(TrailerSourceBox, _settings.TrailerSource);
            SelectComboItemByTag(GuideSourceBox, _settings.GuideSource);
            SyncGuideSource();
            if (FindName("ChkAllowFullscreen") is CheckBox allowFullscreenChk)
                allowFullscreenChk.IsChecked = _settings.AllowFullscreen;
            if (FindName("ChkOpenLinksInSteam") is CheckBox openInSteamChk)
                openInSteamChk.IsChecked = _settings.OpenLinksInSteam;
            if (FindName("ChkPinAchievementsToTop") is CheckBox pinToTopChk)
                pinToTopChk.IsChecked = _settings.PinAchievementsToTopOfList;
            if (ChkShowAppIds != null) ChkShowAppIds.IsChecked = _settings.ShowAppIds;
            if (ChkCompactGames != null) ChkCompactGames.IsChecked = _settings.CompactGamesList;
            if (ChkShowAchDescriptions != null) ChkShowAchDescriptions.IsChecked = _settings.ShowAchievementDescriptions;
            if (ChkReducedMotion != null) ChkReducedMotion.IsChecked = _settings.ReducedMotion;
            if (ChkConfirmBulkActions != null) ChkConfirmBulkActions.IsChecked = _settings.ConfirmBulkActions;
            if (ChkRestoreLastGame != null) ChkRestoreLastGame.IsChecked = _settings.RestoreLastGame;
            if (FindName("ChkDisconnectOnGameChange") is CheckBox disconnectChk) disconnectChk.IsChecked = _settings.DisconnectOnGameChange;
            ChkAutomaticUpdates.IsChecked = _settings.AutomaticUpdates;
            ChkStartLogo.IsChecked = _settings.StartLogo;
            ChkTabSidebar.IsChecked = _settings.TabSidebar;
            ChkFastDiscussion.IsChecked = _settings.FastDiscussion;
            ChkAutoTrack.IsChecked = _settings.AutoTrack;
        }

        private void BtnResetSettings_Click(object sender, RoutedEventArgs e)
        {
            uint prevLastAppId = _settings.LastOpenedAppId;
            var prevUserPins = _settings.PinnedAchievementsByUserApp;
            var prevLegacyPins = _settings.PinnedAchievementsByApp;
            _isLoadingSettings = true;
            _settings = new AppSettings
            {
                LastOpenedAppId = prevLastAppId,
                PinnedAchievementsByUserApp = prevUserPins,
                PinnedAchievementsByApp = prevLegacyPins
            };
            SelectThemeComboItem(_settings.ThemeMode); SelectFpsComboItem(_settings.EffectsFps);
            SelectComboItemByTag(ParticleDensityComboBox, _settings.ParticleDensity, 1);
            SelectComboItemByTag(BitmapQualityComboBox, _settings.BitmapQuality, 1);
            SyncSettingsCheckboxes();
            _isLoadingSettings = false;
            SetSidebarOpen(true, animate: false);
            ApplyTheme(); ApplySettingsVisuals(); ApplyBitmapScalingSettings(); RebuildDisplayedAchievements(); SaveSettings();
            ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Settings restored to defaults") : "Настройки сброшены по умолчанию"));
        }

        private void ClearGames_Click(object sender, RoutedEventArgs e) { SearchBox.Clear(); SearchBox.Focus(); }
        private void ShowAllGames_Click(object sender, RoutedEventArgs e)
        {
            _shelf = Shelf.All;
            if (SearchBox.Text.Length != 0) SearchBox.Clear();
            else ApplyGamesFilter();
            FindVisualChild<ScrollViewer>(GamesList)?.ScrollToTop();
        }
        private void ClearAchievementSearch_Click(object sender, RoutedEventArgs e) { AchSearchBox.Clear(); AchSearchBox.Focus(); }

        private void UpdateSearchPlaceholderVisibility()
        {
            if (SearchBox != null && SearchPlaceholderText != null)
                SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (ClearGames != null) ClearGames.Visibility = string.IsNullOrEmpty(SearchBox?.Text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowToast(string message, bool isError = false)
        {
            if (ToastBanner == null || ToastText == null || ToastDot == null) return;
            _toastTimer?.Stop();
            ToastText.Text = message;
            var color = isError ? System.Windows.Media.Color.FromRgb(0xC9, 0x4A, 0x5A) : ((SolidColorBrush)FindResource("AccentGreen")).Color;
            ToastBanner.BorderBrush = new SolidColorBrush(color);
            ToastDot.Fill = new SolidColorBrush(color);
            ToastBanner.Visibility = Visibility.Visible; ToastBanner.Opacity = 1.0;

            _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(2.8), DispatcherPriority.Normal, (_, _) =>
            {
                _toastTimer?.Stop(); ToastBanner.Opacity = 0.0; ToastBanner.Visibility = Visibility.Collapsed;
            }, Dispatcher);
            _toastTimer.Start();
        }

        private bool _profileValid = true;
        private void LoadSettings()
        {
            _isLoadingSettings = true;
            try
            {
                bool existing = File.Exists(ProtectedSettingsPath);
                var loaded = PrivacyStorageService.LoadProtectedJson<AppSettings>(ProtectedSettingsPath);
                if (existing && loaded == null)
                    throw new InvalidDataException((UiLanguage.UseCatalog ? UiLanguage.Text("Cannot read profile.") : "Профиль не читается."));
                if (!existing && File.Exists(LegacySettingsPath))
                {
                    loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(LegacySettingsPath),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                        ?? throw new InvalidDataException((UiLanguage.UseCatalog ? UiLanguage.Text("No settings.") : "Пустые настройки."));
                    _settings = loaded;
                    PrivacyStorageService.SaveProtectedJson(ProtectedSettingsPath, loaded);
                    var check = PrivacyStorageService.LoadProtectedJson<AppSettings>(ProtectedSettingsPath);
                    if (check == null || JsonSerializer.Serialize(check) != JsonSerializer.Serialize(loaded))
                        throw new InvalidDataException((UiLanguage.UseCatalog ? UiLanguage.Text("Saved settings could not be verified.") : "Не удалось проверить сохранённые настройки."));
                }
                if (loaded != null)
                {
                    _settings = loaded;
                    MigrateLegacyPinnedAchievements();
                    if (File.Exists(LegacySettingsPath) && UpgradeCleanup.Folder(AppDataDir) &&
                        File.GetLastWriteTimeUtc(LegacySettingsPath) <= File.GetLastWriteTimeUtc(ProtectedSettingsPath))
                    {
                        try { File.Delete(LegacySettingsPath); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch { _profileValid = false; }

            _settings.PinnedAchievementsByApp ??= new Dictionary<uint, List<string>>();
            _settings.EffectsFps = NormalizeFps(_settings.EffectsFps);
            SelectThemeComboItem(_settings.ThemeMode); SelectFpsComboItem(_settings.EffectsFps);
            SelectComboItemByTag(ParticleDensityComboBox, _settings.ParticleDensity, 1);
            SelectComboItemByTag(BitmapQualityComboBox, _settings.BitmapQuality, 1);
            SyncSettingsCheckboxes();
            ApplyTheme(); ApplySettingsVisuals(); ApplyBitmapScalingSettings();
            _isLoadingSettings = false;
        }

        private void SaveSettings()
        {
            if (!_profileValid || _isLoadingSettings) return;
            try { PrivacyStorageService.SaveProtectedJson(ProtectedSettingsPath, _settings); }
            catch { }
        }

        private void ApplySettingsVisuals()
        {
            ApplyWindowMaximizePolicy();
            OnPropertyChanged(nameof(ShowAppIds));
            OnPropertyChanged(nameof(ShowAchievementDescriptions));
            if (GamesList == null) return;
            var baseStyle = (Style)FindResource("SafeListBoxItemStyle");
            var gameItemStyle = new Style(typeof(ListBoxItem), baseStyle);
            gameItemStyle.Setters.Add(new Setter(Control.PaddingProperty, _settings.CompactGamesList ? new Thickness(10, 4, 10, 4) : new Thickness(10, 8, 10, 8)));
            gameItemStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            GamesList.ItemContainerStyle = gameItemStyle;
        }

        private void SettingsPage_Checked(object sender, RoutedEventArgs e)
        {
            if (PageUpdate == null) return;
            bool all = sender == PrefAll;
            PageTheme.Visibility = all || sender == PrefTheme ? Visibility.Visible : Visibility.Collapsed;
            PageEffects.Visibility = PageTheme.Visibility;
            PageGames.Visibility = all || sender == PrefGames ? Visibility.Visible : Visibility.Collapsed;
            PageSteam.Visibility = all || sender == PrefSteam ? Visibility.Visible : Visibility.Collapsed;
            PageUpdate.Visibility = all || sender == PrefUpdate ? Visibility.Visible : Visibility.Collapsed;
            SettingsList.ScrollToTop();
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Visible; }
        private void BtnCloseSettings_Click(object sender, RoutedEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Collapsed; }
        private void SettingsOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Collapsed; }
        private void SettingsCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

        private void SettingChanged(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;
            if (FindName("ChkOpenLinksInSteam") is CheckBox openInSteamChk)
                _settings.OpenLinksInSteam = openInSteamChk.IsChecked == true;
            if (FindName("ChkPinAchievementsToTop") is CheckBox pinToTopChk)
                _settings.PinAchievementsToTopOfList = pinToTopChk.IsChecked == true;
            _settings.ShowAppIds = ChkShowAppIds?.IsChecked == true;
            _settings.CompactGamesList = ChkCompactGames?.IsChecked == true;
            _settings.ShowAchievementDescriptions = ChkShowAchDescriptions?.IsChecked == true;
            _settings.ReducedMotion = ChkReducedMotion?.IsChecked == true;
            _settings.ConfirmBulkActions = ChkConfirmBulkActions?.IsChecked == true;
            _settings.RestoreLastGame = ChkRestoreLastGame?.IsChecked == true;
            if (FindName("ChkAllowFullscreen") is CheckBox allowFullscreenChk)
                _settings.AllowFullscreen = allowFullscreenChk.IsChecked == true;
            if (FindName("ChkDisconnectOnGameChange") is CheckBox disconnectChk) _settings.DisconnectOnGameChange = disconnectChk.IsChecked == true;
            _settings.AutomaticUpdates = ChkAutomaticUpdates.IsChecked == true;
            _settings.StartLogo = ChkStartLogo.IsChecked == true;
            _settings.TabSidebar = ChkTabSidebar.IsChecked == true;
            _settings.FastDiscussion = ChkFastDiscussion.IsChecked == true;
            _settings.AutoTrack = ChkAutoTrack.IsChecked == true;
            if (!_settings.AutoTrack)
            {
                _running = null;
                ActiveGameButton.Visibility = Visibility.Collapsed;
                HideHint();
            }
            ApplySettingsVisuals();
            var palette = ResolvePalette(_settings.ThemeMode, out _);
            ApplySeasonEffect(palette.EffectKind);
            RebuildDisplayedAchievements();
            SaveSettings();
        }

        private bool _removing;
        private async void RemoveApplication_Click(object sender, RoutedEventArgs e)
        {
            if (_removing || _closing) return;
            if (_isDownloadingUpdate || _preparingUpdate || _isConnectingSteam || _disconnecting ||
                _steamLock.CurrentCount == 0 || _autoSaveTimer?.IsEnabled == true || _achievements.Any(a => a.HasLocalEdit))
            {
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Finish updating or save your Steam changes first.") : "Сначала завершите обновление или сохраните изменения Steam."), true);
                return;
            }
            if (System.Windows.MessageBox.Show(this,
                (UiLanguage.UseCatalog ? UiLanguage.Text("Remove this copy of Achievement Launcher and all its local data?\n\n") : "Удалить эту копию Achievement Launcher и все её локальные данные?\n\n") +
                (UiLanguage.UseCatalog ? UiLanguage.Text("Settings, routes, history, cache and player data will be permanently deleted. ") : "Настройки, маршруты, история, кэш и данные плеера будут удалены без возможности восстановления. ") +
                (UiLanguage.UseCatalog ? UiLanguage.Text("Other copies in this Windows profile also use this data.\n\n") : "Другие копии лаунчера в этом профиле тоже используют эти данные.\n\n") +
                (UiLanguage.UseCatalog ? UiLanguage.Text("Steam games, saves and achievements will remain. Continue?") : "Игры, сохранения и достижения Steam останутся. Продолжить?"),
                (UiLanguage.UseCatalog ? UiLanguage.Text("Remove app and data") : "Удалить приложение и данные"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                != MessageBoxResult.Yes) return;
            _removing = true;
            _updateCts?.Cancel();
            IsEnabled = false;
            try
            {
                await ApplicationRemoval.PrepareAsync(_startupCts.Token);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                if (_closing) return;
                _removing = false;
                IsEnabled = true;
                LogCrash(ex);
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Could not start removal. ") : "Не удалось начать удаление. ") + ex.Message, true);
            }
        }

        private readonly CancellationTokenSource _startupCts = new();
        private bool CanAutoUpdate() => _profileValid && !_removing && !_closing && _settings.AutomaticUpdates && _running == null &&
            !_isConnectingSteam && !_disconnecting && _session == null && _steamLock.CurrentCount > 0 &&
            _autoSaveTimer?.IsEnabled != true && !_achievements.Any(a => a.HasLocalEdit) &&
            !RouteOverlay.IsVisible && !AchievementDetailOverlay.IsVisible && !SettingsOverlay.IsVisible;

        private async void StartupMaintenance(object? sender, EventArgs e)
        {
            ContentRendered -= StartupMaintenance;
            if (!_profileValid)
            {
                UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Could not read or migrate settings. The originals are safe. Saving and automatic updates are paused.") : "Не удалось прочитать или перенести настройки. Исходные файлы сохранены. Запись настроек и автообновление приостановлены.");
                ShowToast(UpdateStatusText.Text, true);
                return;
            }
            if (!File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, GitHubUpdateService.Helper))) return;
            var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
            if (args is ["--installed"] or ["--upgrade-machine"] or ["--after-update", _, _])
            {
                try
                {
                    using var self = Process.GetCurrentProcess();
                    var started = self.StartTime.ToUniversalTime();
                    await Task.Run(() => UpgradeCleanup.Run(AppDataDir, System.IO.Path.GetTempPath(),
                        args.Length == 3 ? args[1] : null, started), _startupCts.Token);
                    if (_closing) return;
                    var note = await LegacyInstall.MigrateAsync(args[0] == "--upgrade-machine", _startupCts.Token);
                    if (!_closing && note != null) { UpdateStatusText.Text = note; ShowToast(note); }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    if (_closing) return;
                    LogCrash(ex);
                    UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("The previous installation was kept. Run setup again to remove it.") : "Старая установка сохранена. Повторите запуск установщика для её удаления.");
                    ShowToast(UpdateStatusText.Text, true);
                }
                return;
            }
            // Never repeat a failed update in a restart loop.
            if (args.Length != 0 || !CanAutoUpdate() || _updateCts != null) return;
            await CheckUpdatesAsync(true);
        }

        private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync(false);

        private async Task CheckUpdatesAsync(bool automatic)
        {
            if (_isDownloadingUpdate)
            {
                _updateCts?.Cancel();
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Cancelling download…") : "Отмена загрузки...");
                return;
            }

            _pendingUpdateInfo = null;
            _updateCts?.Cancel();
            _updateCts?.Dispose();
            _updateCts = new CancellationTokenSource();
            var ct = _updateCts.Token;

            var btn = BtnCheckUpdates;
            if (btn != null) btn.IsEnabled = false;
            if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Checking for updates…") : "Проверка обновлений...");

            try
            {
                var info = await _updateService.CheckForUpdateAsync(ct);
                if (_closing || ct.IsCancellationRequested || _updateCts?.Token != ct) return;
                if (!info.HasUpdate)
                {
                    if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Up to date ({info.CurrentVersion})") : $"Актуальная версия ({info.CurrentVersion})");
                    if (!automatic) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"You have the latest version {info.CurrentVersion}") : $"Установлена актуальная версия {info.CurrentVersion}"));
                    return;
                }

                _pendingUpdateInfo = info;
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Version {info.LatestVersion} is available") : $"Доступна {info.LatestVersion}");

                if (automatic && !CanAutoUpdate()) return;
                if (UpdateCurrentVersionText != null) UpdateCurrentVersionText.Text = info.CurrentVersion;
                if (UpdateLatestVersionText != null) UpdateLatestVersionText.Text = info.LatestVersion;
                if (UpdateReleaseNotesText != null)
                {
                    UpdateReleaseNotesText.Text = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                        ? (UiLanguage.UseCatalog ? UiLanguage.Text("Stability improvements and bug fixes.") : "Улучшения стабильности и исправления ошибок.")
                        : info.ReleaseNotes.Trim();
                }

                ResetUpdateModalState();
                if (UpdateOverlay != null) UpdateOverlay.Visibility = Visibility.Visible;
                if (automatic)
                {
                    StopIntro();
                    await InstallUpdateAsync(true);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("GitHub check timed out") : "Истекло время проверки GitHub");
            }
            catch (OperationCanceledException)
            {
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Check cancelled") : "Проверка отменена");
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Update check cancelled") : "Проверка обновлений отменена"));
            }
            catch (HttpRequestException ex)
            {
                LogCrash(ex);
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Network error checking GitHub") : "Ошибка сети при проверке GitHub");
                if (!automatic) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Could not reach GitHub Releases") : "Не удалось связаться с GitHub Releases"), isError: true);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (UpdateStatusText != null) UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Error: {ex.Message}") : $"Ошибка: {ex.Message}");
                if (!automatic) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Update error: {ex.Message}") : $"Ошибка обновления: {ex.Message}"), isError: true);
            }
            finally
            {
                if (_updateCts?.Token == ct) { _updateCts.Dispose(); _updateCts = null; }
                if (btn != null && !_isDownloadingUpdate)
                    btn.IsEnabled = true;
            }
        }

        private void ResetUpdateModalState()
        {
            if (UpdateProgressPanel != null) UpdateProgressPanel.Visibility = Visibility.Collapsed;
            if (UpdateProgressBar != null) UpdateProgressBar.Value = 0;
            if (UpdateProgressPercentText != null) UpdateProgressPercentText.Text = "0%";
            if (UpdateProgressLabel != null) UpdateProgressLabel.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Downloading update…") : "Скачивание обновления…");
            if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = _pendingUpdateInfo?.Portable == true
                ? (UiLanguage.UseCatalog ? UiLanguage.Text("Files will be replaced in this folder. The launcher will restart automatically.") : "Файлы будут заменены в этой папке. Лаунчер перезапустится сам.")
                : (UiLanguage.UseCatalog ? UiLanguage.Text("The launcher will replace files and restart automatically.") : "Лаунчер сам заменит файлы и перезапустится.");
            if (BtnUpdateLater != null) { BtnUpdateLater.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Later") : "Позже"); BtnUpdateLater.IsEnabled = true; }
            if (BtnInstallUpdate != null) { BtnInstallUpdate.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Update now") : "Обновить сейчас"); BtnInstallUpdate.IsEnabled = true; }
            if (BtnCloseUpdateModal != null) BtnCloseUpdateModal.IsEnabled = true;
        }

        private async void BtnInstallUpdate_Click(object sender, RoutedEventArgs e) => await InstallUpdateAsync(false);

        private async Task InstallUpdateAsync(bool automatic)
        {
            var pending = _pendingUpdateInfo;
            if (pending?.DownloadUrl == null || _isDownloadingUpdate) return;
            string latestVersion = pending.LatestVersion;
            _updateCts?.Cancel(); _updateCts?.Dispose(); _updateCts = new CancellationTokenSource(); var ct = _updateCts.Token;
            _isDownloadingUpdate = true;
            if (UpdateProgressPanel != null) UpdateProgressPanel.Visibility = Visibility.Visible;
            if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Downloading version {latestVersion}…") : $"Загружаю версию {latestVersion}...");
            if (BtnInstallUpdate != null) { BtnInstallUpdate.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Downloading…") : "Скачивание..."); BtnInstallUpdate.IsEnabled = false; }
            if (BtnUpdateLater != null) BtnUpdateLater.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Cancel") : "Отменить");
            if (BtnCloseUpdateModal != null) BtnCloseUpdateModal.IsEnabled = false;
            if (BtnCheckUpdates != null) { BtnCheckUpdates.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Cancel") : "Отменить"); BtnCheckUpdates.IsEnabled = true; }
            string? package = null;
            bool handedOff = false;
            try
            {
                var progress = new Progress<int>(pct =>
                {
                    if (!_isDownloadingUpdate || _preparingUpdate || ct.IsCancellationRequested || _updateCts?.Token != ct) return;
                    UpdateProgressBar.Value = pct;
                    UpdateProgressPercentText.Text = $"{pct}%";
                    UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Downloading {latestVersion}: {pct}%") : $"Скачивание {latestVersion}: {pct}%");
                });
                package = await _updateService.DownloadPackageAsync(pending, progress, ct);
                ct.ThrowIfCancellationRequested();
                if ((automatic && !CanAutoUpdate()) || _isConnectingSteam || _disconnecting || _steamLock.CurrentCount == 0 ||
                    _autoSaveTimer?.IsEnabled == true || (IsSteamConnectedToCurrentGame() && _achievements.Any(a => a.HasLocalEdit)))
                    throw new InvalidOperationException((UiLanguage.UseCatalog ? UiLanguage.Text("Wait for Steam to save changes and retry.") : "Дождитесь сохранения изменений Steam и повторите обновление."));
                _preparingUpdate = true;
                if (BtnUpdateLater != null) BtnUpdateLater.IsEnabled = false;
                if (BtnCheckUpdates != null) BtnCheckUpdates.IsEnabled = false;
                UpdateProgressBar.Value = 100;
                UpdateProgressPercentText.Text = "100%";
                UpdateProgressLabel.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Verifying files…") : "Проверка файлов…");
                if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Preparing to restart automatically…") : "Подготовка к автоматическому перезапуску…");
                await GitHubUpdateService.StartUpdateAsync(package, pending, ct);
                handedOff = true;
                _preparingUpdate = false;
                Application.Current.Shutdown();
            }
            catch (OperationCanceledException)
            {
                UpdateStatusText.Text = ct.IsCancellationRequested ? (UiLanguage.UseCatalog ? UiLanguage.Text("Download cancelled") : "Загрузка отменена") : (UiLanguage.UseCatalog ? UiLanguage.Text("Download timed out. Try again.") : "Истекло время загрузки. Повторите попытку.");
                ResetUpdateModalState();
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Update cancelled") : "Обновление отменено");
                ResetUpdateModalState();
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                UpdateStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Update failed") : "Не удалось обновить приложение");
                ResetUpdateModalState();
                if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = ex.Message;
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Update error: {ex.Message}") : $"Ошибка обновления: {ex.Message}"), isError: true);
            }
            finally
            {
                _preparingUpdate = false;
                _isDownloadingUpdate = false;
                if (!handedOff && package != null) GitHubUpdateService.CleanPackage(new DirectoryInfo(System.IO.Path.GetDirectoryName(package)!).Name);
                if (BtnCheckUpdates != null) { BtnCheckUpdates.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Check now") : "Проверить"); BtnCheckUpdates.IsEnabled = true; }
                _updateCts?.Dispose();
                _updateCts = null;
            }
        }

        private void BtnCloseUpdateModal_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloadingUpdate)
            {
                _updateCts?.Cancel();
                return;
            }
            if (UpdateOverlay != null) UpdateOverlay.Visibility = Visibility.Collapsed;
        }

        private void UpdateOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_isDownloadingUpdate && UpdateOverlay != null)
                UpdateOverlay.Visibility = Visibility.Collapsed;
        }

        private void UpdateCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

        private async void BtnClearIconCache_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;
            try
            {
                _iconCts?.Cancel(); _iconCts?.Dispose(); _iconCts = new CancellationTokenSource();
                var ct = _iconCts.Token;
                _iconCache.Clear(); _manifestCache.Clear(); _bannerCache.Clear();
                foreach (var item in _achievements) item.Icon = null;

                var (deletedCount, failedCount) = await Task.Run(() =>
                {
                    int deleted = 0, failed = 0;
                    if (!Directory.Exists(IconsCacheDir)) return (deleted, failed);
                    foreach (var file in Directory.EnumerateFiles(IconsCacheDir, "*", SearchOption.AllDirectories))
                    {
                        try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); deleted++; }
                        catch { failed++; }
                    }
                    return (deleted, failed);
                });

                if (_lastSelectedAppId != 0 && _achievements.Count > 0)
                    _ = LoadAchievementIconsAsync(_lastSelectedAppId, _achievements.ToList(), ct);

                if (StatusText != null)
                    StatusText.Text = failedCount == 0 ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Cleared icon cache ({deletedCount} files).") : $"Кеш иконок очищен (удалено файлов: {deletedCount}).") : (UiLanguage.UseCatalog ? UiLanguage.Format($"Partly cleared: {deletedCount} deleted, {failedCount} in use.") : $"Кеш очищен частично: удалено {deletedCount}, занято {failedCount}.");
                ShowToast(failedCount == 0 ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Icon cache cleared ({deletedCount})") : $"Кеш иконок очищен ({deletedCount})") : (UiLanguage.UseCatalog ? UiLanguage.Format($"Deleted {deletedCount}, in use {failedCount}") : $"Удалено {deletedCount}, занято {failedCount}"), isError: failedCount > 0);
            }
            catch (Exception ex) { LogCrash(ex); if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Cache error: {ex.Message}") : $"Ошибка очистки кеша: {ex.Message}"); ShowToast((UiLanguage.UseCatalog ? UiLanguage.Format($"Cache error: {ex.Message}") : $"Ошибка очистки кеша: {ex.Message}"), isError: true); }
            finally { if (btn != null) btn.IsEnabled = true; }
        }

        private void AchievementsList_Loaded(object sender, RoutedEventArgs e)
        {
            if (AchievementsList == null) return;
            _achievementsScrollViewer = FindVisualChild<ScrollViewer>(AchievementsList);
            if (_achievementsScrollViewer != null)
            {
                _achievementsScrollViewer.ScrollChanged -= AchievementsScrollViewer_ScrollChanged;
                _achievementsScrollViewer.ScrollChanged += AchievementsScrollViewer_ScrollChanged;
            }
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed) return typed;
                var result = FindVisualChild<T>(child);
                if (result != null) return result;
            }
            return null;
        }

        private void AchievementsScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_lastSelectedAppId == 0 || _achievements.Count == 0) return;
            _ = PrioritizeVisibleIconsAsync(_lastSelectedAppId, _iconCts?.Token ?? CancellationToken.None);
        }

        private static List<SteamGame> NormalizeGamesList(IEnumerable<SteamGame> games)
        {
            var normalized = games
                .Where(g => g != null && g.AppId > 0 && g.IsValidGame && !string.IsNullOrWhiteSpace(g.Name))
                .GroupBy(g => g.AppId)
                .Select(grp =>
                {
                    var chosen = grp.FirstOrDefault(x => x.IsInstalled) ?? grp.First();
                    chosen.InstallFolder ??= grp.Select(x => x.InstallFolder).FirstOrDefault(f => f != null);
                    chosen.IsInstalled = grp.Any(x => x.IsInstalled);
                    chosen.IsFromOtherAccount = grp.Any(x => x.IsFromOtherAccount);
                    if (string.IsNullOrWhiteSpace(chosen.OwnerSteamId))
                        chosen.OwnerSteamId = grp.Select(x => x.OwnerSteamId).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
                    return chosen;
                })
                .ToList();

            foreach (var game in normalized)
            {
                if (IsPlaceholderGameName(game.Name, game.AppId))
                    game.Name = $"Игра (AppID {game.AppId})";
            }

            return normalized;
        }

        private string BuildLibrarySummaryText()
        {
            int found = _allGames.Count;
            if (_publicList) return UiLanguage.UseCatalog ? UiLanguage.Format($"Steam profile · {found}") : $"Профиль Steam · {found}";
            if (_indexedApps.Count > 0)
            {
                int verified = _allGames.Count(g => g.IsInstalled && _indexedApps.Contains(g.AppId));
                return UiLanguage.UseCatalog ? UiLanguage.Format($"Local · {found} · verified installs: {verified}") : $"Локально · {found} · сверено установок: {verified}";
            }
            return (UiLanguage.UseCatalog ? UiLanguage.Format($"Steam library · {found}") : $"В библиотеке Steam · {found}");
        }

        internal void BindLibrary(List<SteamGame> games)
        {
            _allGames = games;
            _isGamesLoaded = true;
            ApplyGamesFilter();
        }

        private bool _catalogScanning;

        internal async Task ClassifyLibraryGamesAsync(List<SteamGame> games, CancellationToken ct)
        {
            _catalogScanning = true;
            try
            {
                var unknown = games.Where(g => string.IsNullOrEmpty(g.StoreType) || IsPlaceholderGameName(g.Name, g.AppId))
                    .OrderByDescending(g => g == _currentGame).ThenByDescending(g => IsPlaceholderGameName(g.Name, g.AppId))
                    .ThenByDescending(g => g.IsInstalled).ToArray();
                int emptyBatches = 0;
                foreach (var group in unknown.Chunk(32))
                {
                    ct.ThrowIfCancellationRequested();
                    var batch = await SteamCatalog.Browse(_iconHttpClient, group.Select(g => g.AppId), "russian", ct);
                    if (ct.IsCancellationRequested || _closing) return;
                    if (batch.Count == 0)
                    {
                        if (++emptyBatches >= 2) break;
                        continue;
                    }
                    emptyBatches = 0;
                    var changed = new List<SteamGame>();
                    foreach (var game in group)
                    {
                        if (!batch.TryGetValue(game.AppId, out var item)) continue;
                        SteamCatalog.Apply(game, item);
                        changed.Add(game);
                        if (game == _currentGame && !_bannerCache.ContainsKey(game.AppId))
                            _ = LoadBannerAsync(game);
                    }
                    RefreshGamesListPreservingView();
                    LibraryStatusText.Text = BuildLibrarySummaryText();
                    await Task.Run(() =>
                    {
                        foreach (var game in changed)
                        {
                            if (ct.IsCancellationRequested) break;
                            SteamGameLoader.SaveCachedMetadata(game);
                        }
                    }, ct);
                }
                await ClassifyRemainingAsync(games, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex) { LogCrash(ex); }
            finally { if (!ct.IsCancellationRequested) _catalogScanning = false; }
        }

        private async Task ClassifyRemainingAsync(List<SteamGame> games, CancellationToken ct)
        {
            using var throttle = new SemaphoreSlim(3, 3);
            var pending = games
                .Where(g => string.IsNullOrWhiteSpace(g.StoreType) || IsPlaceholderGameName(g.Name, g.AppId))
                .OrderByDescending(g => g == _currentGame)
                .ThenByDescending(g => IsPlaceholderGameName(g.Name, g.AppId))
                .ToList();
            int completed = 0;
            var refresh = Stopwatch.StartNew();

            var tasks = pending.Select(async game =>
            {
                try
                {
                    await throttle.WaitAsync(ct);
                    try
                    {
                        string knownNameBeforeLookup = game.Name;

                        if (string.IsNullOrWhiteSpace(game.StoreType))
                            await SteamGameLoader.FetchGameDetailsAsync(game, ct);

                        if (IsPlaceholderGameName(game.Name, game.AppId) &&
                            !IsPlaceholderGameName(knownNameBeforeLookup, game.AppId))
                        {
                            game.Name = knownNameBeforeLookup;
                        }

                        if (!ct.IsCancellationRequested && game.IsValidGame &&
                            IsPlaceholderGameName(game.Name, game.AppId))
                        {
                            await RefreshGameNameAsync(game, ct);
                        }

                        if (IsPlaceholderGameName(game.Name, game.AppId))
                            game.Name = $"Игра (AppID {game.AppId})";
                    }
                    finally { throttle.Release(); }

                    if (ct.IsCancellationRequested) return;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (ct.IsCancellationRequested || _closing) return;
                        if (!game.IsValidGame) _allGames.Remove(game);
                        completed++;
                        if (completed == pending.Count || refresh.ElapsedMilliseconds < 400) return;
                        refresh.Restart();
                        RefreshGamesListPreservingView();
                        if (LibraryStatusText != null)
                            LibraryStatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Scanning: {completed}/{pending.Count}\nGames: {_allGames.Count} · Demos: {_allGames.Count(g => g.IsDemo)}") : $"Поиск игр: {completed}/{pending.Count}\nНайдено: {_allGames.Count} · Демо: {_allGames.Count(g => g.IsDemo)}");
                    }, DispatcherPriority.Background);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { LogCrash(ex); }
            });

            try { await Task.WhenAll(tasks); }
            catch (OperationCanceledException) { }

            if (!ct.IsCancellationRequested)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested || _closing) return;
                    RefreshGamesListPreservingView();
                    if (LibraryStatusText != null)
                        LibraryStatusText.Text = BuildLibrarySummaryText();
                });
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) { UpdateSearchPlaceholderVisibility(); ApplyGamesFilter(); }
        private void LibrarySection_Click(object sender, RoutedEventArgs e)
        {
            _shelf = sender == FilterInstalled ? Shelf.Installed :
                sender == FilterDemos ? Shelf.Demos : Shelf.Other;
            ApplyGamesFilter();
            FindVisualChild<ScrollViewer>(GamesList)?.ScrollToTop();
        }

        private void RefreshSortLabel()
        {
            SortFlip.ScaleY = _descending ? -1 : 1;
            var order = _descending ? (UiLanguage.UseCatalog ? UiLanguage.Text("Sorted Z to A") : "Сортировка от Я до А") : (UiLanguage.UseCatalog ? UiLanguage.Text("Sort A to Z") : "Сортировка от А до Я");
            SortLibrary.ToolTip = order + (UiLanguage.UseCatalog ? UiLanguage.Text(". Click to reverse.") : ". Нажмите для обратного порядка.");
            System.Windows.Automation.AutomationProperties.SetName(SortLibrary, order);
        }

        private void SortLibrary_Click(object sender, RoutedEventArgs e)
        {
            _descending = !_descending;
            RefreshSortLabel();
            ApplyGamesFilter();
            FindVisualChild<ScrollViewer>(GamesList)?.ScrollToTop();
        }

        private void ApplyGamesFilter()
        {
            if (GamesList == null || SearchBox == null || FilterOther == null) return;
            BtnFilterAll.Tag = _shelf == Shelf.All ? "active" : "";
            FilterInstalled.Tag = _shelf == Shelf.Installed ? "active" : "";
            FilterDemos.Tag = _shelf == Shelf.Demos ? "active" : "";
            FilterOther.Tag = _shelf == Shelf.Other ? "active" : "";
            if (!_isGamesLoaded) return;
            string query = SearchBox.Text.Trim();
            var list = LibrarySections.Build(_allGames, _plans ?? [], _shelf, query, _descending);
            int total = _allGames.Count + (_plans?.Count(p => p.AppId == 0) ?? 0);
            AllLibraryCount.Text = total.ToString();
            CountInstalled.Text = _allGames.Count(g => LibrarySections.Includes(g, Shelf.Installed)).ToString();
            CountDemos.Text = _allGames.Count(g => LibrarySections.Includes(g, Shelf.Demos)).ToString();
            CountOther.Text = (_allGames.Count(g => LibrarySections.Includes(g, Shelf.Other)) + total - _allGames.Count).ToString();
            LibraryEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            LibraryEmptyText.Text = query.Length > 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("No games match this search") : "Игр по запросу нет") : (UiLanguage.UseCatalog ? UiLanguage.Text("No games in this section") : "В этом разделе пока нет игр");
            if (GamesList.ItemsSource is not List<object> current || !current.SequenceEqual(list))
            {
                GamesList.ItemsSource = list;
                if (_currentGame != null && list.Contains(_currentGame))
                    GamesList.SelectedItem = _currentGame;
            }

            if (!_restoredLastGame && _currentGame == null && _settings.RestoreLastGame && _settings.LastOpenedAppId != 0)
            {
                var match = list.OfType<SteamGame>().FirstOrDefault(g => g.AppId == _settings.LastOpenedAppId);
                if (match != null) { _restoredLastGame = true; GamesList.SelectedItem = match; }
            }
        }

        private void RefreshGamesListPreservingView()
        {
            if (GamesList == null || SearchBox == null)
                return;

            uint selectedAppId = (GamesList.SelectedItem as SteamGame)?.AppId
                ?? _currentGame?.AppId
                ?? 0;

            double scrollOffset = FindVisualChild<ScrollViewer>(GamesList)?.VerticalOffset ?? 0;

            ApplyGamesFilter();

            if (selectedAppId != 0)
            {
                var selectedGame = GamesList.Items
                    .OfType<SteamGame>()
                    .FirstOrDefault(g => g.AppId == selectedAppId);

                if (selectedGame != null)
                    GamesList.SelectedItem = selectedGame;
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (GamesList != null)
                    FindVisualChild<ScrollViewer>(GamesList)?.ScrollToVerticalOffset(scrollOffset);
            }), DispatcherPriority.ContextIdle);
        }

        private void GamesList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_catalogScanning || GamesList == null || (Math.Abs(e.VerticalChange) < 0.1 && Math.Abs(e.ExtentHeightChange) < 0.1))
                return;

            var panel = FindVisualChild<VirtualizingStackPanel>(GamesList);
            if (panel == null) return;
            foreach (var container in panel.Children.OfType<ListBoxItem>())
            {
                if (container.IsVisible && container.DataContext is SteamGame game &&
                    game.AppId != _lastSelectedAppId &&
                    IsPlaceholderGameName(game.Name, game.AppId))
                {
                    _ = RefreshGameNameAsync(game, _gameTypeScanCts?.Token ?? CancellationToken.None);
                }
            }
        }

        private async Task RefreshGameNameAsync(SteamGame game, CancellationToken cancellationToken)
        {
            if (game == null || !IsPlaceholderGameName(game.Name, game.AppId) ||
                !_gameNameRefreshInProgress.TryAdd(game.AppId, 0))
            {
                return;
            }

            string previousName = game.Name;

            try
            {
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                linkedCts.CancelAfter(TimeSpan.FromSeconds(18));

                await FetchStoreDetailsFastAsync(game, linkedCts.Token);

                if (cancellationToken.IsCancellationRequested)
                    return;

                if (IsPlaceholderGameName(game.Name, game.AppId))
                    game.Name = $"Игра (AppID {game.AppId})";

                if (!string.Equals(previousName, game.Name, StringComparison.Ordinal))
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_currentGame?.AppId == game.AppId && SelectedGameTitle != null)
                            SelectedGameTitle.Text = game.Name;

                        RefreshGamesListPreservingView();
                    }, DispatcherPriority.DataBind);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (IsPlaceholderGameName(game.Name, game.AppId))
                    game.Name = $"Игра (AppID {game.AppId})";
            }
            finally { _gameNameRefreshInProgress.TryRemove(game.AppId, out _); }
        }

        private TranslateTransform EnsureSidebarContentTranslate()
        {
            if (SidebarPanel?.Child is FrameworkElement content)
            {
                if (content.RenderTransform is TranslateTransform existing) return existing;
                var transform = new TranslateTransform(0, 0); content.RenderTransform = transform; return transform;
            }
            if (SidebarPanel?.RenderTransform is TranslateTransform fallback) return fallback;
            var panelTransform = new TranslateTransform(0, 0);
            if (SidebarPanel != null) SidebarPanel.RenderTransform = panelTransform;
            return panelTransform;
        }

        private void BtnBackToGames_Click(object sender, RoutedEventArgs e)
        {
            if (_isSidebarOpen) return;
            BtnToggleSidebar_Click(sender, e);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SearchBox?.Focus(); SearchBox?.SelectAll();
                if (GamesList?.SelectedItem != null) GamesList.ScrollIntoView(GamesList.SelectedItem);
            }), DispatcherPriority.Input);
        }

        private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
        {
            SetSidebarOpen(!_isSidebarOpen, animate: true);
            _settings.SidebarCollapsed = !_isSidebarOpen;
            SaveSettings();
        }

        private void SetSidebarOpen(bool opening, bool animate)
        {
            if (SidebarPanel == null || SidebarColumn == null || MainContentGrid == null || BtnBackToGames == null) return;
            _isSidebarOpen = opening;
            const double targetWidth = 305;
            var slide = EnsureSidebarContentTranslate();
            double from = SidebarPanel.Visibility == Visibility.Collapsed ? -targetWidth : slide.X;
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            SidebarPanel.ClipToBounds = true;

            void SetLayout(bool expanded)
            {
                SidebarColumn.Width = new GridLength(expanded ? targetWidth : 0);
                SidebarPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                MainContentGrid.Margin = expanded ? new Thickness(14) : new Thickness(52, 14, 14, 14);
                BtnBackToGames.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            }

            if (!animate || _settings.ReducedMotion || !SystemParameters.ClientAreaAnimation)
            {
                slide.X = 0;
                SetLayout(opening);
                return;
            }

            // Resize the lists once. Translating the existing visual avoids re-wrapping every row on each frame.
            if (opening) SetLayout(true);
            slide.X = opening ? 0 : -targetWidth;
            var move = new DoubleAnimation(from, slide.X, TimeSpan.FromMilliseconds(165))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            if (!opening) move.Completed += (_, _) =>
            {
                if (!_isSidebarOpen && !_closing) SetLayout(false);
            };
            slide.BeginAnimation(TranslateTransform.XProperty, move);
        }

        private static bool IsPlaceholderGameName(string? name, uint appId)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;

            string value = name.Trim();

            return value == appId.ToString() || SteamGameLoader.IsPlaceholderName(value)
                || value.Equals($"Игра (AppID {appId})", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("Игра (AppID ", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("appid_", StringComparison.OrdinalIgnoreCase)
                || value.Equals("Ошибка веб-страницы", StringComparison.OrdinalIgnoreCase)
                || value.Equals("Steam", StringComparison.OrdinalIgnoreCase)
                || value.Contains("Steam Community", StringComparison.OrdinalIgnoreCase);
        }

        private void CurrentGame_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(SteamGame.Name) &&
                e.PropertyName != nameof(SteamGame.HeaderImageUrl) &&
                e.PropertyName != nameof(SteamGame.ShortDescription) &&
                e.PropertyName != nameof(SteamGame.Developer) &&
                e.PropertyName != nameof(SteamGame.ReleaseDate) &&
                e.PropertyName != nameof(SteamGame.StoreType))
            {
                return;
            }

            if (sender is not SteamGame game)
                return;

            Action refresh = () =>
            {
                if (_currentGame != game || _closing)
                    return;
                if (e.PropertyName == nameof(SteamGame.HeaderImageUrl))
                {
                    if (!_bannerCache.ContainsKey(game.AppId)) _ = LoadBannerAsync(game);
                    return;
                }

                if (SelectedGameTitle != null)
                {
                    SelectedGameTitle.Text = IsPlaceholderGameName(game.Name, game.AppId)
                        ? $"Игра (AppID {game.AppId})"
                        : game.Name;
                }

                UpdateMetaAndDescription(game);
            };

            if (Dispatcher.CheckAccess()) refresh();
            else Dispatcher.BeginInvoke(refresh, DispatcherPriority.DataBind);
        }

        private void GamesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (GamesList?.SelectedItem is not SteamGame game) return;
            if (ReferenceEquals(game, _currentGame)) return;
            uint previousSession = _connectedAppId;
            bool disconnectPrevious = _settings.DisconnectOnGameChange &&
                previousSession != 0 && previousSession != game.AppId;
            _autoSaveTimer?.Stop();
            _connectCts?.Cancel();
            Interlocked.Increment(ref _connectGeneration);
            _isConnectingSteam = false;

            if (_currentGame != null)
                _currentGame.PropertyChanged -= CurrentGame_PropertyChanged;

            _currentGame = game;
            _currentGame.PropertyChanged += CurrentGame_PropertyChanged;

            _lastSelectedAppId = game.AppId;
            _restoredLastGame = true;
            ClearAchievementsList();
            if (disconnectPrevious)
                _ = DisconnectFromGameAsync(showToast: false, expectedAppId: previousSession);

            if (_settings.RestoreLastGame && _settings.LastOpenedAppId != game.AppId)
            {
                _settings.LastOpenedAppId = game.AppId;
                SaveSettings();
            }

            _iconCts?.Cancel(); _iconCts?.Dispose(); _iconCts = new CancellationTokenSource();
            _detailsCts?.Cancel(); _detailsCts?.Dispose(); _detailsCts = new CancellationTokenSource();

            if (IsPlaceholderGameName(game.Name, game.AppId))
                game.Name = $"Игра (AppID {game.AppId})";

            if (SelectedGameTitle != null) SelectedGameTitle.Text = game.Name ?? string.Empty;
            ApplyBannerVisual(_bannerCache.TryGetValue(game.AppId, out var cached) ? cached : null);
            UpdateMetaAndDescription(game);
            UpdateConnectionButtonsState();

            if (TabVideos?.IsChecked != true && _activeVideoAppId != game.AppId)
                StopReleaseVideoPlayback();

            if (DiscussionsCurrent(game.AppId))
                _ = OpenDiscussionsInsideAreaAsync();
            else if ((FindName("TabVideos") as RadioButton)?.IsChecked == true)
                _ = OpenOfficialReleaseVideoInsideAreaAsync(forceReload: false);

            _ = LoadBannerAsync(game);
            _ = LoadDetailsAsync(game, _detailsCts.Token);
            if (IsSteamConnectedToCurrentGame()) RefreshAchievementsFromSteam();
            else _ = LoadAchievementsFallbackPreviewAsync(game.AppId);
        }

        private async Task LoadAchievementsFallbackPreviewAsync(uint appId)
        {
            try
            {
                var ct = _iconCts?.Token ?? CancellationToken.None;
                string manifestPath = GetManifestCachePath(appId);
                Dictionary<string, AchievementIconManifestEntry>? manifest = null;

                if (_manifestCache.TryGetValue(appId, out var memManifest)) manifest = memManifest;
                else if (File.Exists(manifestPath))
                {
                    var json = await File.ReadAllTextAsync(manifestPath, ct);
                    if (ct.IsCancellationRequested || _lastSelectedAppId != appId || IsSteamConnectedToCurrentGame()) return;
                    manifest = JsonSerializer.Deserialize<Dictionary<string, AchievementIconManifestEntry>>(json);
                    if (manifest != null && manifest.Count > 0)
                        _manifestCache[appId] = new Dictionary<string, AchievementIconManifestEntry>(manifest, StringComparer.OrdinalIgnoreCase);
                }

                bool needsXmlMetadata = manifest == null || manifest.Count == 0 ||
                    manifest.Values.Any(v => string.IsNullOrWhiteSpace(v.Name) && string.IsNullOrWhiteSpace(v.Description));

                List<AchievementItem> items;
                if (needsXmlMetadata)
                {
                    if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Loading titles and descriptions from Steam Community…") : "Загрузка названий и описаний из Steam Community...");
                    var xmlItems = await FetchPublicAchievementsFromXmlAsync(appId, manifest, ct);
                    if (ct.IsCancellationRequested || _lastSelectedAppId != appId || IsSteamConnectedToCurrentGame()) return;

                    if (xmlItems.Count > 0)
                    {
                        items = xmlItems;
                    }
                    else if (manifest != null && manifest.Count > 0)
                    {
                        items = manifest.Select(kv => new AchievementItem
                        {
                            Id = kv.Key,
                            Name = string.IsNullOrWhiteSpace(kv.Value.Name) ? kv.Key : kv.Value.Name!,
                            Description = kv.Value.Description ?? string.Empty,
                            IsUnlocked = false,
                            IsHidden = false,
                            IsDlcAchievement = DetectDlcAchievement(kv.Key, kv.Value.Description ?? string.Empty)
                        }).ToList();
                    }
                    else
                    {
                        ClearAchievementsList();
                        UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                    if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Public list unavailable.") : "Публичный список недоступен.");
                        return;
                    }
                }
                else
                {
                    items = manifest!.Select(kv => new AchievementItem
                    {
                        Id = kv.Key,
                        Name = string.IsNullOrWhiteSpace(kv.Value.Name) ? kv.Key : kv.Value.Name!,
                        Description = kv.Value.Description ?? string.Empty,
                        IsUnlocked = false,
                        IsHidden = false,
                        IsDlcAchievement = DetectDlcAchievement(kv.Key, kv.Value.Description ?? string.Empty)
                    }).ToList();
                }

                ReplaceAchievementsList(items);
                if (StatusText != null) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Public achievements ({_achievements.Count}). Connect to see your progress.") : $"Публичные достижения ({_achievements.Count}). Подключитесь, чтобы увидеть свой прогресс.");

                _ = LoadAchievementIconsAsync(appId, _achievements.ToList(), ct);
                _ = LoadRarityForCurrentAchievementsAsync(appId, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async Task<List<AchievementItem>> FetchPublicAchievementsFromXmlAsync(
            uint appId,
            Dictionary<string, AchievementIconManifestEntry>? existingManifest,
            CancellationToken ct)
        {
            var result = new List<AchievementItem>();
            var mergedManifest = existingManifest != null
                ? new Dictionary<string, AchievementIconManifestEntry>(existingManifest, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string xml = await _iconHttpClient.GetStringAsync(
                    $"https://steamcommunity.com/stats/{appId}/achievements/?xml=1", ct);
                var doc = XDocument.Parse(xml);

                foreach (var node in doc.Descendants().Where(x =>
                             string.Equals(x.Name.LocalName, "achievement", StringComparison.OrdinalIgnoreCase)))
                {
                    string? apiName = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "apiname", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                    if (string.IsNullOrWhiteSpace(apiName)) continue;

                    string name = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "name", StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? apiName;
                    string desc = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "description", StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? string.Empty;
                    string? closed = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "iconClosed", StringComparison.OrdinalIgnoreCase))?.Value;
                    string? open = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "iconOpen", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(x.Name.LocalName, "iconOpened", StringComparison.OrdinalIgnoreCase))?.Value;

                    if (!mergedManifest.TryGetValue(apiName, out var entry))
                    {
                        entry = new AchievementIconManifestEntry();
                        mergedManifest[apiName] = entry;
                    }

                    entry.Open = string.IsNullOrWhiteSpace(entry.Open) ? NormalizeIconUrl(closed) : entry.Open;
                    entry.Closed = string.IsNullOrWhiteSpace(entry.Closed) ? NormalizeIconUrl(open) : entry.Closed;
                    entry.Name = string.IsNullOrWhiteSpace(name) ? apiName : name;
                    entry.Description = desc;

                    result.Add(new AchievementItem
                    {
                        Id = apiName,
                        Name = entry.Name,
                        Description = desc,
                        IsUnlocked = false,
                        IsHidden = false,
                        IsDlcAchievement = DetectDlcAchievement(apiName, desc)
                    });
                }

                if (mergedManifest.Count > 0)
                {
                    _manifestCache[appId] = mergedManifest;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            Directory.CreateDirectory(IconsCacheDir);
                            await File.WriteAllTextAsync(GetManifestCachePath(appId), JsonSerializer.Serialize(mergedManifest));
                        }
                        catch { }
                    });
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { LogCrash(ex); }

            return result;
        }

        private void ClearAchievementsList()
        {
            foreach (var old in _achievements)
                old.PropertyChanged -= AchievementItem_PropertyChanged;

            _achievements.Clear();
            _displayedAchievements = new();
            RefreshPinnedAchievementBar();
            UpdateEmptyAchievementsOverlay(requiresLaunchToView: false);

            if (AchievementsList != null && !ReferenceEquals(AchievementsList.ItemsSource, _displayedAchievements))
                AchievementsList.ItemsSource = _displayedAchievements;
        }

        private void ReplaceAchievementsList(List<AchievementItem> items)
        {
            _isSyncingAchievements = true;
            try
            {
                foreach (var old in _achievements) old.PropertyChanged -= AchievementItem_PropertyChanged;
                _achievements.Clear();
                foreach (var item in items)
                {
                    item.PropertyChanged += AchievementItem_PropertyChanged;
                    _achievements.Add(item);
                }
                uint appId = _currentGame?.AppId ?? _lastSelectedAppId;
                ApplyPinnedStateForApp(appId, items);
                RebuildDisplayedAchievements(resetScroll: true);
            }
            finally { _isSyncingAchievements = false; }
        }

        private void ApplyBannerVisual(BitmapImage? bitmap)
        {
            if (FindName("GameBannerBackdrop") is System.Windows.Controls.Image backdrop) backdrop.Source = bitmap;
            if (GameBanner != null)
            {
                GameBanner.Source = bitmap;
                var translate = FindName("GameBannerTranslate") as TranslateTransform ?? GameBanner.RenderTransform as TranslateTransform ?? new TranslateTransform(0, 0);
                GameBanner.RenderTransform = translate;
                translate.X = bitmap == null ? 0 : -ComputeInterestHorizontalBias(bitmap) * 14.0;
                translate.Y = 0;
            }
        }

        private void UpdateMetaAndDescription(SteamGame game, bool isLoading = false)
        {
            if (_currentGame != game) return;
            RefreshFacts(game, isLoading);
            string meta = "";
            if (!string.IsNullOrEmpty(game.Developer)) meta += game.Developer;
            if (!string.IsNullOrEmpty(game.ReleaseDate)) meta += (meta.Length > 0 ? "  •  " : "") + game.ReleaseDate;
            if (GameMetaText != null) GameMetaText.Text = meta;
            if (GameDescriptionText != null) RefreshDescription(game, isLoading);
        }

        private async Task LoadBannerAsync(SteamGame game)
        {
            try
            {
                if (_bannerCache.TryGetValue(game.AppId, out var cached)) { if (_lastSelectedAppId == game.AppId) ApplyBannerVisual(cached); return; }
                byte[]? imageBytes = await SteamGameLoader.DownloadImageBytesAsync(game.AppId, game.HeaderImageUrl);
                if (imageBytes == null || imageBytes.Length == 0) return;
                var bitmap = await Task.Run(() =>
                {
                    try
                    {
                        using var ms = new MemoryStream(imageBytes);
                        var bmp = new BitmapImage();
                        bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
                        return bmp;
                    }
                    catch { return null; }
                });
                if (bitmap == null) return;
                if (_bannerCache.Count > 25) _bannerCache.Clear();
                _bannerCache[game.AppId] = bitmap;
                if (_lastSelectedAppId == game.AppId) ApplyBannerVisual(bitmap);
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async Task FetchStoreDetailsFastAsync(SteamGame game, CancellationToken ct)
        {
            string cachePath = System.IO.Path.Combine(DetailsCacheDir, $"details_{game.AppId}.json");
            if (File.Exists(cachePath))
            {
                try
                {
                    var cached = JsonSerializer.Deserialize<CachedGameDetails>(await File.ReadAllTextAsync(cachePath, ct));
                    if (cached != null &&
                        !IsPlaceholderGameName(cached.Name, game.AppId) &&
                        !string.IsNullOrWhiteSpace(cached.ShortDescription) &&
                        cached.StoreFacts != null && !string.IsNullOrWhiteSpace(cached.StoreType))
                    {
                        game.ParentStoreId = cached.ParentStoreId;
                        game.StoreFacts = cached.StoreFacts;
                        game.StoreType = cached.StoreType;
                        if (!string.IsNullOrWhiteSpace(cached.Name)) game.Name = cached.Name;
                        if (!string.IsNullOrWhiteSpace(cached.Developer)) game.Developer = cached.Developer;
                        if (!string.IsNullOrWhiteSpace(cached.ReleaseDate)) game.ReleaseDate = cached.ReleaseDate;
                        game.ShortDescription = cached.ShortDescription;
                        if (!string.IsNullOrWhiteSpace(cached.HeaderImageUrl)) game.HeaderImageUrl = cached.HeaderImageUrl;
                        game.DetailsLoaded = true;
                        return;
                    }
                }
                catch { }
            }

            bool triedCatalog = false;
            uint lastPageId = 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                uint pageId = game.DescriptionAppId;
                bool parent = pageId != game.AppId;
                string lang = pageId != lastPageId ? "russian" : "english";
                lastPageId = pageId;
                try
                {
                    using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    requestTimeout.CancelAfter(TimeSpan.FromSeconds(4));
                    string raw = await _iconHttpClient.GetStringAsync(
                        $"https://store.steampowered.com/api/appdetails?appids={pageId}&l={lang}", requestTimeout.Token);
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.TryGetProperty(pageId.ToString(), out var appNode) &&
                        appNode.TryGetProperty("success", out var succ) && succ.ValueKind == JsonValueKind.True &&
                        appNode.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!parent)
                        {
                            if (data.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String)
                                game.StoreType = type.GetString()?.ToLowerInvariant() ?? "";
                            SteamGameLoader.ReadDemoParent(game, data);
                            if (data.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                                !IsPlaceholderGameName(name.GetString(), game.AppId))
                                game.Name = name.GetString()!.Trim();
                        }
                        if (data.TryGetProperty("short_description", out var desc) && desc.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(desc.GetString()))
                            game.ShortDescription = WebUtility.HtmlDecode(desc.GetString()!).Trim();
                        if (data.TryGetProperty("header_image", out var img) && img.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(img.GetString()))
                            game.HeaderImageUrl = img.GetString()!;
                        if (data.TryGetProperty("developers", out var devs) && devs.ValueKind == JsonValueKind.Array &&
                            devs.GetArrayLength() > 0 && devs[0].ValueKind == JsonValueKind.String)
                            game.Developer = devs[0].GetString();
                        if (!parent && data.TryGetProperty("release_date", out var rel) && rel.ValueKind == JsonValueKind.Object &&
                            rel.TryGetProperty("date", out var date) && date.ValueKind == JsonValueKind.String)
                            game.ReleaseDate = date.GetString();
                        game.StoreFacts = ParseStoreFacts(data);
                        if (!parent && _currentGame == game)
                        {
                            var movies = Trailer.ParseAll(raw, game.AppId);
                            if (movies.Length > 0) RememberMovies(game.AppId, movies);
                        }
                        if (game.DescriptionAppId == pageId && !string.IsNullOrWhiteSpace(game.ShortDescription) &&
                            !IsPlaceholderGameName(game.Name, game.AppId)) break;
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException) { }
                if (parent && lang == "russian" && string.IsNullOrWhiteSpace(game.ShortDescription))
                {
                    var pages = await SteamCatalog.Browse(_iconHttpClient, [pageId], lang, ct);
                    if (pages.TryGetValue(pageId, out var item))
                    {
                        if (item.Header.Length > 0) game.HeaderImageUrl = item.Header;
                        if (item.Description.Length > 0)
                        {
                            game.ShortDescription = item.Description;
                            break;
                        }
                    }
                }
                if (!triedCatalog && game.DescriptionAppId == game.AppId &&
                    (IsPlaceholderGameName(game.Name, game.AppId) || string.IsNullOrEmpty(game.StoreType) || game.IsDemo))
                {
                    triedCatalog = true;
                    await SteamGameLoader.RecoverIdentityAsync(game, ct);
                }
                if (attempt >= 1 && pageId == game.DescriptionAppId && lang == "english") break;
            }
            ct.ThrowIfCancellationRequested();

            if (IsPlaceholderGameName(game.Name, game.AppId))
                game.Name = $"Игра (AppID {game.AppId})";

            if (!IsPlaceholderGameName(game.Name, game.AppId))
            {
                game.DetailsLoaded = !string.IsNullOrWhiteSpace(game.StoreType) && game.StoreFacts != null;
                if (!game.DetailsLoaded || string.IsNullOrWhiteSpace(game.ShortDescription)) return;
                var toCache = new CachedGameDetails
                {
                    ParentStoreId = game.ParentStoreId,
                    Name = game.Name,
                    Developer = game.Developer,
                    ReleaseDate = game.ReleaseDate,
                    ShortDescription = game.ShortDescription,
                    HeaderImageUrl = game.HeaderImageUrl,
                    StoreFacts = game.StoreFacts,
                    StoreType = game.StoreType
                };
                _ = Task.Run(async () => { try { await File.WriteAllTextAsync(cachePath, JsonSerializer.Serialize(toCache)); } catch { } });
            }
        }

        private async Task LoadDetailsAsync(SteamGame game, CancellationToken ct)
        {
            try
            {
                if (game.DetailsLoaded &&
                    game.StoreFacts != null &&
                    !string.IsNullOrWhiteSpace(game.ShortDescription) &&
                    !IsPlaceholderGameName(game.Name, game.AppId))
                {
                    UpdateMetaAndDescription(game);
                    return;
                }

                UpdateMetaAndDescription(game, isLoading: true);

                using var linkedCts =
                    CancellationTokenSource.CreateLinkedTokenSource(ct);

                linkedCts.CancelAfter(TimeSpan.FromSeconds(15));

                // The selected card must complete its own load even when the sidebar is already resolving a name.
                await FetchStoreDetailsFastAsync(game, linkedCts.Token);

                if (ct.IsCancellationRequested ||
                    _lastSelectedAppId != game.AppId)
                    return;

                if (SelectedGameTitle != null)
                {
                    SelectedGameTitle.Text = IsPlaceholderGameName(game.Name, game.AppId)
                        ? $"Игра (AppID {game.AppId})"
                        : game.Name;
                }

                UpdateMetaAndDescription(game);
                ApplyGamesFilter();

                if (!_bannerCache.ContainsKey(game.AppId) &&
                    !string.IsNullOrWhiteSpace(game.HeaderImageUrl))
                {
                    _ = LoadBannerAsync(game);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogCrash(ex);

                if (_lastSelectedAppId == game.AppId)
                    UpdateMetaAndDescription(game);
            }
        }

        private async Task LoadAchievementsAsync(uint appId)
        {
            if (_closing || _disconnecting) return;
            if (IsSteamConnectedToCurrentGame()) { RefreshAchievementsFromSteam(); return; }
            _connectCts?.Cancel();
            _connectCts?.Dispose();
            _connectCts = new CancellationTokenSource();
            var ct = _connectCts.Token;
            long generation = ++_connectGeneration;
            _isConnectingSteam = true;
            UpdateConnectionButtonsState();
            StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Connecting…") : "Подключение…");
            bool Current() => !_closing && generation == _connectGeneration && _lastSelectedAppId == appId && !ct.IsCancellationRequested;
            bool held = false;
            SteamSession? pending = null;
            try
            {
                await _steamLock.WaitAsync(ct);
                held = true;
                if (!Current()) return;
                if (_session != null) await EndSessionLockedAsync(_session);
                if (!Current()) return;
                pending = await SteamSession.StartAsync(appId, ct);
                if (!Current()) return;
                pending.Exited += SessionExited;
                if (!pending.Alive) throw new IOException((UiLanguage.UseCatalog ? UiLanguage.Text("Steam ended the session.") : "Steam завершил сеанс."));
                _session = pending;
                _connectedAppId = _statsReadyAppId = appId;
                FillAchievementsList(pending.Initial.Items!);
                RefreshCurrentGameLicenseState();
                ApplyPinnedStateForApp(appId, _achievements);
                RebuildDisplayedAchievements();
                RecordProgress();
                RefreshPinnedAchievementBar();
                _ = LoadRarityForCurrentAchievementsAsync(appId, _iconCts?.Token ?? CancellationToken.None);
                StartGameProcessMonitor(appId);
                pending = null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (Current()) StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Could not connect. {ex.Message}") : $"Подключение не удалось. {ex.Message}");
            }
            finally
            {
                try
                {
                    if (pending != null)
                    {
                        if (_session == pending) await EndSessionLockedAsync(pending);
                        else await pending.DisposeAsync();
                    }
                }
                finally
                {
                    if (held) _steamLock.Release();
                    if (!_closing && generation == _connectGeneration)
                    {
                        _isConnectingSteam = false;
                        UpdateConnectionButtonsState();
                    }
                }
            }
        }


        private async Task LoadRarityForCurrentAchievementsAsync(uint appId, CancellationToken ct)
        {
            try
            {
                var rarityMap = await _rarityService.GetRarityAsync(appId, ct);
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                foreach (var item in _achievements)
                {
                    if (!string.IsNullOrWhiteSpace(item.Id) && rarityMap.TryGetValue(item.Id, out var pctById)) { item.RarityPercent = pctById; continue; }
                    string normName = AchievementRarityService.NormalizeTitle(item.Name);
                    if (!string.IsNullOrWhiteSpace(normName) && rarityMap.TryGetValue(normName, out var pctByName)) item.RarityPercent = pctByName;
                }
                RefreshProgress();
                if (_achSortMode is "RarityAsc" or "RarityDesc")
                    RebuildDisplayedAchievements();
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async void RefreshAchievementsFromSteam()
        {
            if (_session is not { } session) return;
            await _steamLock.WaitAsync();
            try
            {
                if (_session != session || !IsSteamConnectedToCurrentGame()) return;
                var response = await session.SendAsync(new());
                if (_session != session || !IsSteamConnectedToCurrentGame() || _closing) return;
                FillAchievementsList(response.Items!);
                RecordProgress();
                _ = LoadRarityForCurrentAchievementsAsync(_lastSelectedAppId, _iconCts?.Token ?? CancellationToken.None);
            }
            catch (Exception ex) { if (session.Alive) LogCrash(ex); }
            finally { _steamLock.Release(); }
        }

        private void FillAchievementsList(List<SteamEntry> rawList)
        {
            var items = new List<AchievementItem>();
            int unlockedCount = 0;

            foreach (var ach in rawList)
            {
                string achId = ach.Identifier ?? string.Empty;
                if (string.IsNullOrWhiteSpace(achId)) continue;
                bool isUnlocked = ach.State;
                if (isUnlocked) unlockedCount++;
                string desc = ach.Description ?? string.Empty;
                items.Add(new AchievementItem
                {
                    Id = achId,
                    Name = string.IsNullOrWhiteSpace(ach.Name) ? achId : ach.Name,
                    Description = desc,
                    IsUnlocked = isUnlocked,
                    SteamState = isUnlocked,
                    UnlockTime = isUnlocked ? ach.UnlockTime : null,
                    IsHidden = string.IsNullOrWhiteSpace(desc),
                    IsDlcAchievement = DetectDlcAchievement(achId, desc)
                });
            }

            ReplaceAchievementsList(items);
            if (StatusText != null)
            {
                StatusText.Text = _achievements.Count == 0
                    ? (UiLanguage.UseCatalog ? UiLanguage.Text("This game has no achievements.") : "У этой игры нет достижений.")
                    : (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked: {unlockedCount} of {_achievements.Count} · Account: {_session?.Initial.Name}") : $"Открыто: {unlockedCount} из {_achievements.Count} | Аккаунт: {_session?.Initial.Name}");
            }

            _ = LoadAchievementIconsAsync(_lastSelectedAppId, _achievements.ToList(), _iconCts?.Token ?? CancellationToken.None);
        }

        private void AchievementItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(AchievementItem.IsUnlocked) || sender is not AchievementItem item) return;
            uint appId = _lastSelectedAppId;
            if (appId == 0 || _isSyncingAchievements) return;
            ApplyAchievementIconForState(appId, item);
            if (_achFilter is AchievementFilterMode.Unlocked or AchievementFilterMode.Locked)
                RebuildDisplayedAchievements();
            int unlockedNow = _achievements.Count(a => a.IsUnlocked);
            if (StatusText != null)
                StatusText.Text = IsSteamConnectedToCurrentGame() ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked: {unlockedNow} of {_achievements.Count} (autosaving…)") : $"Открыто: {unlockedNow} из {_achievements.Count} (автосохранение...)") : (UiLanguage.UseCatalog ? UiLanguage.Text("Connect to the game to save.") : "Для сохранения подключитесь к игре.");
            if (IsSteamConnectedToCurrentGame()) ScheduleAutoSave(appId);
        }

        private void ApplyAchievementIconForState(uint appId, AchievementItem item)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) return;
            var cacheKey = (appId, item.Id, item.IsUnlocked);
            if (_iconCache.TryGetValue(cacheKey, out var cached)) { item.Icon = cached; return; }
            string diskPath = GetIconCachePath(appId, item.Id, item.IsUnlocked);
            if (File.Exists(diskPath))
            {
                try
                {
                    var bmp = DecodeBitmap(File.ReadAllBytes(diskPath));
                    if (bmp != null) { _iconCache[cacheKey] = bmp; item.Icon = bmp; return; }
                    File.Delete(diskPath);
                }
                catch { }
            }
            if (_manifestCache.TryGetValue(appId, out var manifest) && manifest.TryGetValue(item.Id, out var entry))
                _ = LoadOrDownloadIconAsync(appId, item, entry, isHighPriority: true, _iconCts?.Token ?? CancellationToken.None);
        }

        private void ScheduleAutoSave(uint appId)
        {
            _autoSaveAppId = appId;
            _autoSaveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, async (_, _) =>
            {
                _autoSaveTimer?.Stop();
                await AutoSaveAchievementsAsync(_autoSaveAppId);
            }, Dispatcher);
            _autoSaveTimer.Stop(); _autoSaveTimer.Start();
        }

        private Task AutoSaveAchievementsAsync(uint expectedAppId) => SaveChangesAsync(expectedAppId);

        private async Task SaveChangesAsync(uint expectedAppId, bool reset = false, bool notify = false)
        {
            if (_session is not { } session) return;
            bool Current() => !_closing && _session == session && session.AppId == expectedAppId && IsSteamConnectedToCurrentGame();
            await _steamLock.WaitAsync();
            try
            {
                if (!Current()) return;
                var before = _achievements.ToDictionary(a => a.Id, a => a.IsUnlocked);
                var edits = _achievements.Where(a => a.HasLocalEdit).ToDictionary(a => a.Id, a => a.IsUnlocked);
                var response = await session.SendAsync(new(Changes: edits, Reset: reset));
                if (!Current()) return;
                var fresh = response.Items!.ToDictionary(a => a.Identifier);
                _isSyncingAchievements = true;
                try
                {
                    foreach (var item in _achievements)
                    {
                        if (!fresh.TryGetValue(item.Id, out var ach)) continue;
                        item.SteamState = ach.State;
                        if (before[item.Id] != item.IsUnlocked) continue;
                        item.IsUnlocked = ach.State;
                        item.UnlockTime = ach.UnlockTime;
                        ApplyAchievementIconForState(expectedAppId, item);
                    }
                }
                finally { _isSyncingAchievements = false; }
                RebuildDisplayedAchievements();
                if (!_achievements.Any(a => a.HasLocalEdit)) RecordProgress();
                int count = fresh.Values.Count(a => a.State);
                StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked {count} of {fresh.Count} · {session.Initial.Name}") : $"Открыто {count} из {fresh.Count} · {session.Initial.Name}");
                if (notify) ShowToast(reset ? (UiLanguage.UseCatalog ? UiLanguage.Format($"Unlocked after reset: {count} of {fresh.Count}") : $"После сброса открыто {count} из {fresh.Count}") : (UiLanguage.UseCatalog ? UiLanguage.Format($"Saved to Steam ({count}/{fresh.Count})") : $"Сохранено в Steam ({count}/{fresh.Count})"));
            }
            catch (Exception ex)
            {
                if (Current()) { LogCrash(ex); StatusText.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Could not save. {ex.Message}") : $"Не удалось сохранить. {ex.Message}"); }
            }
            finally { _steamLock.Release(); }
        }


        private static string GetIconCachePath(uint appId, string achId, bool isUnlocked) =>
            System.IO.Path.Combine(IconsCacheDir, $"{appId}_{Regex.Replace(achId ?? "unknown", @"[^\w\-]", "_")}_v4_{(isUnlocked ? "o" : "c")}.png");

        private static string GetManifestCachePath(uint appId) => System.IO.Path.Combine(IconsCacheDir, $"{appId}_manifest_v4.json");
        private static string? PickIconUrl(AchievementIconManifestEntry? entry, bool isUnlocked) => entry == null ? null : (isUnlocked ? (entry.Open ?? entry.Closed) : (entry.Closed ?? entry.Open));

        private static string NormalizeIconUrl(string? rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return string.Empty;
            string url = WebUtility.HtmlDecode(rawUrl).Trim();
            return url.StartsWith("//") ? "https:" + url : url;
        }

        private static IEnumerable<string> ExpandIconCdnCandidates(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) yield break;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) yield break;

            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (emitted.Add(uri.ToString())) yield return uri.ToString();

            string path = uri.AbsolutePath;
            if (path.Contains("/steamcommunity/public/images/apps/", StringComparison.OrdinalIgnoreCase))
            {
                string modernPath = path.Replace(
                    "/steamcommunity/public/images/apps/",
                    "/community_assets/images/apps/",
                    StringComparison.OrdinalIgnoreCase);
                var modern = new UriBuilder(uri)
                {
                    Scheme = Uri.UriSchemeHttps,
                    Host = "shared.fastly.steamstatic.com",
                    Port = -1,
                    Path = modernPath
                }.Uri.ToString();
                if (emitted.Add(modern)) yield return modern;
            }

            foreach (var host in new[]
            {
                "shared.fastly.steamstatic.com",
                "cdn.cloudflare.steamstatic.com",
                "cdn.akamai.steamstatic.com",
                "media.steampowered.com"
            })
            {
                if (string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase)) continue;
                var alternative = new UriBuilder(uri)
                {
                    Scheme = Uri.UriSchemeHttps,
                    Host = host,
                    Port = -1
                }.Uri.ToString();
                if (emitted.Add(alternative)) yield return alternative;
            }
        }

        private async Task ParseHtmlIconsAsync(
            uint appId,
            string lang,
            List<AchievementItem> items,
            Dictionary<string, AchievementIconManifestEntry> manifest,
            CancellationToken ct)
        {
            string[] pageUrls =
            {
                $"https://steamcommunity.com/achievements/{appId}?l={lang}",
                $"https://steamcommunity.com/achievements/{appId}/?l={lang}",
                $"https://steamcommunity.com/stats/{appId}/achievements/?l={lang}"
            };

            var byTitle = new Dictionary<string, List<AchievementItem>>(StringComparer.OrdinalIgnoreCase);
            var byId = items
                .Where(i => !string.IsNullOrWhiteSpace(i.Id))
                .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                string normalized = AchievementRarityService.NormalizeTitle(item.Name);
                if (string.IsNullOrWhiteSpace(normalized)) continue;
                if (!byTitle.TryGetValue(normalized, out var list))
                {
                    list = new List<AchievementItem>();
                    byTitle[normalized] = list;
                }
                list.Add(item);
            }

            foreach (string pageUrl in pageUrls)
            {
                ct.ThrowIfCancellationRequested();
                string html;
                try
                {
                    html = await _iconHttpClient.GetStringAsync(pageUrl, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    LogCrash(new InvalidOperationException($"Не удалось загрузить HTML достижений {appId} ({lang}): {pageUrl}", ex));
                    continue;
                }

                if (string.IsNullOrWhiteSpace(html)) continue;

                var rows = Regex.Matches(
                    html,
                    @"<(?:div|li|article)\b(?=[^>]*class\s*=\s*[""'][^""']*\b(?:achieveRow|achievementRow|achievement-row)\b[^""']*[""'])[^>]*>.*?(?=<(?:div|li|article)\b(?=[^>]*class\s*=\s*[""'][^""']*\b(?:achieveRow|achievementRow|achievement-row)\b[^""']*[""'])|</body>)",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                foreach (Match row in rows)
                {
                    string block = row.Value;
                    string apiName = ExtractAchievementApiName(block);
                    var targets = new List<AchievementItem>();

                    if (!string.IsNullOrWhiteSpace(apiName) && byId.TryGetValue(apiName, out var byApi))
                        targets.Add(byApi);

                    if (targets.Count == 0)
                    {
                        var titleMatch = Regex.Match(block, @"<h[1-6]\b[^>]*>(.*?)</h[1-6]>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                        if (titleMatch.Success)
                        {
                            string title = NormalizeHtmlText(titleMatch.Groups[1].Value);
                            string key = AchievementRarityService.NormalizeTitle(title);
                            if (!string.IsNullOrWhiteSpace(key) && byTitle.TryGetValue(key, out var titleTargets))
                                targets.AddRange(titleTargets);
                        }
                    }

                    if (targets.Count == 0 && byId.Count > 0)
                    {
                        foreach (var pair in byId)
                            if (Regex.IsMatch(block, $@"(?<![A-Za-z0-9_]){Regex.Escape(pair.Key)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase))
                                targets.Add(pair.Value);
                    }

                    if (targets.Count == 0) continue;
                    foreach (string imageUrl in ExtractSteamImageUrls(block, pageUrl, appId))
                        AddIconUrlForTargets(manifest, targets, imageUrl);
                }

                var missingItems = items.Where(item =>
                    !manifest.TryGetValue(item.Id, out var saved) ||
                    (string.IsNullOrWhiteSpace(saved.Open) && string.IsNullOrWhiteSpace(saved.Closed))).ToList();
                if (missingItems.Count > 0)
                {
                    var missingById = missingItems
                        .Where(i => !string.IsNullOrWhiteSpace(i.Id))
                        .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                    var missingByTitle = new Dictionary<string, List<AchievementItem>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var missingItem in missingItems)
                    {
                        string titleKey = AchievementRarityService.NormalizeTitle(missingItem.Name);
                        if (string.IsNullOrWhiteSpace(titleKey)) continue;
                        if (!missingByTitle.TryGetValue(titleKey, out var titleList))
                            missingByTitle[titleKey] = titleList = new List<AchievementItem>();
                        titleList.Add(missingItem);
                    }
                    ParseLooseAchievementImages(html, pageUrl, appId, missingById, missingByTitle, manifest);
                }

                if (manifest.Count >= items.Count && items.Count > 0) break;
            }
        }

        private static string NormalizeHtmlText(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string text = Regex.Replace(value, @"<[^>]+>", " ");
            text = WebUtility.HtmlDecode(text);
            return Regex.Replace(text, @"\s+", " ").Trim();
        }

        private static string ExtractAchievementApiName(string html)
        {
            var match = Regex.Match(
                html,
                @"\b(?:data-achievement|data-achievement-id|data-api-name|data-apiname|apiname)\s*=\s*[""']([^""']+)[""']",
                RegexOptions.IgnoreCase);
            return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : string.Empty;
        }

        private static IEnumerable<string> ExtractSteamImageUrls(string html, string pageUrl, uint appId)
        {
            var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tags = Regex.Matches(html, @"<(?:img|source)\b[^>]*>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            foreach (Match tag in tags)
            {
                var attributes = Regex.Matches(
                    tag.Value,
                    @"\b(?:src|data-src|data-original|data-lazy-src|data-image-url)\s*=\s*[""']([^""']+)[""']",
                    RegexOptions.IgnoreCase);
                foreach (Match attribute in attributes)
                {
                    string? url = ResolveIconUrl(attribute.Groups[1].Value, pageUrl);
                    if (IsSteamAchievementImage(url, appId)) urls.Add(url!);
                }

                var srcset = Regex.Match(tag.Value, @"\bsrcset\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                if (srcset.Success)
                {
                    string candidate = srcset.Groups[1].Value.Split(',').FirstOrDefault()?.Trim().Split(' ').FirstOrDefault() ?? string.Empty;
                    string? url = ResolveIconUrl(candidate, pageUrl);
                    if (IsSteamAchievementImage(url, appId)) urls.Add(url!);
                }
            }

            foreach (Match style in Regex.Matches(html, @"background-image\s*:\s*url\((['""']?)(?<url>[^)'"" ]+)\1\)", RegexOptions.IgnoreCase))
            {
                string? url = ResolveIconUrl(style.Groups["url"].Value.Trim(), pageUrl);
                if (IsSteamAchievementImage(url, appId)) urls.Add(url!);
            }

            return urls;
        }

        private static string? ResolveIconUrl(string rawUrl, string pageUrl)
        {
            string normalized = NormalizeIconUrl(rawUrl);
            if (string.IsNullOrWhiteSpace(normalized)) return null;
            if (Uri.TryCreate(normalized, UriKind.Absolute, out var absolute))
                return (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps) ? absolute.ToString() : null;
            if (Uri.TryCreate(pageUrl, UriKind.Absolute, out var baseUri) && Uri.TryCreate(baseUri, normalized, out var resolved))
                return resolved.ToString();
            return null;
        }

        private static bool IsSteamAchievementImage(string? url, uint appId)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            string host = uri.Host;
            bool steamHost = host.EndsWith("steampowered.com", StringComparison.OrdinalIgnoreCase) ||
                             host.EndsWith("steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
                             (host.StartsWith("steam", StringComparison.OrdinalIgnoreCase) &&
                              host.EndsWith(".akamaihd.net", StringComparison.OrdinalIgnoreCase));
            if (!steamHost) return false;
            string path = uri.AbsolutePath;
            return path.Contains($"/apps/{appId}/", StringComparison.OrdinalIgnoreCase) ||
                   path.Contains($"/images/apps/{appId}/", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddIconUrlForTargets(
            Dictionary<string, AchievementIconManifestEntry> manifest,
            IEnumerable<AchievementItem> targets,
            string imageUrl)
        {
            bool isLockedImage = imageUrl.Contains("_bw", StringComparison.OrdinalIgnoreCase) ||
                                 imageUrl.Contains("gray", StringComparison.OrdinalIgnoreCase) ||
                                 imageUrl.Contains("grey", StringComparison.OrdinalIgnoreCase) ||
                                 imageUrl.Contains("unachieved", StringComparison.OrdinalIgnoreCase);

            foreach (var item in targets)
            {
                if (string.IsNullOrWhiteSpace(item.Id)) continue;
                if (!manifest.TryGetValue(item.Id, out var entry))
                {
                    entry = new AchievementIconManifestEntry();
                    manifest[item.Id] = entry;
                }

                if (isLockedImage || !item.IsUnlocked) entry.Closed ??= imageUrl;
                else entry.Open ??= imageUrl;
            }
        }

        private static string ExtractImageLabel(string imageTag)
        {
            foreach (string attributeName in new[] { "alt", "title", "aria-label", "data-title" })
            {
                var match = Regex.Match(
                    imageTag,
                    $@"\b{Regex.Escape(attributeName)}\s*=\s*[""'](?<value>[^""']+)[""']",
                    RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string value = NormalizeHtmlText(match.Groups["value"].Value);
                    if (!string.IsNullOrWhiteSpace(value)) return value;
                }
            }
            return string.Empty;
        }

        private static void ParseLooseAchievementImages(
            string html,
            string pageUrl,
            uint appId,
            Dictionary<string, AchievementItem> byId,
            Dictionary<string, List<AchievementItem>> byTitle,
            Dictionary<string, AchievementIconManifestEntry> manifest)
        {
            foreach (Match image in Regex.Matches(html, @"<img\b[^>]*>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string? imageUrl = ExtractSteamImageUrls(image.Value, pageUrl, appId).FirstOrDefault();
                if (string.IsNullOrWhiteSpace(imageUrl)) continue;

                var targets = new List<AchievementItem>();

                string imageLabel = ExtractImageLabel(image.Value);
                string imageLabelKey = AchievementRarityService.NormalizeTitle(imageLabel);
                if (!string.IsNullOrWhiteSpace(imageLabelKey) && byTitle.TryGetValue(imageLabelKey, out var altTargets))
                    targets.AddRange(altTargets);

                int start = Math.Max(0, image.Index - 2600);
                int length = Math.Min(html.Length - start, 5200);
                string context = html.Substring(start, length);
                if (targets.Count == 0)
                {
                    string apiName = ExtractAchievementApiName(context);
                    if (!string.IsNullOrWhiteSpace(apiName) && byId.TryGetValue(apiName, out var itemById))
                        targets.Add(itemById);
                }

                if (targets.Count == 0)
                {
                    int imageOffsetInContext = image.Index - start;
                    var nearbyHeadings = Regex.Matches(
                            context,
                            @"<h[1-6]\b[^>]*>(.*?)</h[1-6]>",
                            RegexOptions.Singleline | RegexOptions.IgnoreCase)
                        .Cast<Match>()
                        .OrderBy(h => Math.Abs(h.Index - imageOffsetInContext));

                    foreach (Match titleMatch in nearbyHeadings)
                    {
                        string titleKey = AchievementRarityService.NormalizeTitle(NormalizeHtmlText(titleMatch.Groups[1].Value));
                        if (byTitle.TryGetValue(titleKey, out var titleTargets))
                        {
                            targets.AddRange(titleTargets);
                            break;
                        }
                    }
                }

                if (targets.Count > 0) AddIconUrlForTargets(manifest, targets, imageUrl);
            }
        }

        private async Task<Dictionary<string, AchievementIconManifestEntry>> EnsureManifestAsync(
            uint appId,
            List<AchievementItem> items,
            CancellationToken ct)
        {
            var gate = _manifestLocks.GetOrAdd(appId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                var manifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);

                void MergeInto(Dictionary<string, AchievementIconManifestEntry>? source)
                {
                    if (source == null) return;
                    foreach (var kv in source)
                    {
                        if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                        if (!manifest.TryGetValue(kv.Key, out var target))
                        {
                            target = new AchievementIconManifestEntry();
                            manifest[kv.Key] = target;
                        }
                        target.Closed ??= NormalizeIconUrl(kv.Value.Closed);
                        target.Open ??= NormalizeIconUrl(kv.Value.Open);
                    }
                }

                if (_manifestCache.TryGetValue(appId, out var memoryManifest)) MergeInto(memoryManifest);

                string manifestPath = GetManifestCachePath(appId);
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        string json = await File.ReadAllTextAsync(manifestPath, ct);
                        var diskManifest = JsonSerializer.Deserialize<Dictionary<string, AchievementIconManifestEntry>>(json);
                        MergeInto(diskManifest);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception ex) { LogCrash(new InvalidDataException($"Не удалось прочитать кэш иконок для игры {appId}.", ex)); }
                }

                bool HasMissingIcons() => items.Any(item =>
                    !string.IsNullOrWhiteSpace(item.Id) &&
                    (!manifest.TryGetValue(item.Id, out var entry) ||
                     (string.IsNullOrWhiteSpace(entry.Open) && string.IsNullOrWhiteSpace(entry.Closed))));

                if (HasMissingIcons())
                {
                    var xmlManifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);
                    var ruManifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);
                    var enManifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);

                    async Task LoadXmlManifestAsync()
                    {
                        try
                        {
                            string xml = await _iconHttpClient.GetStringAsync(
                                $"https://steamcommunity.com/stats/{appId}/achievements/?xml=1", ct);
                            var doc = XDocument.Parse(xml);
                            foreach (var node in doc.Descendants().Where(x =>
                                         string.Equals(x.Name.LocalName, "achievement", StringComparison.OrdinalIgnoreCase)))
                            {
                                string? apiName = node.Elements().FirstOrDefault(x =>
                                    string.Equals(x.Name.LocalName, "apiname", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                                if (string.IsNullOrWhiteSpace(apiName)) continue;

                                string? closed = node.Elements().FirstOrDefault(x =>
                                    string.Equals(x.Name.LocalName, "iconClosed", StringComparison.OrdinalIgnoreCase))?.Value;
                                string? open = node.Elements().FirstOrDefault(x =>
                                    string.Equals(x.Name.LocalName, "iconOpen", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(x.Name.LocalName, "iconOpened", StringComparison.OrdinalIgnoreCase))?.Value;

                                xmlManifest[apiName] = new AchievementIconManifestEntry
                                {
                                    Open = NormalizeIconUrl(closed),
                                    Closed = NormalizeIconUrl(open)
                                };
                            }
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                        catch (Exception ex) { LogCrash(new InvalidDataException($"Steam XML не вернул иконки для игры {appId}.", ex)); }
                    }

                    await Task.WhenAll(
                        LoadXmlManifestAsync(),
                        ParseHtmlIconsAsync(appId, "russian", items, ruManifest, ct),
                        ParseHtmlIconsAsync(appId, "english", items, enManifest, ct));

                    MergeInto(xmlManifest);
                    MergeInto(ruManifest);
                    MergeInto(enManifest);
                }

                if (manifest.Count > 0)
                {
                    _manifestCache[appId] = manifest;
                    try
                    {
                        Directory.CreateDirectory(IconsCacheDir);
                        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest), ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception ex) { LogCrash(new IOException($"Не удалось сохранить кэш иконок для игры {appId}.", ex)); }
                }

                return manifest;
            }
            finally { gate.Release(); }
        }

        private List<AchievementItem> GetVisibleAndNearbyItems(int bufferCount = 16)
        {
            if (_achievements.Count == 0) return new List<AchievementItem>();
            if (_achievementsScrollViewer == null) return _achievements.Take(bufferCount * 2).ToList();
            double itemHeight = 64.0;
            int firstIndex = Math.Max(0, (int)(_achievementsScrollViewer.VerticalOffset / itemHeight) - bufferCount);
            int lastIndex = Math.Min(_achievements.Count - 1, firstIndex + Math.Max(1, (int)(_achievementsScrollViewer.ViewportHeight / itemHeight)) + bufferCount * 2);
            var result = new List<AchievementItem>();
            for (int i = firstIndex; i <= lastIndex; i++) result.Add(_achievements[i]);
            return result;
        }

        private async Task PrioritizeVisibleIconsAsync(uint appId, CancellationToken ct)
        {
            try
            {
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                var visible = GetVisibleAndNearbyItems(12)
                    .Where(i => !string.IsNullOrWhiteSpace(i.Id) && i.Icon == null)
                    .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                if (visible.Count == 0) return;

                if (_session is { Alive: true } && _connectedAppId == appId)
                {
                    foreach (var chunk in visible.Chunk(8))
                    {
                        if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                        await Task.WhenAll(chunk.Select(item => TryLoadNativeSteamIconAsync(appId, item, ct)));
                    }
                }

                var missing = visible.Where(i => i.Icon == null).ToList();
                if (missing.Count == 0) return;
                var manifest = await EnsureManifestAsync(appId, missing, ct);
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                var downloadable = missing.Where(i => manifest.ContainsKey(i.Id)).ToList();
                if (downloadable.Count > 0)
                    await Task.WhenAll(downloadable.Select(item => LoadOrDownloadIconAsync(appId, item, manifest[item.Id], true, ct)));
            }
            catch (Exception ex) { if (!ct.IsCancellationRequested) LogCrash(ex); }
        }

        private async Task LoadAchievementIconsAsync(uint appId, List<AchievementItem> items, CancellationToken ct)
        {
            try
            {
                if (items.Count == 0) return;
                var diskHits = new List<(AchievementItem Item, BitmapSource Bmp)>();
                var toLoad = new List<AchievementItem>();

                await Task.Run(() =>
                {
                    foreach (var item in items)
                    {
                        if (ct.IsCancellationRequested) return;
                        if (string.IsNullOrWhiteSpace(item.Id)) continue;
                        var key = (appId, item.Id, item.IsUnlocked);
                        if (_iconCache.TryGetValue(key, out var c)) { diskHits.Add((item, c)); continue; }
                        string path = GetIconCachePath(appId, item.Id, item.IsUnlocked);
                        if (File.Exists(path))
                        {
                            try { var bmp = DecodeBitmap(File.ReadAllBytes(path)); if (bmp != null) { _iconCache[key] = bmp; diskHits.Add((item, bmp)); continue; } File.Delete(path); }
                            catch { }
                        }
                        toLoad.Add(item);
                    }
                }, ct);

                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                for (int i = 0; i < diskHits.Count; i++)
                {
                    if (i > 0 && i % 96 == 0) await Dispatcher.Yield(DispatcherPriority.Background);
                    if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                    var (item, bmp) = diskHits[i];
                    if (!ReferenceEquals(item.Icon, bmp)) item.Icon = bmp;
                }
                if (toLoad.Count == 0) return;

                if (_session is { Alive: true } && _connectedAppId == appId && _lastSelectedAppId == appId)
                {
                    var visibleIds = new HashSet<string>(GetVisibleAndNearbyItems(16)
                        .Where(i => !string.IsNullOrWhiteSpace(i.Id)).Select(i => i.Id), StringComparer.OrdinalIgnoreCase);
                    var nativeVisible = toLoad.Where(i => visibleIds.Contains(i.Id)).ToList();
                    foreach (var chunk in nativeVisible.Chunk(8))
                    {
                        if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                        await Task.WhenAll(chunk.Select(item => TryLoadNativeSteamIconAsync(appId, item, ct)));
                    }
                    toLoad = toLoad.Where(i => i.Icon == null).ToList();
                    if (toLoad.Count == 0) return;
                }

                var manifest = await EnsureManifestAsync(appId, toLoad, ct);
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

                var visibleIdsAfterManifest = new HashSet<string>(GetVisibleAndNearbyItems(16).Where(i => !string.IsNullOrWhiteSpace(i.Id)).Select(i => i.Id));
                var visibleItems = toLoad.Where(i => visibleIdsAfterManifest.Contains(i.Id) && manifest.ContainsKey(i.Id)).ToList();
                if (visibleItems.Count > 0) await Task.WhenAll(visibleItems.Select(item => LoadOrDownloadIconAsync(appId, item, manifest[item.Id], true, ct)));

                var remaining = toLoad.Where(i => i.Icon == null && manifest.ContainsKey(i.Id)).ToList();
                if (remaining.Count > 0)
                    _ = Task.Run(async () =>
                    {
                        foreach (var chunk in remaining.Chunk(16))
                        {
                            if (ct.IsCancellationRequested) break;
                            await Task.WhenAll(chunk.Select(item => LoadOrDownloadIconAsync(appId, item, manifest[item.Id], false, ct)));
                        }
                    }, ct);
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async Task<bool> TryLoadNativeSteamIconAsync(uint appId, AchievementItem item, CancellationToken ct)
        {
            if (ct.IsCancellationRequested || _session is not { Alive: true } session || _connectedAppId != appId ||
                _lastSelectedAppId != appId || string.IsNullOrWhiteSpace(item.Id) || item.Icon != null)
                return false;

            string flightKey = $"steam:{appId}:{item.Id}:{item.IsUnlocked}";
            if (!_inFlightIcons.TryAdd(flightKey, 0)) return false;
            try
            {
                var image = (await session.SendAsync(new(Icon: item.Id), ct)).Icon;
                if (image == null || ct.IsCancellationRequested || _lastSelectedAppId != appId || _session != session) return false;
                if (image.Data == null || image.Width == 0 || image.Height == 0) return false;

                int width = checked((int)image.Width);
                int height = checked((int)image.Height);
                int stride = checked(width * 4);
                int length = checked(stride * height);
                if (image.Data.Length < length) return false;

                byte[] bgra = new byte[length];
                for (int i = 0; i < length; i += 4)
                {
                    bgra[i] = image.Data[i + 2];
                    bgra[i + 1] = image.Data[i + 1];
                    bgra[i + 2] = image.Data[i];
                    bgra[i + 3] = image.Data[i + 3];
                }

                var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, stride);
                bitmap.Freeze();
                var cacheKey = (appId, item.Id, item.IsUnlocked);
                _iconCache[cacheKey] = bitmap;

                try
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = new MemoryStream();
                    encoder.Save(stream);
                    await File.WriteAllBytesAsync(GetIconCachePath(appId, item.Id, item.IsUnlocked), stream.ToArray(), ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
                catch (Exception ex) { LogCrash(new IOException($"Не удалось сохранить Steam-иконку {appId}/{item.Id}", ex)); }

                await Dispatcher.InvokeAsync(() =>
                {
                    if (_lastSelectedAppId == appId && _connectedAppId == appId)
                        item.Icon = bitmap;
                }, DispatcherPriority.Background);
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception ex)
            {
                LogCrash(new IOException($"Steam не вернул иконку достижения {appId}/{item.Id}", ex));
                return false;
            }
            finally { _inFlightIcons.TryRemove(flightKey, out _); }
        }

        private async Task LoadOrDownloadIconAsync(uint appId, AchievementItem item, AchievementIconManifestEntry entry, bool isHighPriority, CancellationToken ct)
        {
            if (ct.IsCancellationRequested || _lastSelectedAppId != appId || string.IsNullOrWhiteSpace(item.Id)) return;
            var candidateUrls = new List<string>();
            foreach (var raw in new[] { PickIconUrl(entry, item.IsUnlocked), PickIconUrl(entry, !item.IsUnlocked) })
                if (!string.IsNullOrWhiteSpace(raw))
                    foreach (var expanded in ExpandIconCdnCandidates(raw))
                        if (!candidateUrls.Contains(expanded, StringComparer.OrdinalIgnoreCase)) candidateUrls.Add(expanded);
            if (candidateUrls.Count == 0) return;

            string flightKey = $"{appId}:{item.Id}:{item.IsUnlocked}";
            if (!_inFlightIcons.TryAdd(flightKey, 0)) return;
            var sem = isHighPriority ? _visibleIconSemaphore : _bgIconSemaphore;
            await sem.WaitAsync(ct);
            try
            {
                var cacheKey = (appId, item.Id, item.IsUnlocked);
                if (_iconCache.TryGetValue(cacheKey, out var cached)) { await Dispatcher.InvokeAsync(() => { if (_lastSelectedAppId == appId) item.Icon = cached; }); return; }

                byte[]? bytes = null; BitmapSource? bmp = null;
                foreach (string url in candidateUrls)
                {
                    try
                    {
                        bytes = await _iconHttpClient.GetByteArrayAsync(url, ct);
                        bmp = DecodeBitmap(bytes);
                        if (bmp != null) break;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                    catch (Exception ex)
                    {
                        LogCrash(new IOException($"Не удалось скачать иконку достижения {appId}/{item.Id}: {url}", ex));
                    }
                }
                if (bmp == null || bytes == null)
                {
                    LogCrash(new InvalidDataException($"Steam не предоставил изображение для достижения {appId}/{item.Id}. Проверены URL: {string.Join(" | ", candidateUrls)}"));
                    return;
                }
                _iconCache[cacheKey] = bmp;
                _ = Task.Run(async () => { try { await File.WriteAllBytesAsync(GetIconCachePath(appId, item.Id, item.IsUnlocked), bytes); } catch { } });
                await Dispatcher.InvokeAsync(() => { if (_lastSelectedAppId == appId) item.Icon = bmp; });
            }
            catch { }
            finally { sem.Release(); _inFlightIcons.TryRemove(flightKey, out _); }
        }

        private static BitmapSource? DecodeBitmap(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 32) return null;
            if (bytes[0] == (byte)'<')
            {
                string head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256));
                if (head.Contains("html", StringComparison.OrdinalIgnoreCase) || head.Contains("!doctype", StringComparison.OrdinalIgnoreCase)) return null;
            }
            try
            {
                using var ms = new MemoryStream(bytes);
                var bitmap = new BitmapImage();
                bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 320; bitmap.StreamSource = ms; bitmap.EndInit(); bitmap.Freeze();
                return bitmap;
            }
            catch { return null; }
        }

        private static double ComputeInterestHorizontalBias(BitmapSource bitmap)
        {
            try
            {
                var scaled = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                var thumb = new TransformedBitmap(scaled, new ScaleTransform(64.0 / Math.Max(1, scaled.PixelWidth), 32.0 / Math.Max(1, scaled.PixelHeight)));
                int w = thumb.PixelWidth, h = thumb.PixelHeight, stride = w * 4;
                byte[] pixels = new byte[h * stride]; thumb.CopyPixels(pixels, stride, 0);
                double sumX = 0, sumWeight = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                        int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                        double weight = (max == 0 ? 0 : (max - min) / (double)max) * 1.4 + (0.299 * r + 0.587 * g + 0.114 * b) / 255.0 * 0.6;
                        if (weight > 0.25) { sumX += ((x / (double)Math.Max(1, w - 1)) * 2.0 - 1.0) * weight; sumWeight += weight; }
                    }
                return sumWeight <= 0.001 ? 0 : Math.Clamp(sumX / sumWeight, -1.0, 1.0);
            }
            catch { return 0; }
        }

        private void BtnUnlockAll_Click(object sender, RoutedEventArgs e)
        {
            if (_achievements.Count == 0)
            {
                ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Load game achievements first.") : "Сначала загрузите достижения игры."), isError: true);
                return;
            }

            _isSyncingAchievements = true;
            try
            {
                foreach (var item in _achievements) item.IsUnlocked = true;
            }
            finally { _isSyncingAchievements = false; }

            RebuildDisplayedAchievements();
            _ = LoadAchievementIconsAsync(_lastSelectedAppId, _achievements.ToList(), _iconCts?.Token ?? CancellationToken.None);
            if (IsSteamConnectedToCurrentGame())
                ScheduleAutoSave(_lastSelectedAppId);
        }

        private async void BtnLockAll_Click(object sender, RoutedEventArgs e)
        {
            var currentGame = _currentGame;
            if (currentGame == null || !IsSteamConnectedToCurrentGame())
            {
                MessageBox.Show((UiLanguage.UseCatalog ? UiLanguage.Text("Click Connect to connect to the selected game first.") : "Сначала подключитесь к выбранной игре через кнопку «Подключиться»."));
                return;
            }

            uint expectedAppId = currentGame.AppId;
            if (_settings.ConfirmBulkActions && MessageBox.Show((UiLanguage.UseCatalog ? UiLanguage.Format($"Reset all achievements for {currentGame.Name}?") : $"Сбросить все достижения для «{currentGame.Name}»?"), (UiLanguage.UseCatalog ? UiLanguage.Text("Confirm") : "Подтверждение"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _autoSaveTimer?.Stop();
            await SaveChangesAsync(expectedAppId, reset: true, notify: true);
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var currentGame = _currentGame;
            if (currentGame == null || !IsSteamConnectedToCurrentGame())
            {
                MessageBox.Show((UiLanguage.UseCatalog ? UiLanguage.Text("Click Connect to connect to the selected game first.") : "Сначала подключитесь к выбранной игре через кнопку «Подключиться»."));
                return;
            }

            uint expectedAppId = currentGame.AppId;
            _autoSaveTimer?.Stop();
            await SaveChangesAsync(expectedAppId, notify: true);
        }

        private void AchievementIcon_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (sender is not FrameworkElement fe || fe.DataContext is not AchievementItem item)
                return;

            OpenAchievementDetails(item);
        }

        private void OpenAchievementDetails(AchievementItem item)
        {
            _achDetailCts?.Cancel();
            _achDetailCts?.Dispose();
            _achDetailCts = new CancellationTokenSource();
            var ct = _achDetailCts.Token;

            _selectedDetailAchievement = item;

            if (AchDetailIcon != null)
                AchDetailIcon.Source = item.Icon;
            if (AchDetailIconBorder != null)
                AchDetailIconBorder.BorderBrush = item.RarityBorderBrush;

            if (AchDetailTitle != null)
                AchDetailTitle.Text = string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name;

            bool needsDescription = string.IsNullOrWhiteSpace(item.Description) ||
                                    string.Equals(item.Name, item.Id, StringComparison.OrdinalIgnoreCase);

            if (AchDetailDescription != null)
            {
                AchDetailDescription.Text = !string.IsNullOrWhiteSpace(item.Description)
                    ? item.Description
                    : (UiLanguage.UseCatalog ? UiLanguage.Text("Looking up description on Steam Community…") : "Ищу описание в Steam Community...");
            }

            if (AchDetailStatusText != null)
                AchDetailStatusText.Text = item.IsUnlocked ? (UiLanguage.UseCatalog ? UiLanguage.Text("Unlocked") : "Открыто") : (UiLanguage.UseCatalog ? UiLanguage.Text("Locked") : "Закрыто");

            if (AchDetailStatusBadge != null && AchDetailStatusText != null)
            {
                if (item.IsUnlocked)
                {
                    AchDetailStatusBadge.Background = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#16301E"));
                    AchDetailStatusBadge.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#2EA043"));
                    AchDetailStatusText.Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#7EE787"));
                }
                else
                {
                    AchDetailStatusBadge.Background = (Brush)FindResource("BgElevated");
                    AchDetailStatusBadge.BorderBrush = (Brush)FindResource("BorderSubtle");
                    AchDetailStatusText.Foreground = (Brush)FindResource("TextSecondary");
                }
            }

            if (AchDetailRarityText != null)
                AchDetailRarityText.Text = item.RarityText;
            if (AchDetailRarityBadge != null)
            {
                AchDetailRarityBadge.Background = item.RarityBgBrush;
                AchDetailRarityBadge.BorderBrush = item.RarityBorderBrush;
            }
            if (AchDetailRarityText != null)
                AchDetailRarityText.Foreground = item.RarityTextBrush;

            if (AchDetailMeta != null)
            {
                var metaParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(item.Id)) metaParts.Add($"API: {item.Id}");
                if (!string.IsNullOrWhiteSpace(item.UnlockTimeText)) metaParts.Add(item.UnlockTimeText);
                AchDetailMeta.Text = string.Join("  •  ", metaParts);
                AchDetailMeta.Visibility = metaParts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            uint appId = GetSelectedGameAppId();
            string gameName = _currentGame?.Name ?? SelectedGameTitle?.Text ?? string.Empty;
            AchDetailVideosList.ItemsSource = null;
            BtnAchGuideSteam.Tag = null;
            BtnAchGuideSteam.Content = (UiLanguage.UseCatalog ? UiLanguage.Text("Open Steam guide") : "Открыть гайд Steam");
            BtnAchGuideSteam.IsEnabled = false;
            SteamGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Finding a guide for this achievement…") : "Ищу инструкцию по этому достижению…");
            SteamGuideExcerpt.Text = "";
            VideoGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Finding videos for this achievement…") : "Ищу видео по этому достижению…");
            AchievementDetailOverlay.Visibility = Visibility.Visible;
            bool videos = _settings.GuideSource == "auto";
            GuideVideoCard.Visibility = videos ? Visibility.Visible : Visibility.Collapsed;
            SteamGuidePanel.Visibility = GoogleGuides ? Visibility.Collapsed : Visibility.Visible;
            BtnAchGuideGoogle.Visibility = _settings.GuideSource == "steam" ? Visibility.Collapsed : Visibility.Visible;
            BtnAchGuideSteam.Visibility = GoogleGuides ? Visibility.Collapsed : Visibility.Visible;
            if (GoogleGuides)
            {
                if (AchDetailDescription != null && string.IsNullOrWhiteSpace(item.Description))
                    AchDetailDescription.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Search Google for the requirements to unlock this achievement.") : "Откройте Google, чтобы найти условия получения достижения.");
                return;
            }
            _ = LoadGuidesAsync(appId, gameName, item, needsDescription, videos, ct);
        }

        private readonly AchievementGuides _guides = new(_iconHttpClient);

        private async Task LoadGuidesAsync(uint appId, string game, AchievementItem item, bool needsDescription, bool videos, CancellationToken ct)
        {
            bool Current() => !ct.IsCancellationRequested && !_closing && _selectedDetailAchievement == item &&
                GetSelectedGameAppId() == appId && AchievementDetailOverlay.Visibility == Visibility.Visible;
            try
            {
                if (appId == 0 || string.IsNullOrWhiteSpace(game))
                {
                    SteamGuideStatus.Text = VideoGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Select a game first.") : "Сначала выберите игру.");
                    return;
                }
                var english = await Task.Run(() => _guides.English(appId, item.Id, ct), ct);
                if (!Current()) return;
                if (needsDescription)
                {
                    string? foundName = english.Name, foundDesc = english.Description;
                    if (string.IsNullOrWhiteSpace(foundName) && string.IsNullOrWhiteSpace(foundDesc))
                    {
                        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        limit.CancelAfter(TimeSpan.FromSeconds(4));
                        (foundName, foundDesc) = await FetchAchievementInfoFromSteamAsync(appId, item.Id, item.Name, limit.Token);
                        if (!Current()) return;
                    }
                    if (!string.IsNullOrWhiteSpace(foundName) && (string.IsNullOrWhiteSpace(item.Name) || item.Name == item.Id))
                        AchDetailTitle.Text = item.Name = foundName;
                    if (string.IsNullOrWhiteSpace(item.Description))
                    {
                        if (!string.IsNullOrWhiteSpace(foundDesc)) item.Description = foundDesc;
                        AchDetailDescription.Text = string.IsNullOrWhiteSpace(item.Description) ? (UiLanguage.UseCatalog ? UiLanguage.Text("Steam has no description for this achievement.") : "В Steam нет описания достижения.") : item.Description;
                    }
                }
                var names = new[] { item.Name, english.Name }.Where(n => !string.IsNullOrWhiteSpace(n) && n != item.Id)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (names.Length == 0 && !string.IsNullOrWhiteSpace(item.Name) && !item.Name.Contains('_')) names = [item.Name];
                if (names.Length == 0)
                {
                    SteamGuideStatus.Text = VideoGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Could not determine the achievement name.") : "Не удалось определить название достижения.");
                    return;
                }
                var target = new GuideTarget(appId, game, names);
                if (videos) await Task.WhenAll(ShowSteamAsync(target), ShowVideosAsync(target));
                else await ShowSteamAsync(target);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (Current()) SteamGuideStatus.Text = VideoGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Could not load guides. Try again.") : "Не удалось загрузить гайды. Повторите поиск.");
            }

            async Task ShowSteamAsync(GuideTarget target)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(20));
                try
                {
                    var hit = await Task.Run(() => _guides.Steam(target, limit.Token), limit.Token);
                    if (!Current()) return;
                    if (hit == null)
                    {
                        SteamGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No matching guide or section found.") : "Не нашёл отдельного гайда или раздела по этой цели.");
                        return;
                    }
                    SteamGuideStatus.Text = hit.Title;
                    SteamGuideExcerpt.Text = (hit.Section.Length == 0 ? "" : (UiLanguage.UseCatalog ? UiLanguage.Text("Section «") : "Раздел «") + hit.Section + "»\n") + hit.Excerpt;
                    BtnAchGuideSteam.Tag = hit.Url;
                    BtnAchGuideSteam.IsEnabled = true;
                    BtnAchGuideSteam.Content = hit.Section.Length == 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("Open Steam guide") : "Открыть гайд Steam") : (UiLanguage.UseCatalog ? UiLanguage.Text("Open section in Steam") : "К разделу в Steam");
                }
                catch (Exception ex)
                {
                    if (!Current()) return;
                    if (ex is not OperationCanceledException and not HttpRequestException) LogCrash(ex);
                    SteamGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Steam did not respond. Try again later.") : "Steam не ответил. Попробуйте ещё раз позже.");
                }
            }

            async Task ShowVideosAsync(GuideTarget target)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(18));
                try
                {
                    var clips = await Task.Run(() => _guides.Videos(target, limit.Token), limit.Token);
                    if (!Current()) return;
                    var links = clips.Select(c => new AchievementVideoLink {
                        Title = c.Title, Subtitle = string.IsNullOrWhiteSpace(c.Channel) ? "YouTube" : c.Channel,
                        Url = "https://www.youtube.com/watch?v=" + c.Id
                    }).ToList();
                    VideoGuideStatus.Text = links.Count == 0 ? (UiLanguage.UseCatalog ? UiLanguage.Text("No videos match both this game and achievement.") : "Видео с названием этой игры и достижения не найдены.") :
                        (UiLanguage.UseCatalog ? UiLanguage.Format($"Achievement videos  ·  {links.Count} of 3") : $"Видео по достижению  ·  {links.Count} из 3");
                    AchDetailVideosList.ItemsSource = links;
                    await Task.WhenAll(clips.Select(async (clip, index) =>
                    {
                        try
                        {
                            var bytes = await _iconHttpClient.GetByteArrayAsync($"https://i.ytimg.com/vi/{clip.Id}/mqdefault.jpg", limit.Token);
                            if (Current()) links[index].Thumbnail = DecodeBitmap(bytes);
                        }
                        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { }
                    }));
                }
                catch (Exception ex)
                {
                    if (!Current()) return;
                    if (ex is not OperationCanceledException and not HttpRequestException) LogCrash(ex);
                    VideoGuideStatus.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("YouTube did not respond. Try again later.") : "YouTube не ответил. Попробуйте ещё раз позже.");
                }
            }
        }

        private static async Task<(string? Name, string? Description)> FetchAchievementInfoFromSteamAsync(
            uint appId,
            string achId,
            string currentName,
            CancellationToken ct)
        {
            string? bestName = null;
            string? bestDesc = null;

            try
            {
                string xml = await _iconHttpClient.GetStringAsync(
                    $"https://steamcommunity.com/stats/{appId}/achievements/?xml=1", ct);
                var doc = XDocument.Parse(xml);
                foreach (var node in doc.Descendants().Where(x =>
                             string.Equals(x.Name.LocalName, "achievement", StringComparison.OrdinalIgnoreCase)))
                {
                    string? apiName = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "apiname", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                    if (!string.Equals(apiName, achId, StringComparison.OrdinalIgnoreCase)) continue;

                    bestName = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "name", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                    bestDesc = node.Elements().FirstOrDefault(x =>
                        string.Equals(x.Name.LocalName, "description", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                    break;
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(bestDesc) || string.IsNullOrWhiteSpace(bestName))
            {
                string targetTitle = !string.IsNullOrWhiteSpace(bestName) ? bestName : currentName;
                string normTarget = AchievementRarityService.NormalizeTitle(targetTitle);

                foreach (string lang in new[] { "russian", "english" })
                {
                    try
                    {
                        string html = await _iconHttpClient.GetStringAsync(
                            $"https://steamcommunity.com/stats/{appId}/achievements/?l={lang}", ct);
                        var rows = Regex.Matches(
                            html,
                            @"<div\s+class=""achieveTxt""[^>]*>(.*?)</div>",
                            RegexOptions.Singleline | RegexOptions.IgnoreCase);

                        foreach (Match row in rows)
                        {
                            string block = row.Groups[1].Value;
                            var h3 = Regex.Match(block, @"<h3[^>]*>(.*?)</h3>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                            var h5 = Regex.Match(block, @"<h5[^>]*>(.*?)</h5>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                            if (!h3.Success) continue;

                            string name = NormalizeHtmlText(h3.Groups[1].Value);
                            string desc = h5.Success ? NormalizeHtmlText(h5.Groups[1].Value) : string.Empty;

                            string normName = AchievementRarityService.NormalizeTitle(name);
                            if ((!string.IsNullOrWhiteSpace(normTarget) && normName == normTarget) ||
                                name.Equals(achId, StringComparison.OrdinalIgnoreCase))
                            {
                                bestName ??= name;
                                if (!string.IsNullOrWhiteSpace(desc)) bestDesc = desc;
                                return (bestName, bestDesc);
                            }
                        }
                    }
                    catch { }
                }
            }

            return (bestName, bestDesc);
        }

        private void BtnCloseAchDetail_Click(object sender, RoutedEventArgs e)
        {
            _achDetailCts?.Cancel();
            if (AchievementDetailOverlay != null)
                AchievementDetailOverlay.Visibility = Visibility.Collapsed;
            _selectedDetailAchievement = null;
        }

        private void AchievementDetailOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _achDetailCts?.Cancel();
            if (AchievementDetailOverlay != null)
                AchievementDetailOverlay.Visibility = Visibility.Collapsed;
            _selectedDetailAchievement = null;
        }

        private void AchievementDetailCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
            e.Handled = true;

        private void BtnAchGuideSteam_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedDetailAchievement == null || BtnAchGuideSteam.Tag is not string url) return;
            OpenSteamOrWebUrl(_settings.OpenLinksInSteam ? $"steam://openurl/{url}" : url);
        }

        private void RetryGuides_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedDetailAchievement is { } item) OpenAchievementDetails(item);
        }

        private void BtnAchGuideGoogle_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.GuideSource == "steam" || _selectedDetailAchievement is not { } item) return;
            SearchGoogle(_currentGame?.Name, string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name);
        }

        private void BtnOpenAchVideo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string url && !string.IsNullOrWhiteSpace(url))
                OpenSteamOrWebUrl(url);
        }

        private bool _preparingUpdate;

        protected override void OnClosed(EventArgs e)
        {
            _closing = true;
            _steamWatch.Stop();
            StopIntro();
            // Last resort for a blocked native call during shutdown. Only exit this process.
            var exitGuard = new Thread(() =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(12));
                Environment.Exit(1);
            }) { IsBackground = true, Name = "Launcher exit guard" };
            exitGuard.Start();

            static void Cleanup(Action action)
            {
                try { action(); } catch (Exception ex) { LogCrash(ex); }
            }

            var session = _session;
            _session = null;
            if (session != null) session.Exited -= SessionExited;
            var shutdown = SteamSession.CloseAllAsync();
            Cleanup(SaveSettings);
            foreach (var timer in new[] { _presenceTimer, _hintTimer, _gameProcessMonitorTimer, _autoSaveTimer,
                         _toastTimer, _seasonTimer })
                if (timer != null) Cleanup(timer.Stop);
            _seasonStopwatch.Stop();
            foreach (var source in new[] { _startupCts, _routeVideoCts, _translationCts, _videoLoadCts, _connectCts, _achDetailCts,
                         _gameTypeScanCts, _iconCts, _detailsCts, _updateCts })
            {
                if (source == null) continue;
                Cleanup(source.Cancel);
                Cleanup(source.Dispose);
            }
            _updateCts = null;
            Cleanup(() => _routeView?.Dispose());
            Cleanup(CloseSite);
            Cleanup(() => _youtubeView?.Dispose());
            Cleanup(() => ReleaseVideoWebView?.Dispose());
            Cleanup(() => DiscussionsWebView?.Dispose());
            Cleanup(() => shutdown.GetAwaiter().GetResult());
            base.OnClosed(e);
        }
    
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (LaunchIntro.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                e.Handled = true;
                StopIntro();
                return;
            }
            if (InterfaceLanguage.IsDropDownOpen) return;
            if (e.IsRepeat || Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true } ||
                Keyboard.FocusedElement is ComboBoxItem) return;
            if (e.Key == Key.Escape)
            {
                if (AchievementDetailOverlay.IsVisible) BtnCloseAchDetail_Click(sender,e);
                else if (UpdateOverlay.IsVisible && !_isDownloadingUpdate) BtnCloseUpdateModal_Click(sender,e);
                else if (RouteVideoOverlay.IsVisible) CloseRouteVideo_Click(sender,e);
                else if (RouteOverlay.IsVisible) CloseRoute_Click(sender,e);
                else if (SettingsOverlay.IsVisible && !UpdateOverlay.IsVisible) BtnCloseSettings_Click(sender,e);
                else if (AchSearchBox.IsKeyboardFocusWithin) AchSearchBox.Clear();
                else if (SearchBox.IsKeyboardFocusWithin) SearchBox.Clear();
                else return;
                e.Handled = true;
                return;
            }
            if (RouteOverlay.IsVisible || SettingsOverlay.IsVisible || UpdateOverlay.IsVisible || AchievementDetailOverlay.IsVisible) return;
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.OemComma)
            {
                BtnSettings_Click(sender,e);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                if (!_isSidebarOpen) BtnToggleSidebar_Click(sender,e);
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Tab || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None ||
                Keyboard.FocusedElement is TextBoxBase or PasswordBox ||
                !_settings.TabSidebar) return;

            BtnToggleSidebar_Click(sender, e);
            e.Handled = true;
        }
    }
}
