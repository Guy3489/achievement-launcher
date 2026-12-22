using AchievementLauncher.Services;
using Microsoft.Web.WebView2.Core;
using Steamworks;
using Steamworks.Data;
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
            ? $"Получено {UnlockTime.Value:dd.MM.yyyy}"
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

        public Achievement RawAchievement { get; set; }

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

            bool show = requiresLaunchToView && _achievements.Count == 0 && !IsSteamConnectedToCurrentGame();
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

        private string GetCurrentPinUserKey()
        {
            try
            {
                if (SteamClient.IsValid && SteamClient.SteamId.Value != 0)
                    return SteamClient.SteamId.Value.ToString();
            }
            catch (Exception ex)
            {
                LogCrash(ex);
            }

            return "guest";
        }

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
            public string? Name { get; set; }
            public string? Developer { get; set; }
            public string? ReleaseDate { get; set; }
            public string? ShortDescription { get; set; }
            public string? HeaderImageUrl { get; set; }
            public string? StoreType { get; set; }
        }

        private sealed class AppSettings
        {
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
            public bool AutoConnectSteamOnSelect { get; set; } = false;
            public uint LastOpenedAppId { get; set; } = 0;
        }

        private sealed class SeasonParticle
        {
            public FrameworkElement Visual { get; init; } = null!;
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

        private static readonly string[] _searchPlaceholders =
        {
            "Вбейте, чтобы найти...",
            "Название игры или AppID...",
            "Какую игру выбиваем сегодня?",
            "Поиск по библиотеке...",
            "Например: Portal 2 или 620..."
        };

        private static readonly ThemePalette DarkPalette = new(
            "#121417", "#181B20", "#1F2329", "#282D35", "#252C36", "#1C2026", "#1B2536", "#202D42", "#0F1115", "#99000000",
            "#262B33", "#323B48", "#F0F2F5", "#8E96A4", "#B5BCC7", "#3B82F6", "#2EA043", "#B62324",
            "#323842", "#4A5260", "#636D7E", "Тёмная", "none");

        private static readonly ThemePalette LightPalette = new(
            "#F3F5F8", "#FFFFFF", "#EAEFF5", "#DFE6EE", "#D5DFEC", "#F8FAFC", "#E6F0FF", "#D6E6FF", "#E2E8F0", "#660F172A",
            "#CBD5E1", "#94A3B8", "#0F172A", "#475569", "#334155", "#2563EB", "#16A34A", "#DC2626",
            "#94A3B8", "#64748B", "#475569", "Светлая", "none");

        private static readonly ThemePalette SpringPalette = new(
            "#111916", "#16211D", "#1E2D27", "#273A32", "#23362E", "#192621", "#172C33", "#1D3740", "#0D1411", "#9909120F",
            "#263830", "#354F44", "#ECFDF5", "#8FB3A3", "#BCE0D0", "#34D399", "#22C55E", "#D9534F",
            "#354F44", "#4D7061", "#68917F", "Весна", "spring");

        private static readonly ThemePalette SummerPalette = new(
            "#10171D", "#15202A", "#1C2C39", "#253A4B", "#213647", "#182632", "#142B3E", "#19364E", "#0B1218", "#9909121A",
            "#253848", "#345066", "#F0F9FF", "#8EB2C9", "#BAE0F5", "#0EA5E9", "#10B981", "#E11D48",
            "#345066", "#4B718F", "#6691B3", "Лето", "summer");

        private static readonly ThemePalette AutumnPalette = new(
            "#191411", "#221B17", "#2D231D", "#3B2D25", "#362921", "#261E19", "#1E2633", "#243042", "#130F0C", "#99120D0A",
            "#3A2D24", "#544134", "#FDF6EE", "#B89D8A", "#DEC8B8", "#EA580C", "#65A30D", "#C2410C",
            "#544134", "#735947", "#91725B", "Осень", "autumn");

        private static readonly ThemePalette WinterPalette = new(
            "#0F151E", "#141D29", "#1B2737", "#243449", "#203044", "#172230", "#172A40", "#1D3550", "#0A1018", "#99080E17",
            "#233347", "#334A66", "#F1F7FF", "#8FA8C4", "#C3D7EC", "#60A5FA", "#2DD4BF", "#E11D48",
            "#334A66", "#4A6A91", "#658BB8", "Зима", "winter");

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
        private readonly SmartPreloader _preloader = new();
        private readonly GitHubUpdateService _updateService = new();
        private readonly AchievementRarityService _rarityService = new(RarityCacheDir);
        private readonly List<SeasonParticle> _seasonParticles = new();
        private readonly Stopwatch _seasonStopwatch = new();

        private List<SteamGame> _allGames = new();
        private readonly List<AchievementItem> _achievements = new();
        private readonly ObservableCollection<AchievementItem> _displayedAchievements = new();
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
        private bool _showOnlyInstalled = true;
        private bool _showOnlyShared;
        private bool _showOnlyDemos;
        private CancellationTokenSource? _gameTypeScanCts;
        private bool _isSidebarOpen = true;
        private bool _isGamesLoaded;
        private bool _isLoadingSettings;
        private bool _restoredLastGame;
        private bool _isSyncingAchievements;
        private bool _isDownloadingUpdate;
        private dynamic? _pendingUpdateInfo;
        private bool _currentGameHasLicense = true;
        private int _lastPlaceholderIndex = -1;
        private double _lastSeasonSeconds;
        private string _activeEffectKind = "none";
        private CancellationTokenSource? _iconCts;
        private CancellationTokenSource? _detailsCts;
        private CancellationTokenSource? _updateCts;
        private CancellationTokenSource? _licenseScanCts;
        private CancellationTokenSource? _connectCts;
        private CancellationTokenSource? _videoLoadCts;
        private ScrollViewer? _achievementsScrollViewer;
        private DispatcherTimer? _sidebarTimer;
        private DispatcherTimer? _gameProcessMonitorTimer;

        private uint _monitoredGameAppId;
        private string? _monitoredGameInstallDirectory;
        private bool _gameProcessWasSeen;
        private bool _isCheckingGameProcesses;
        private DispatcherTimer? _toastTimer;
        private DispatcherTimer? _placeholderTimer;
        private DispatcherTimer? _seasonTimer;
        private DispatcherTimer? _autoSaveTimer;
        private DispatcherTimer? _steamCallbackTimer;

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
            InitializeComponent();
        SidebarTabController.ApplyState(SidebarPanel, SidebarColumn, _tabSettings);
            DataContext = this;
            Directory.CreateDirectory(IconsCacheDir);
            Directory.CreateDirectory(RarityCacheDir);
            Directory.CreateDirectory(DetailsCacheDir);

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

            StartSearchPlaceholderRotation();
            LoadSettings();
            _settings.AutoConnectSteamOnSelect = false;
            UpdateConnectionButtonsState();
            _ = Dispatcher.BeginInvoke(new Action(LoadGames), DispatcherPriority.Background);
        }

        private ContextMenu? _hookedActionsMenu;
        private long _actionsMenuClosedTick;

        private void BtnActionsMenu_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not Button btn || btn.ContextMenu == null) return;

                var menu = btn.ContextMenu;
                if (!ReferenceEquals(_hookedActionsMenu, menu))
                {
                    _hookedActionsMenu = menu;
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
                ShowToast($"Не удалось открыть меню действий: {ex.Message}", isError: true);
            }
        }

        private const int GwlStyle = -16;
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
            int newStyle = allow ? (style | WsMaximizeBox) : (style & ~WsMaximizeBox);
            if (newStyle != style)
            {
                SetWindowLong(hwnd, GwlStyle, newStyle);
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoZOrder | SwpFrameChanged);
            }
        }

        private bool _isFiltersHovered;
        private double _filtersTargetOffset;
        private double _filtersBounceOffset;
        private double _leftArrowTargetOpacity = -1;
        private double _rightArrowTargetOpacity = -1;
        private bool _isFiltersAnimRunning;
        private double _filtersLastFrameSec;
        private readonly System.Diagnostics.Stopwatch _filtersAnimWatch = new();

        private void FiltersCarouselHost_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _isFiltersHovered = true;
            UpdateFilterFadeAndArrows();
        }

        private void FiltersCarouselHost_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _isFiltersHovered = false;
            UpdateFilterFadeAndArrows();
        }

        private void FiltersScrollViewer_ScrollChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
        {
            if (!_isFiltersAnimRunning && sender is System.Windows.Controls.ScrollViewer sv)
                _filtersTargetOffset = sv.HorizontalOffset;

            UpdateFilterFadeAndArrows();
        }

        private void FiltersStripPanel_ButtonClick(object sender, RoutedEventArgs e)
        {
            if (FiltersScrollViewer == null || FiltersStripPanel == null || FiltersScrollViewer.ScrollableWidth <= 0.5)
                return;

            if (e.Source is not FrameworkElement btn || btn.Parent != FiltersStripPanel)
                return;

            double left = btn.TranslatePoint(new System.Windows.Point(0, 0), FiltersStripPanel).X;
            double right = left + btn.ActualWidth;
            double viewLeft = _filtersTargetOffset;
            double viewRight = viewLeft + FiltersScrollViewer.ViewportWidth;
            const double safePad = 28.0;

            if (left < viewLeft + safePad)
                AnimateFiltersScrollTo(left - safePad);
            else if (right > viewRight - safePad)
                AnimateFiltersScrollTo(right - FiltersScrollViewer.ViewportWidth + safePad);
        }

        private void UpdateFilterFadeAndArrows()
        {
            if (FiltersScrollViewer == null || BtnFilterScrollLeft == null || BtnFilterScrollRight == null)
                return;

            double max = FiltersScrollViewer.ScrollableWidth;
            double offset = FiltersScrollViewer.HorizontalOffset;
            bool canScroll = max > 0.5;
            bool showLeft = canScroll && offset > 1.0;
            bool showRight = canScroll && offset < max - 1.0;

            if (FiltersScrollViewer.OpacityMask is not System.Windows.Media.LinearGradientBrush mask ||
                mask.IsFrozen || mask.GradientStops.Count < 4)
            {
                mask = new System.Windows.Media.LinearGradientBrush
                {
                    StartPoint = new System.Windows.Point(0, 0),
                    EndPoint = new System.Windows.Point(1, 0)
                };
                mask.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 0.0));
                mask.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 0.13));
                mask.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 0.87));
                mask.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 1.0));
                FiltersScrollViewer.OpacityMask = mask;
            }

            double vw = Math.Max(1.0, FiltersScrollViewer.ViewportWidth);
            double fadeFrac = Math.Clamp(30.0 / vw, 0.08, 0.22);
            double leftFade = canScroll ? Math.Clamp(offset / 24.0, 0.0, 1.0) : 0.0;
            double rightFade = canScroll ? Math.Clamp((max - offset) / 24.0, 0.0, 1.0) : 0.0;

            mask.GradientStops[0].Color = System.Windows.Media.Color.FromArgb((byte)Math.Round((1.0 - leftFade) * 255.0), 0, 0, 0);
            mask.GradientStops[1].Offset = fadeFrac;
            mask.GradientStops[2].Offset = 1.0 - fadeFrac;
            mask.GradientStops[3].Color = System.Windows.Media.Color.FromArgb((byte)Math.Round((1.0 - rightFade) * 255.0), 0, 0, 0);

            double visibleOpacity = _isFiltersHovered ? 0.96 : 0.62;
            AnimateArrowOpacity(BtnFilterScrollLeft, ref _leftArrowTargetOpacity, showLeft ? visibleOpacity : 0.0);
            AnimateArrowOpacity(BtnFilterScrollRight, ref _rightArrowTargetOpacity, showRight ? visibleOpacity : 0.0);
        }

        private void AnimateArrowOpacity(System.Windows.Controls.Button btn, ref double lastTarget, double target)
        {
            btn.IsHitTestVisible = target > 0.05;
            if (Math.Abs(lastTarget - target) < 0.001)
                return;

            lastTarget = target;

            if (ChkReducedMotion?.IsChecked == true)
            {
                btn.BeginAnimation(UIElement.OpacityProperty, null);
                btn.Opacity = target;
                return;
            }

            var anim = new System.Windows.Media.Animation.DoubleAnimation
            {
                To = target,
                Duration = TimeSpan.FromMilliseconds(target > btn.Opacity ? 180 : 140),
                EasingFunction = new System.Windows.Media.Animation.CubicEase
                {
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                }
            };
            btn.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private void FiltersScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (FiltersScrollViewer == null)
                return;

            double max = FiltersScrollViewer.ScrollableWidth;
            if (max <= 0.5)
                return;

            double step = -(e.Delta / 120.0) * 92.0;
            double next = _filtersTargetOffset + step;

            if (ChkReducedMotion?.IsChecked != true)
            {
                if (next < 0)
                    _filtersBounceOffset = Math.Clamp(_filtersBounceOffset + Math.Min(6.5, -next * 0.16), -9.0, 9.0);
                else if (next > max)
                    _filtersBounceOffset = Math.Clamp(_filtersBounceOffset - Math.Min(6.5, (next - max) * 0.16), -9.0, 9.0);
            }

            AnimateFiltersScrollTo(next);
            e.Handled = true;
        }

        private void BtnFilterScrollLeft_Click(object sender, RoutedEventArgs e)
        {
            if (FiltersScrollViewer == null || FiltersScrollViewer.ScrollableWidth <= 0.5)
                return;

            double page = Math.Max(96.0, FiltersScrollViewer.ViewportWidth * 0.72);
            AnimateFiltersScrollTo(_filtersTargetOffset - page);
        }

        private void BtnFilterScrollRight_Click(object sender, RoutedEventArgs e)
        {
            if (FiltersScrollViewer == null || FiltersScrollViewer.ScrollableWidth <= 0.5)
                return;

            double page = Math.Max(96.0, FiltersScrollViewer.ViewportWidth * 0.72);
            AnimateFiltersScrollTo(_filtersTargetOffset + page);
        }

        private void AnimateFiltersScrollTo(double targetOffset)
        {
            if (FiltersScrollViewer == null)
                return;

            _filtersTargetOffset = Math.Clamp(targetOffset, 0, FiltersScrollViewer.ScrollableWidth);

            if (ChkReducedMotion?.IsChecked == true)
            {
                FiltersScrollViewer.ScrollToHorizontalOffset(_filtersTargetOffset);
                _filtersBounceOffset = 0;
                ApplyFiltersBounceTransform();
                return;
            }

            if (!_isFiltersAnimRunning)
            {
                _isFiltersAnimRunning = true;
                _filtersAnimWatch.Restart();
                _filtersLastFrameSec = 0;
                System.Windows.Media.CompositionTarget.Rendering += OnFiltersRendering;
            }
        }

        private void ApplyFiltersBounceTransform()
        {
            if (FiltersStripPanel?.RenderTransform is System.Windows.Media.TranslateTransform tt)
                tt.X = _filtersBounceOffset;
        }

        private void OnFiltersRendering(object? sender, EventArgs e)
        {
            if (FiltersScrollViewer == null)
            {
                StopFiltersAnimation();
                return;
            }

            double now = _filtersAnimWatch.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _filtersLastFrameSec, 0.001, 0.05);
            _filtersLastFrameSec = now;

            double current = FiltersScrollViewer.HorizontalOffset;
            double diff = _filtersTargetOffset - current;
            if (Math.Abs(diff) > 0.25)
                FiltersScrollViewer.ScrollToHorizontalOffset(current + diff * (1.0 - Math.Exp(-12.5 * dt)));
            else
                FiltersScrollViewer.ScrollToHorizontalOffset(_filtersTargetOffset);

            _filtersBounceOffset *= Math.Exp(-13.5 * dt);
            ApplyFiltersBounceTransform();

            if (Math.Abs(diff) <= 0.25 && Math.Abs(_filtersBounceOffset) <= 0.12)
                StopFiltersAnimation();
        }

        private void StopFiltersAnimation()
        {
            if (FiltersScrollViewer != null)
                FiltersScrollViewer.ScrollToHorizontalOffset(_filtersTargetOffset);

            _filtersBounceOffset = 0;
            ApplyFiltersBounceTransform();
            _filtersAnimWatch.Stop();

            if (_isFiltersAnimRunning)
            {
                System.Windows.Media.CompositionTarget.Rendering -= OnFiltersRendering;
                _isFiltersAnimRunning = false;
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
                    "Не удалось открыть ссылку в браузере:\n" + ex.Message,
                    "Ошибка",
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

        private const string FallbackVideoHtml =
            "<!doctype html><html><head><meta charset=\"utf-8\"><style>" +
            "html,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden;background:#0f1115;color:#e6edf3;" +
            "display:flex;align-items:center;justify-content:center;text-align:center;font:600 15px/1.4 \"Segoe UI\",sans-serif;user-select:none}" +
            ".box{display:flex;flex-direction:column;align-items:center;gap:12px}" +
            "button{background:#e11d48;color:#fff;border:0;border-radius:7px;padding:9px 18px;font:600 13px/1 \"Segoe UI\",sans-serif;cursor:pointer}" +
            "button:hover{background:#be123c}" +
            "</style></head><body><div class=\"box\"><div>Трейлер недоступен</div>" +
            "<button type=\"button\" onclick=\"window.chrome?.webview?.postMessage('open_external')\">Открыть в браузере</button>" +
            "</div></body></html>";

        private async void MainAreaTab_Changed(object sender, RoutedEventArgs e)
        {
            if (AchievementsTabContent == null || DiscussionsTabContent == null)
                return;

            bool showDiscussions = TabDiscussions?.IsChecked == true;
            bool showVideos = (FindName("TabVideos") as RadioButton)?.IsChecked == true;
            bool showAchievements = !showDiscussions && !showVideos;

            AchievementsTabContent.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;
            if (AchInlineToolbar != null)
                AchInlineToolbar.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;
            if (AchievementsBottomBar != null)
                AchievementsBottomBar.Visibility = showAchievements ? Visibility.Visible : Visibility.Collapsed;

            DiscussionsTabContent.Visibility = showDiscussions ? Visibility.Visible : Visibility.Collapsed;

            if (FindName("VideosTabContent") is FrameworkElement videosPanel)
                videosPanel.Visibility = showVideos ? Visibility.Visible : Visibility.Collapsed;

            if (!showVideos)
                StopReleaseVideoPlayback();

            if (showDiscussions)
                await OpenDiscussionsInsideAreaAsync();
            else if (showVideos)
                await OpenOfficialReleaseVideoInsideAreaAsync(forceReload: false);
        }

        private void StopReleaseVideoPlayback()
        {
            _videoLoadCts?.Cancel();
            if (FindName("ReleaseVideoWebView") is Microsoft.Web.WebView2.Wpf.WebView2 videoView &&
                _releaseVideoWebViewReady &&
                videoView.CoreWebView2 != null)
            {
                try
                {
                    _ = videoView.ExecuteScriptAsync(
                        "document.querySelectorAll('video').forEach(v => { v.pause(); });");
                }
                catch { }
            }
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

        private const string EmbeddedPlayerHtmlTemplate = "<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<style>\n*{box-sizing:border-box;-webkit-tap-highlight-color:transparent}\nhtml,body{\n  margin:0;width:100%;height:100%;\n  background:#000;color:#fff;\n  overflow:hidden;user-select:none;\n  font:400 13px/1.3 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n}\n#ytPlayer{\n  position:relative;width:100%;height:100%;\n  background:#000;overflow:hidden;outline:none;\n}\n#ytPlayer.hide-cursor{cursor:none}\n#videoLayer{\n  position:absolute;inset:0;width:100%;height:100%;\n  background:#000;overflow:hidden;\n}\n#posterImg{\n  position:absolute;inset:0;width:100%;height:100%;\n  object-fit:cover;opacity:0;transition:opacity .25s ease;\n  pointer-events:none;z-index:1;filter:brightness(.72);\n}\n#posterImg.visible{opacity:1}\n.yt-video{\n  position:absolute;inset:0;width:100%;height:100%;\n  background:#000;object-fit:contain;\n  opacity:0;pointer-events:none;z-index:0;\n}\n#ytPlayer.fill-mode .yt-video{object-fit:cover}\n.yt-video.active{opacity:1;z-index:2;pointer-events:auto}\n\n/* Gradients */\n.yt-grad-top{\n  position:absolute;top:0;left:0;right:0;height:98px;\n  background:linear-gradient(to bottom,rgba(0,0,0,.78) 0%,rgba(0,0,0,.32) 55%,transparent 100%);\n  pointer-events:none;z-index:10;\n  opacity:0;transition:opacity .2s cubic-bezier(.4,0,.2,1);\n}\n.yt-grad-bot{\n  position:absolute;bottom:0;left:0;right:0;height:140px;\n  background:linear-gradient(to top,rgba(0,0,0,.85) 0%,rgba(0,0,0,.42) 52%,transparent 100%);\n  pointer-events:none;z-index:10;\n  opacity:0;transition:opacity .2s cubic-bezier(.4,0,.2,1);\n}\n#ytPlayer.controls-visible .yt-grad-top,\n#ytPlayer.controls-visible .yt-grad-bot,\n#ytPlayer.controls-visible .yt-top-bar,\n#ytPlayer.controls-visible .yt-bottom{\n  opacity:1;pointer-events:auto;\n}\n#ytPlayer.controls-visible .yt-grad-top,\n#ytPlayer.controls-visible .yt-grad-bot{pointer-events:none}\n\n/* Top bar */\n.yt-top-bar{\n  position:absolute;top:0;left:0;right:0;height:52px;\n  padding:8px 14px 0 18px;\n  display:flex;align-items:center;justify-content:space-between;gap:12px;\n  z-index:20;opacity:0;pointer-events:none;\n  transition:opacity .2s cubic-bezier(.4,0,.2,1);\n}\n.yt-title{\n  font:400 17px/1.25 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  color:#fff;text-shadow:0 1px 2px rgba(0,0,0,.6);\n  white-space:nowrap;overflow:hidden;text-overflow:ellipsis;\n  max-width:calc(100% - 60px);\n}\n.yt-top-actions{display:flex;align-items:center;gap:4px;flex-shrink:0}\n\n/* Unmute pill */\n#unmutePill{\n  position:absolute;top:56px;left:16px;z-index:25;\n  display:none;align-items:center;gap:8px;\n  background:rgba(15,15,15,.82);backdrop-filter:blur(8px);\n  color:#fff;border:1px solid rgba(255,255,255,.16);\n  border-radius:18px;padding:7px 14px 7px 10px;\n  font:500 13px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  cursor:pointer;box-shadow:0 2px 10px rgba(0,0,0,.45);\n  transition:background .15s ease,transform .15s ease;\n}\n#unmutePill.visible{display:flex}\n#unmutePill:hover{background:rgba(32,32,32,.92)}\n#unmutePill svg{width:18px;height:18px;fill:#fff}\n\n/* Click/Gesture layer */\n#gestureLayer{\n  position:absolute;inset:0;z-index:12;\n  background:transparent;cursor:pointer;\n}\n#ytPlayer.hide-cursor #gestureLayer{cursor:none}\n\n/* Double-click seek feedback */\n.seek-ripple{\n  position:absolute;top:0;bottom:0;width:36%;\n  display:flex;flex-direction:column;align-items:center;justify-content:center;gap:4px;\n  background:rgba(255,255,255,.14);color:#fff;\n  font:500 13px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  pointer-events:none;z-index:15;opacity:0;\n  transition:opacity .25s ease;\n}\n.seek-ripple.left{left:0;border-radius:0 50% 50% 0}\n.seek-ripple.right{right:0;border-radius:50% 0 0 50%}\n.seek-ripple.show{opacity:1}\n.seek-arrows{display:flex;align-items:center;gap:1px}\n.seek-arrows svg{width:18px;height:18px;fill:#fff;opacity:.45;animation:ytSeekPulse .6s ease infinite}\n.seek-arrows svg:nth-child(2){animation-delay:.12s}\n.seek-arrows svg:nth-child(3){animation-delay:.24s}\n@keyframes ytSeekPulse{0%,100%{opacity:.35}50%{opacity:1}}\n\n/* Center Bezel animation */\n#bezel{\n  position:absolute;left:50%;top:50%;\n  width:64px;height:64px;margin:-32px 0 0 -32px;\n  border-radius:50%;background:rgba(0,0,0,.58);\n  display:flex;align-items:center;justify-content:center;\n  pointer-events:none;z-index:22;opacity:0;\n}\n#bezel svg{width:34px;height:34px;fill:#fff}\n#bezel.anim{animation:ytBezel .52s cubic-bezier(.15,.85,.35,1) forwards}\n@keyframes ytBezel{\n  0%{opacity:0;transform:scale(.72)}\n  25%{opacity:1;transform:scale(1)}\n  100%{opacity:0;transform:scale(1.42)}\n}\n\n/* Center Big Play button (when ended or blocked) */\n#bigPlayBtn{\n  position:absolute;left:50%;top:50%;transform:translate(-50%,-50%);\n  width:68px;height:48px;border:0;border-radius:12px;\n  background:rgba(255,0,0,.92);color:#fff;\n  display:none;align-items:center;justify-content:center;\n  cursor:pointer;z-index:24;\n  box-shadow:0 4px 18px rgba(0,0,0,.45);\n  transition:background .15s ease,transform .15s ease;\n}\n#bigPlayBtn.visible{display:flex}\n#bigPlayBtn:hover{background:#ff0000;transform:translate(-50%,-50%) scale(1.06)}\n#bigPlayBtn svg{width:28px;height:28px;fill:#fff;margin-left:2px}\n\n/* YouTube circular spinner */\n#spinner{\n  position:absolute;left:50%;top:50%;transform:translate(-50%,-50%);\n  display:none;flex-direction:column;align-items:center;gap:12px;\n  pointer-events:none;z-index:21;\n}\n#spinner.visible{display:flex}\n.yt-spin-ring{\n  width:48px;height:48px;\n  animation:ytRot 1.56s linear infinite;\n}\n.yt-spin-ring circle{\n  fill:none;stroke:#fff;stroke-width:4;stroke-linecap:round;\n  stroke-dasharray:100,140;stroke-dashoffset:0;\n  animation:ytDash 1.4s ease-in-out infinite;\n}\n@keyframes ytRot{100%{transform:rotate(360deg)}}\n@keyframes ytDash{\n  0%{stroke-dasharray:1,140;stroke-dashoffset:0}\n  50%{stroke-dasharray:88,140;stroke-dashoffset:-28}\n  100%{stroke-dasharray:88,140;stroke-dashoffset:-120}\n}\n#spinHint{\n  font:400 12px/1.3 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  color:rgba(255,255,255,.78);text-shadow:0 1px 3px rgba(0,0,0,.85);\n  background:rgba(0,0,0,.48);padding:4px 10px;border-radius:12px;\n  display:none;white-space:nowrap;\n}\n#spinHint.visible{display:block}\n\n/* Bottom controls bar */\n.yt-bottom{\n  position:absolute;left:0;right:0;bottom:0;\n  padding:0 12px 2px;\n  z-index:20;opacity:0;pointer-events:none;\n  transition:opacity .2s cubic-bezier(.4,0,.2,1);\n}\n\n/* Progress bar */\n.yt-progress-wrap{\n  position:relative;height:16px;display:flex;align-items:flex-end;\n  padding-bottom:4px;cursor:pointer;touch-action:none;\n}\n.yt-progress-track{\n  position:relative;width:100%;height:3px;\n  background:rgba(255,255,255,.22);\n  transition:height .1s cubic-bezier(.4,0,1,1);\n}\n.yt-progress-wrap:hover .yt-progress-track,\n.yt-progress-wrap.dragging .yt-progress-track{height:5px}\n.yt-buf-bar,.yt-hover-bar,.yt-play-bar{\n  position:absolute;left:0;top:0;bottom:0;width:0;pointer-events:none;\n}\n.yt-buf-bar{background:rgba(255,255,255,.42)}\n.yt-hover-bar{background:rgba(255,255,255,.52)}\n.yt-play-bar{background:linear-gradient(90deg,#ff0000 0%,#ff0033 100%)}\n.yt-scrubber{\n  position:absolute;top:50%;left:0;\n  width:13px;height:13px;margin:-6.5px 0 0 -6.5px;\n  border-radius:50%;background:#ff0000;\n  transform:scale(0);\n  transition:transform .1s cubic-bezier(.4,0,1,1);\n  pointer-events:none;\n}\n.yt-progress-wrap:hover .yt-scrubber,\n.yt-progress-wrap.dragging .yt-scrubber{transform:scale(1)}\n#seekTooltip{\n  position:absolute;bottom:22px;left:0;transform:translateX(-50%);\n  background:rgba(18,18,18,.92);color:#fff;\n  font:500 12px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  padding:4px 7px;border-radius:4px;\n  white-space:nowrap;pointer-events:none;\n  display:none;box-shadow:0 1px 6px rgba(0,0,0,.5);\n  font-variant-numeric:tabular-nums;\n}\n.yt-progress-wrap:hover #seekTooltip,\n.yt-progress-wrap.dragging #seekTooltip{display:block}\n\n/* Button row */\n.yt-row{\n  height:44px;display:flex;align-items:center;justify-content:space-between;\n}\n.yt-left,.yt-right{display:flex;align-items:center;height:100%}\n.yt-btn{\n  position:relative;width:40px;height:40px;\n  border:0;background:transparent;color:#fff;\n  display:inline-flex;align-items:center;justify-content:center;\n  cursor:pointer;padding:0;border-radius:50%;\n  opacity:.92;transition:opacity .12s ease;\n}\n.yt-btn:hover{opacity:1}\n.yt-btn svg{width:24px;height:24px;fill:currentColor;pointer-events:none}\n.yt-btn.spin-gear svg{transition:transform .2s cubic-bezier(.4,0,.2,1)}\n.yt-btn.spin-gear.open svg{transform:rotate(32deg)}\n.yt-btn.hidden{display:none}\n.yt-badge{\n  position:absolute;top:7px;right:4px;\n  background:#ff0000;color:#fff;\n  font:700 8px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  padding:2px 3px;border-radius:2px;letter-spacing:.02em;\n  pointer-events:none;display:none;\n}\n.yt-badge.visible{display:block}\n\n/* Tooltips */\n.yt-btn[data-tip]::after{\n  content:attr(data-tip);\n  position:absolute;bottom:calc(100% + 10px);left:50%;\n  transform:translateX(-50%);\n  background:rgba(18,18,18,.9);color:#fff;\n  font:500 12px/1.2 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  padding:5px 8px;border-radius:4px;white-space:nowrap;\n  pointer-events:none;opacity:0;transition:opacity .12s ease;\n  z-index:30;\n}\n.yt-top-bar .yt-btn[data-tip]::after{bottom:auto;top:calc(100% + 6px);left:auto;right:0;transform:none}\n.yt-right .yt-btn:last-child[data-tip]::after{left:auto;right:0;transform:none}\n.yt-left .yt-btn:first-child[data-tip]::after{left:0;transform:none}\n.yt-btn[data-tip]:hover::after{opacity:1}\n.yt-btn.open[data-tip]::after{opacity:0 !important}\n\n/* Volume expanding slider */\n.yt-vol-area{display:flex;align-items:center;height:40px}\n.yt-vol-panel{\n  width:0;overflow:hidden;\n  display:flex;align-items:center;\n  transition:width .2s cubic-bezier(.4,0,.2,1);\n}\n.yt-vol-area:hover .yt-vol-panel,\n.yt-vol-area.active .yt-vol-panel,\n.yt-vol-area:focus-within .yt-vol-panel{width:62px;margin-right:8px}\n.yt-vol-slider{\n  position:relative;width:54px;height:20px;margin-left:2px;\n  display:flex;align-items:center;cursor:pointer;touch-action:none;\n}\n.yt-vol-track{\n  position:relative;width:100%;height:3px;\n  background:rgba(255,255,255,.28);border-radius:1px;\n}\n.yt-vol-fill{\n  position:absolute;left:0;top:0;bottom:0;width:100%;\n  background:#fff;border-radius:1px;pointer-events:none;\n}\n.yt-vol-thumb{\n  position:absolute;top:50%;left:100%;\n  width:12px;height:12px;margin:-6px 0 0 -6px;\n  border-radius:50%;background:#fff;pointer-events:none;\n}\n\n/* Time display */\n.yt-time{\n  margin-left:6px;padding:0 6px;\n  font:400 12.5px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  color:#eee;white-space:nowrap;\n  font-variant-numeric:tabular-nums;\n}\n.yt-time .sep,.yt-time .dur{color:rgba(255,255,255,.72)}\n\n/* Settings Popup (YouTube frosted dark menu) */\n#settingsMenu{\n  position:absolute;right:12px;bottom:56px;\n  min-width:252px;max-width:min(320px,calc(100% - 24px));\n  max-height:calc(100% - 76px);overflow-y:auto;\n  background:rgba(22,22,22,.94);backdrop-filter:blur(14px);\n  border-radius:12px;padding:8px 0;\n  box-shadow:0 8px 28px rgba(0,0,0,.62);\n  border:1px solid rgba(255,255,255,.08);\n  z-index:40;display:none;color:#fff;\n}\n#settingsMenu.open{display:block;animation:ytMenuIn .12s cubic-bezier(.2,0,0,1)}\n@keyframes ytMenuIn{from{opacity:0;transform:translateY(6px)}to{opacity:1;transform:translateY(0)}}\n#settingsMenu::-webkit-scrollbar{width:6px}\n#settingsMenu::-webkit-scrollbar-thumb{background:rgba(255,255,255,.22);border-radius:3px}\n.yt-menu-head{\n  display:flex;align-items:center;gap:8px;\n  padding:8px 14px 10px;\n  border-bottom:1px solid rgba(255,255,255,.12);\n  margin-bottom:4px;cursor:pointer;font-weight:500;font-size:13px;\n}\n.yt-menu-head:hover{background:rgba(255,255,255,.08)}\n.yt-menu-head svg{width:18px;height:18px;fill:#fff}\n.yt-menu-item{\n  display:flex;align-items:center;justify-content:space-between;gap:12px;\n  padding:9px 14px;cursor:pointer;font-size:13px;\n  transition:background .1s ease;\n}\n.yt-menu-item:hover{background:rgba(255,255,255,.1)}\n.yt-menu-left{display:flex;align-items:center;gap:12px;min-width:0}\n.yt-menu-left svg{width:20px;height:20px;fill:#fff;flex-shrink:0}\n.yt-menu-val{\n  display:flex;align-items:center;gap:4px;\n  color:rgba(255,255,255,.78);font-size:12.5px;white-space:nowrap;\n}\n.yt-menu-val svg{width:18px;height:18px;fill:rgba(255,255,255,.72)}\n.yt-check{width:18px;height:18px;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0}\n.yt-check svg{width:16px;height:16px;fill:#fff}\n.yt-hd-tag{\n  font:700 9px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  color:#ff4e45;border:1px solid rgba(255,78,69,.65);\n  border-radius:3px;padding:1px 3px;margin-left:4px;vertical-align:middle;\n}\n.yt-switch{\n  width:34px;height:18px;border-radius:9px;\n  background:rgba(255,255,255,.26);position:relative;\n  transition:background .15s ease;flex-shrink:0;\n}\n.yt-switch::after{\n  content:\"\";position:absolute;top:2px;left:2px;\n  width:14px;height:14px;border-radius:50%;background:#fff;\n  transition:transform .15s ease;\n}\n.yt-switch.on{background:#ff0000}\n.yt-switch.on::after{transform:translateX(16px)}\n\n/* Stats for nerds overlay */\n#statsPanel{\n  position:absolute;top:52px;left:14px;z-index:35;\n  background:rgba(15,15,15,.82);backdrop-filter:blur(8px);\n  border:1px solid rgba(255,255,255,.12);border-radius:6px;\n  padding:10px 12px;min-width:260px;max-width:min(420px,calc(100% - 28px));\n  font:11px/1.45 Consolas,\"Courier New\",monospace;color:#e5e5e5;\n  display:none;user-select:text;\n}\n#statsPanel.visible{display:block}\n#statsPanel .st-head{\n  display:flex;justify-content:space-between;align-items:center;\n  margin-bottom:5px;color:#fff;font-weight:700;font-family:\"Roboto\",\"Segoe UI\",sans-serif;font-size:12px;\n}\n#statsPanel .st-close{\n  border:0;background:transparent;color:#bbb;font-size:16px;line-height:1;\n  cursor:pointer;padding:0 2px;\n}\n#statsPanel .st-close:hover{color:#fff}\n#statsBody{white-space:pre-wrap;word-break:break-all}\n\n/* Context menu */\n#ctxMenu{\n  position:fixed;z-index:60;min-width:224px;\n  background:rgba(28,28,28,.95);backdrop-filter:blur(12px);\n  border:1px solid rgba(255,255,255,.1);border-radius:8px;\n  padding:6px 0;box-shadow:0 6px 22px rgba(0,0,0,.6);\n  display:none;\n}\n#ctxMenu.open{display:block}\n.yt-ctx-item{\n  display:flex;align-items:center;justify-content:space-between;gap:12px;\n  padding:8px 14px;font-size:12.5px;color:#fff;cursor:pointer;\n}\n.yt-ctx-item:hover{background:rgba(255,255,255,.1)}\n.yt-ctx-sep{height:1px;background:rgba(255,255,255,.1);margin:4px 0}\n\n/* Toast notification */\n#toast{\n  position:absolute;bottom:68px;left:50%;transform:translateX(-50%);\n  background:rgba(22,22,22,.92);color:#fff;\n  padding:7px 14px;border-radius:18px;font-size:12.5px;\n  pointer-events:none;z-index:50;opacity:0;\n  transition:opacity .18s ease;white-space:nowrap;\n  border:1px solid rgba(255,255,255,.12);\n}\n#toast.show{opacity:1}\n\n/* Error Fallback Overlay */\n#fallbackBox{\n  position:absolute;inset:0;z-index:45;\n  background:#0f0f0f;display:none;\n  flex-direction:column;align-items:center;justify-content:center;\n  gap:12px;padding:20px;text-align:center;\n}\n#fallbackBox.visible{display:flex}\n#fallbackBox .err-icon{width:44px;height:44px;fill:rgba(255,255,255,.78)}\n#fallbackBox .err-title{font:500 16px/1.3 \"Roboto\",\"Segoe UI\",Arial,sans-serif;color:#fff}\n#fallbackBox .err-sub{font:400 13px/1.35 \"Roboto\",\"Segoe UI\",Arial,sans-serif;color:#aaa;max-width:440px}\n.err-btns{display:flex;gap:8px;flex-wrap:wrap;justify-content:center;margin-top:4px}\n.yt-pill-btn{\n  border:0;border-radius:18px;padding:9px 18px;\n  font:500 13px/1 \"Roboto\",\"Segoe UI\",Arial,sans-serif;\n  cursor:pointer;transition:background .15s ease;\n}\n.yt-pill-btn.primary{background:#fff;color:#0f0f0f}\n.yt-pill-btn.primary:hover{background:#d9d9d9}\n.yt-pill-btn.secondary{background:rgba(255,255,255,.12);color:#fff}\n.yt-pill-btn.secondary:hover{background:rgba(255,255,255,.22)}\n#errLog{\n  display:none;margin-top:6px;\n  font:11px/1.38 Consolas,monospace;color:#9aa4b2;\n  background:#181818;border:1px solid rgba(255,255,255,.1);\n  border-radius:8px;padding:10px 12px;\n  max-width:min(680px,92vw);max-height:130px;overflow:auto;\n  text-align:left;white-space:pre-wrap;word-break:break-all;user-select:text;\n}\n#errLog.visible{display:block}\n</style>\n</head>\n<body>\n<div id=\"ytPlayer\" class=\"controls-visible\" tabindex=\"0\">\n  <div id=\"videoLayer\">\n    <img id=\"posterImg\" alt=\"\">\n  </div>\n\n  <div id=\"gestureLayer\"></div>\n\n  <div class=\"seek-ripple left\" id=\"rippleLeft\">\n    <div class=\"seek-arrows\">\n      <svg viewBox=\"0 0 24 24\"><path d=\"M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z\"/></svg>\n      <svg viewBox=\"0 0 24 24\"><path d=\"M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z\"/></svg>\n      <svg viewBox=\"0 0 24 24\"><path d=\"M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z\"/></svg>\n    </div>\n    <span id=\"rippleLeftTxt\">10 секунд</span>\n  </div>\n  <div class=\"seek-ripple right\" id=\"rippleRight\">\n    <div class=\"seek-arrows\">\n      <svg viewBox=\"0 0 24 24\"><path d=\"M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z\"/></svg>\n      <svg viewBox=\"0 0 24 24\"><path d=\"M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z\"/></svg>\n      <svg viewBox=\"0 0 24 24\"><path d=\"M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z\"/></svg>\n    </div>\n    <span id=\"rippleRightTxt\">10 секунд</span>\n  </div>\n\n  <div class=\"yt-grad-top\"></div>\n  <div class=\"yt-grad-bot\"></div>\n\n  <div class=\"yt-top-bar\">\n    <div class=\"yt-title\" id=\"videoTitle\">Официальный трейлер</div>\n    <div class=\"yt-top-actions\">\n      <button type=\"button\" class=\"yt-btn\" id=\"openExtTopBtn\" data-tip=\"Открыть в Steam / браузере\">\n        <svg viewBox=\"0 0 24 24\"><path d=\"M19 19H5V5h7V3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z\"/></svg>\n      </button>\n    </div>\n  </div>\n\n  <button type=\"button\" id=\"unmutePill\">\n    <svg viewBox=\"0 0 24 24\"><path d=\"M16.5 12c0-1.77-1.02-3.29-2.5-4.03v2.21l2.45 2.45c.03-.2.05-.41.05-.63zm2.5 0c0 .94-.2 1.82-.54 2.64l1.51 1.51C20.63 14.91 21 13.5 21 12c0-4.28-2.99-7.86-7-8.77v2.06c2.89.86 5 3.54 5 6.71zM4.27 3L3 4.27 7.73 9H3v6h4l5 5v-6.73l4.25 4.25c-.67.52-1.42.93-2.25 1.18v2.06c1.38-.31 2.63-.95 3.69-1.81L19.73 21 21 19.73l-9-9L4.27 3zM12 4L9.91 6.09 12 8.18V4z\"/></svg>\n    <span>Включить звук</span>\n  </button>\n\n  <div id=\"spinner\">\n    <svg class=\"yt-spin-ring\" viewBox=\"0 0 50 50\"><circle cx=\"25\" cy=\"25\" r=\"20\"/></svg>\n    <div id=\"spinHint\"></div>\n  </div>\n\n  <div id=\"bezel\"></div>\n\n  <button type=\"button\" id=\"bigPlayBtn\" aria-label=\"Воспроизвести\">\n    <svg viewBox=\"0 0 24 24\"><path d=\"M8 5v14l11-7z\"/></svg>\n  </button>\n\n  <div id=\"statsPanel\">\n    <div class=\"st-head\">\n      <span>Статистика для сисадминов</span>\n      <button type=\"button\" class=\"st-close\" id=\"statsClose\">×</button>\n    </div>\n    <div id=\"statsBody\"></div>\n  </div>\n\n  <div class=\"yt-bottom\" id=\"bottomBar\">\n    <div class=\"yt-progress-wrap\" id=\"progressWrap\">\n      <div id=\"seekTooltip\">0:00</div>\n      <div class=\"yt-progress-track\">\n        <div class=\"yt-buf-bar\" id=\"bufBar\"></div>\n        <div class=\"yt-hover-bar\" id=\"hoverBar\"></div>\n        <div class=\"yt-play-bar\" id=\"playBar\"></div>\n        <div class=\"yt-scrubber\" id=\"scrubber\"></div>\n      </div>\n    </div>\n\n    <div class=\"yt-row\">\n      <div class=\"yt-left\">\n        <button type=\"button\" class=\"yt-btn\" id=\"playBtn\" data-tip=\"Смотреть (k)\"></button>\n\n        <div class=\"yt-vol-area\" id=\"volArea\">\n          <button type=\"button\" class=\"yt-btn\" id=\"muteBtn\" data-tip=\"Отключение звука (m)\"></button>\n          <div class=\"yt-vol-panel\">\n            <div class=\"yt-vol-slider\" id=\"volSlider\">\n              <div class=\"yt-vol-track\">\n                <div class=\"yt-vol-fill\" id=\"volFill\"></div>\n                <div class=\"yt-vol-thumb\" id=\"volThumb\"></div>\n              </div>\n            </div>\n          </div>\n        </div>\n\n        <div class=\"yt-time\">\n          <span id=\"curTime\">0:00</span><span class=\"sep\"> / </span><span class=\"dur\" id=\"durTime\">0:00</span>\n        </div>\n      </div>\n\n      <div class=\"yt-right\">\n        <button type=\"button\" class=\"yt-btn spin-gear\" id=\"settingsBtn\" data-tip=\"Настройки\">\n          <svg viewBox=\"0 0 24 24\"><path d=\"M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58a.49.49 0 0 0 .12-.61l-1.92-3.32a.49.49 0 0 0-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54a.48.48 0 0 0-.48-.41h-3.84a.48.48 0 0 0-.48.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96a.48.48 0 0 0-.59.22L2.74 8.87a.47.47 0 0 0 .12.61l2.03 1.58c-.05.3-.07.62-.07.94s.02.64.07.94l-2.03 1.58a.49.49 0 0 0-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.48-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32a.49.49 0 0 0-.12-.61l-2.01-1.58zM12 15.6A3.6 3.6 0 1 1 12 8.4a3.6 3.6 0 0 1 0 7.2z\"/></svg>\n          <span class=\"yt-badge\" id=\"hdBadge\">HD</span>\n        </button>\n\n        <button type=\"button\" class=\"yt-btn\" id=\"pipBtn\" data-tip=\"Картинка в картинке\">\n          <svg viewBox=\"0 0 24 24\"><path d=\"M19 11h-8v6h8v-6zm4 8V4.98C23 3.88 22.1 3 21 3H3c-1.1 0-2 .88-2 1.98V19c0 1.1.9 2 2 2h18c1.1 0 2-.9 2-2zm-2 .02H3V4.97h18v14.05z\"/></svg>\n        </button>\n\n        <button type=\"button\" class=\"yt-btn\" id=\"fitBtn\" data-tip=\"Заполнение кадра\">\n          <svg viewBox=\"0 0 24 24\"><path d=\"M19 6H5c-1.1 0-2 .9-2 2v8c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2zm0 10H5V8h14v8z\"/></svg>\n        </button>\n\n        <button type=\"button\" class=\"yt-btn\" id=\"fsBtn\" data-tip=\"Во весь экран (f)\"></button>\n      </div>\n    </div>\n  </div>\n\n  <div id=\"settingsMenu\"></div>\n  <div id=\"toast\"></div>\n\n  <div id=\"ctxMenu\"></div>\n\n  <div id=\"fallbackBox\">\n    <svg class=\"err-icon\" viewBox=\"0 0 24 24\"><path d=\"M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z\"/></svg>\n    <div class=\"err-title\">Трейлер недоступен</div>\n    <div class=\"err-sub\" id=\"errSub\">Не удалось подключиться ни к одному видеопотоку.</div>\n    <div class=\"err-btns\">\n      <button type=\"button\" class=\"yt-pill-btn primary\" id=\"retryBtn\">Повторить</button>\n      <button type=\"button\" class=\"yt-pill-btn secondary\" id=\"openExtErrBtn\">Открыть в браузере</button>\n      <button type=\"button\" class=\"yt-pill-btn secondary\" id=\"toggleLogBtn\">Лог</button>\n    </div>\n    <div id=\"errLog\"></div>\n  </div>\n</div>\n\n<script>\n(() => {\n  'use strict';\n\n  const raw = __VIDEO_URL_JSON__;\n  const metaRaw = /*__VIDEO_META_JSON__*/null;\n  const meta = (metaRaw && typeof metaRaw === 'object') ? metaRaw : {};\n\n  const ICONS = {\n    play: '<svg viewBox=\"0 0 24 24\"><path d=\"M8 5v14l11-7z\"/></svg>',\n    pause: '<svg viewBox=\"0 0 24 24\"><path d=\"M6 19h4V5H6v14zm8-14v14h4V5h-4z\"/></svg>',\n    replay: '<svg viewBox=\"0 0 24 24\"><path d=\"M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z\"/></svg>',\n    volHigh: '<svg viewBox=\"0 0 24 24\"><path d=\"M3 9v6h4l5 5V4L7 9H3zm13.5 3c0-1.77-1.02-3.29-2.5-4.03v8.05c1.48-.73 2.5-2.25 2.5-4.02zM14 3.23v2.06c2.89.86 5 3.54 5 6.71s-2.11 5.85-5 6.71v2.06c4.01-.91 7-4.49 7-8.77s-2.99-7.86-7-8.77z\"/></svg>',\n    volLow: '<svg viewBox=\"0 0 24 24\"><path d=\"M7 9v6h4l5 5V4l-5 5H7zm11.5 3c0-1.77-1.02-3.29-2.5-4.03v8.05c1.48-.73 2.5-2.25 2.5-4.02z\"/></svg>',\n    volMute: '<svg viewBox=\"0 0 24 24\"><path d=\"M16.5 12c0-1.77-1.02-3.29-2.5-4.03v2.21l2.45 2.45c.03-.2.05-.41.05-.63zm2.5 0c0 .94-.2 1.82-.54 2.64l1.51 1.51C20.63 14.91 21 13.5 21 12c0-4.28-2.99-7.86-7-8.77v2.06c2.89.86 5 3.54 5 6.71zM4.27 3L3 4.27 7.73 9H3v6h4l5 5v-6.73l4.25 4.25c-.67.52-1.42.93-2.25 1.18v2.06c1.38-.31 2.63-.95 3.69-1.81L19.73 21 21 19.73l-9-9L4.27 3zM12 4L9.91 6.09 12 8.18V4z\"/></svg>',\n    fsIn: '<svg viewBox=\"0 0 24 24\"><path d=\"M7 14H5v5h5v-2H7v-3zm-2-4h2V7h3V5H5v5zm12 7h-3v2h5v-5h-2v3zM14 5v2h3v3h2V5h-5z\"/></svg>',\n    fsOut: '<svg viewBox=\"0 0 24 24\"><path d=\"M5 16h3v3h2v-5H5v2zm3-8H5v2h5V5H8v3zm6 11h2v-3h3v-2h-5v5zm2-11V5h-2v5h5V8h-3z\"/></svg>',\n    speed: '<svg viewBox=\"0 0 24 24\"><path d=\"M20.38 8.57l-1.23 1.85a8 8 0 0 1-.22 7.58H5.07A8 8 0 0 1 15.58 6.85l1.85-1.23A10 10 0 0 0 3.35 19a2 2 0 0 0 1.72 1h13.85a2 2 0 0 0 1.74-1 10 10 0 0 0-.27-10.44zm-9.79 6.84a2 2 0 0 0 2.83 0l5.66-8.49-8.49 5.66a2 2 0 0 0 0 2.83z\"/></svg>',\n    quality: '<svg viewBox=\"0 0 24 24\"><path d=\"M3 17v2h6v-2H3zM3 5v2h10V5H3zm10 16v-2h8v-2h-8v-2h-2v6h2zM7 9v2H3v2h4v2h2V9H7zm14 4v-2H11v2h10zm-6-4h2V7h4V5h-4V3h-2v6z\"/></svg>',\n    loop: '<svg viewBox=\"0 0 24 24\"><path d=\"M7 7h10v3l4-4-4-4v3H5v6h2V7zm10 10H7v-3l-4 4 4 4v-3h12v-6h-2v4z\"/></svg>',\n    info: '<svg viewBox=\"0 0 24 24\"><path d=\"M11 7h2v2h-2zm0 4h2v6h-2zm1-9C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm0 18c-4.41 0-8-3.59-8-8s3.59-8 8-8 8 3.59 8 8-3.59 8-8 8z\"/></svg>',\n    chevR: '<svg viewBox=\"0 0 24 24\"><path d=\"M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z\"/></svg>',\n    chevL: '<svg viewBox=\"0 0 24 24\"><path d=\"M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z\"/></svg>',\n    check: '<svg viewBox=\"0 0 24 24\"><path d=\"M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z\"/></svg>',\n    ext: '<svg viewBox=\"0 0 24 24\"><path d=\"M19 19H5V5h7V3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z\"/></svg>'\n  };\n\n  const STORE_KEYS = {\n    winner: 'al_yt_winner_v1',\n    volume: 'al_yt_vol_v1',\n    muted: 'al_yt_muted_v1',\n    loop: 'al_yt_loop_v1',\n    fill: 'al_yt_fill_v1'\n  };\n\n  function lsGet(k, def) {\n    try {\n      const v = localStorage.getItem(k);\n      return v === null ? def : JSON.parse(v);\n    } catch { return def; }\n  }\n  function lsSet(k, v) {\n    try { localStorage.setItem(k, JSON.stringify(v)); } catch {}\n  }\n  function escHtml(s) {\n    return String(s).replace(/&/g, '&amp;').replace(/\"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;');\n  }\n\n  // DOM refs\n  const player = document.getElementById('ytPlayer');\n  const videoLayer = document.getElementById('videoLayer');\n  const posterImg = document.getElementById('posterImg');\n  const gestureLayer = document.getElementById('gestureLayer');\n  const videoTitle = document.getElementById('videoTitle');\n  const openExtTopBtn = document.getElementById('openExtTopBtn');\n  const unmutePill = document.getElementById('unmutePill');\n  const spinner = document.getElementById('spinner');\n  const spinHint = document.getElementById('spinHint');\n  const bezel = document.getElementById('bezel');\n  const bigPlayBtn = document.getElementById('bigPlayBtn');\n  const progressWrap = document.getElementById('progressWrap');\n  const bufBar = document.getElementById('bufBar');\n  const hoverBar = document.getElementById('hoverBar');\n  const playBar = document.getElementById('playBar');\n  const scrubber = document.getElementById('scrubber');\n  const seekTooltip = document.getElementById('seekTooltip');\n  const playBtn = document.getElementById('playBtn');\n  const muteBtn = document.getElementById('muteBtn');\n  const volArea = document.getElementById('volArea');\n  const volSlider = document.getElementById('volSlider');\n  const volFill = document.getElementById('volFill');\n  const volThumb = document.getElementById('volThumb');\n  const curTimeEl = document.getElementById('curTime');\n  const durTimeEl = document.getElementById('durTime');\n  const settingsBtn = document.getElementById('settingsBtn');\n  const hdBadge = document.getElementById('hdBadge');\n  const pipBtn = document.getElementById('pipBtn');\n  const fitBtn = document.getElementById('fitBtn');\n  const fsBtn = document.getElementById('fsBtn');\n  const settingsMenu = document.getElementById('settingsMenu');\n  const ctxMenu = document.getElementById('ctxMenu');\n  const toastEl = document.getElementById('toast');\n  const statsPanel = document.getElementById('statsPanel');\n  const statsBody = document.getElementById('statsBody');\n  const statsClose = document.getElementById('statsClose');\n  const fallbackBox = document.getElementById('fallbackBox');\n  const errSub = document.getElementById('errSub');\n  const errLog = document.getElementById('errLog');\n  const retryBtn = document.getElementById('retryBtn');\n  const openExtErrBtn = document.getElementById('openExtErrBtn');\n  const toggleLogBtn = document.getElementById('toggleLogBtn');\n  const rippleLeft = document.getElementById('rippleLeft');\n  const rippleRight = document.getElementById('rippleRight');\n\n  // Apply metadata\n  if (meta.title && typeof meta.title === 'string' && meta.title.trim()) {\n    videoTitle.textContent = meta.title.trim();\n  }\n  if (meta.poster && typeof meta.poster === 'string') {\n    const pUrl = meta.poster.trim().replace(/^http:\\/\\//i, 'https://');\n    posterImg.onload = () => { if (!hasFirstFrame) posterImg.classList.add('visible'); };\n    posterImg.onerror = () => { posterImg.classList.remove('visible'); };\n    posterImg.src = pUrl;\n  }\n  if (!document.pictureInPictureEnabled) {\n    pipBtn.classList.add('hidden');\n  }\n\n  // Player state\n  const state = {\n    volume: (() => {\n      const v = Number(lsGet(STORE_KEYS.volume, 0.75));\n      return Number.isFinite(v) ? Math.min(1, Math.max(0, v)) : 0.75;\n    })(),\n    muted: Boolean(lsGet(STORE_KEYS.muted, false)),\n    loop: Boolean(lsGet(STORE_KEYS.loop, false)),\n    fill: Boolean(lsGet(STORE_KEYS.fill, false)),\n    rate: 1,\n    qualityMode: 'auto', // 'auto' | 'hls:<idx>' | 'cand:<url>'\n    menuOpen: false,\n    menuPage: 'main', // 'main' | 'speed' | 'quality'\n    statsOpen: false,\n    scrubbing: false,\n    volDragging: false,\n    autoplayMutedFallback: false\n  };\n  if (state.fill) player.classList.add('fill-mode');\n\n  // Candidate parsing & adaptive ranking\n  function detectKind(u) {\n    if (/\\.m3u8(\\?|$)/i.test(u)) return 'HLS';\n    if (/\\.webm(\\?|$)/i.test(u)) return 'WebM';\n    if (/\\.mp4(\\?|$)/i.test(u)) return 'MP4';\n    return 'video';\n  }\n  function detectQuality(u, kind) {\n    if (kind === 'HLS') return 'hls';\n    if (/(_max|\\bmax\\b|1080|720)/i.test(u)) return 'max';\n    if (/(480|_480)/i.test(u)) return '480';\n    return 'std';\n  }\n  function makeLabel(c) {\n    if (c.kind === 'HLS') return 'HLS (адаптивно)';\n    const q = c.quality === 'max' ? 'Макс' : (c.quality === '480' ? '480p' : 'Стандарт');\n    return `${q} · ${c.kind}`;\n  }\n  function parseCandidate(url) {\n    let host = '', scheme = '';\n    try { const parsed = new URL(url); host = parsed.host; scheme = parsed.protocol; } catch {}\n    const kind = detectKind(url);\n    const quality = detectQuality(url, kind);\n    const sig = `${scheme}|${kind}|${quality}`;\n    return {\n      url, kind, quality, host, scheme, sig,\n      isHd: quality === 'max' || kind === 'HLS',\n      label: ''\n    };\n  }\n  function buildCandidates(input) {\n    const rawList = (Array.isArray(input) ? input : (input ? [input] : []))\n      .map(x => String(x || '').trim()).filter(Boolean);\n\n    const httpsList = [];\n    const httpFallbacks = [];\n    const seen = new Set();\n\n    for (const s of rawList) {\n      if (/^http:\\/\\//i.test(s)) {\n        const hs = s.replace(/^http:\\/\\//i, 'https://');\n        if (!seen.has(hs)) { seen.add(hs); httpsList.push(hs); }\n        if (!seen.has(s)) { seen.add(s); httpFallbacks.push(s); }\n      } else if (!seen.has(s)) {\n        seen.add(s);\n        httpsList.push(s);\n      }\n    }\n\n    const winner = lsGet(STORE_KEYS.winner, null);\n    const all = httpsList.map(parseCandidate);\n    all.forEach(c => { c.label = makeLabel(c); });\n\n    // Base priority: diverse formats at the front so parallel race probes MP4 + WebM + HLS immediately\n    function baseScore(c) {\n      let sc = 0;\n      if (winner) {\n        if (c.scheme === winner.scheme && c.kind === winner.kind && c.quality === winner.quality) sc += 200;\n        else if (c.kind === winner.kind && c.quality === winner.quality) sc += 120;\n        else if (c.kind === winner.kind) sc += 60;\n        if (c.host && winner.host && c.host === winner.host) sc += 25;\n      }\n      if (c.kind === 'MP4' && c.quality === 'max') sc += 32;\n      else if (c.kind === 'WebM' && c.quality === 'max') sc += 30;\n      else if (c.kind === 'HLS') sc += 28;\n      else if (c.kind === 'MP4' && c.quality === '480') sc += 20;\n      else if (c.kind === 'WebM' && c.quality === '480') sc += 18;\n      else sc += 10;\n      return sc;\n    }\n\n    all.sort((a, b) => baseScore(b) - baseScore(a));\n\n    // Ensure format diversity among first 3 slots (unless a saved winner matched slot #1)\n    if (all.length > 2) {\n      const picked = [all[0]];\n      const rest = all.slice(1);\n      const usedKinds = new Set([all[0].kind]);\n      for (let i = 0; i < rest.length && picked.length < 3; ) {\n        if (!usedKinds.has(rest[i].kind)) {\n          usedKinds.add(rest[i].kind);\n          picked.push(rest.splice(i, 1)[0]);\n        } else {\n          i++;\n        }\n      }\n      all.splice(0, all.length, ...picked, ...rest);\n    }\n\n    const fbParsed = httpFallbacks.map(parseCandidate);\n    fbParsed.forEach(c => { c.label = `${makeLabel(c)} (HTTP)`; });\n    return [...all, ...fbParsed];\n  }\n\n  const candidates = buildCandidates(raw);\n\n  // Runtime state\n  let activeVideo = null;\n  let activeHls = null;\n  let activeCand = null;\n  let activeListeners = [];\n  let hasFirstFrame = false;\n  let raceGen = 0;\n  let activeProbes = [];\n  let staggerTimer = 0;\n  let hintTimer = 0;\n  let hideCtrlTimer = 0;\n  let toastTimer = 0;\n  let statsTimer = 0;\n  let hlsPromise = null;\n  let loadStartTs = 0;\n  let lastLoadMs = 0;\n  let winnerAttemptNo = 0;\n  let failedUrls = new Set();\n  const logs = [];\n\n  function addLog(m) {\n    const dt = loadStartTs ? `+${Math.round(performance.now() - loadStartTs)}ms` : '';\n    logs.push(`${dt ? `[${dt}] ` : ''}${m}`);\n    errLog.textContent = logs.slice(-14).join('\\n');\n  }\n\n  function fmtTime(sec) {\n    if (!Number.isFinite(sec) || sec < 0) return '0:00';\n    sec = Math.floor(sec);\n    const h = Math.floor(sec / 3600);\n    const m = Math.floor((sec % 3600) / 60);\n    const s = sec % 60;\n    if (h > 0) return `${h}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`;\n    return `${m}:${String(s).padStart(2, '0')}`;\n  }\n\n  function showToast(txt) {\n    toastEl.textContent = txt;\n    toastEl.classList.add('show');\n    clearTimeout(toastTimer);\n    toastTimer = setTimeout(() => toastEl.classList.remove('show'), 1900);\n  }\n\n  function triggerBezel(iconHtml) {\n    bezel.innerHTML = iconHtml;\n    bezel.classList.remove('anim');\n    void bezel.offsetWidth;\n    bezel.classList.add('anim');\n  }\n\n  function showSpinner(text) {\n    spinner.classList.add('visible');\n    if (text) {\n      spinHint.textContent = text;\n      spinHint.classList.add('visible');\n    } else {\n      spinHint.classList.remove('visible');\n    }\n  }\n  function hideSpinner() {\n    clearTimeout(hintTimer);\n    spinner.classList.remove('visible');\n    spinHint.classList.remove('visible');\n  }\n\n  function setControlsVisible(vis) {\n    if (vis) {\n      player.classList.add('controls-visible');\n      player.classList.remove('hide-cursor');\n    } else if (activeVideo && !activeVideo.paused && !activeVideo.ended && !state.menuOpen && !state.scrubbing && !state.volDragging) {\n      player.classList.remove('controls-visible');\n      player.classList.add('hide-cursor');\n    }\n  }\n\n  function pokeControls() {\n    setControlsVisible(true);\n    clearTimeout(hideCtrlTimer);\n    hideCtrlTimer = setTimeout(() => setControlsVisible(false), 2600);\n  }\n\n  function updatePlayIcon() {\n    if (!activeVideo) {\n      playBtn.innerHTML = ICONS.play;\n      playBtn.dataset.tip = 'Смотреть (k)';\n      return;\n    }\n    if (activeVideo.ended) {\n      playBtn.innerHTML = ICONS.replay;\n      playBtn.dataset.tip = 'Повторить';\n    } else if (activeVideo.paused) {\n      playBtn.innerHTML = ICONS.play;\n      playBtn.dataset.tip = 'Смотреть (k)';\n    } else {\n      playBtn.innerHTML = ICONS.pause;\n      playBtn.dataset.tip = 'Пауза (k)';\n    }\n  }\n\n  function updateVolumeUI() {\n    const v = activeVideo ? activeVideo.volume : state.volume;\n    const m = activeVideo ? activeVideo.muted : state.muted;\n    const eff = m ? 0 : v;\n    volFill.style.width = `${eff * 100}%`;\n    volThumb.style.left = `${eff * 100}%`;\n    if (m || v <= 0.001) {\n      muteBtn.innerHTML = ICONS.volMute;\n      muteBtn.dataset.tip = 'Включение звука (m)';\n    } else if (v < 0.5) {\n      muteBtn.innerHTML = ICONS.volLow;\n      muteBtn.dataset.tip = 'Отключение звука (m)';\n    } else {\n      muteBtn.innerHTML = ICONS.volHigh;\n      muteBtn.dataset.tip = 'Отключение звука (m)';\n    }\n    if (state.autoplayMutedFallback && m) {\n      unmutePill.classList.add('visible');\n    } else {\n      unmutePill.classList.remove('visible');\n    }\n  }\n\n  function updateFsIcon() {\n    const isFs = !!document.fullscreenElement;\n    fsBtn.innerHTML = isFs ? ICONS.fsOut : ICONS.fsIn;\n    fsBtn.dataset.tip = isFs ? 'Выйти из полноэкранного режима (f)' : 'Во весь экран (f)';\n  }\n\n  function updateHdBadge() {\n    let isHd = false;\n    if (activeHls && activeHls.levels && activeHls.levels.length > 0) {\n      const idx = activeHls.currentLevel >= 0 ? activeHls.currentLevel : activeHls.loadLevel;\n      const lvl = activeHls.levels[idx];\n      if (lvl && lvl.height >= 720) isHd = true;\n    } else if (activeVideo && activeVideo.videoHeight >= 720) {\n      isHd = true;\n    } else if (activeCand && activeCand.isHd && activeCand.kind !== 'HLS') {\n      isHd = true;\n    }\n    hdBadge.classList.toggle('visible', isHd);\n  }\n\n  function updateTimeline() {\n    if (!activeVideo) return;\n    const dur = activeVideo.duration;\n    const cur = activeVideo.currentTime;\n    if (Number.isFinite(dur) && dur > 0) {\n      const pct = Math.min(100, Math.max(0, (cur / dur) * 100));\n      playBar.style.width = `${pct}%`;\n      scrubber.style.left = `${pct}%`;\n      curTimeEl.textContent = fmtTime(cur);\n      durTimeEl.textContent = fmtTime(dur);\n      if (activeVideo.buffered && activeVideo.buffered.length > 0) {\n        let end = 0;\n        for (let i = 0; i < activeVideo.buffered.length; i++) {\n          if (activeVideo.buffered.start(i) <= cur + 0.5 && activeVideo.buffered.end(i) > end) {\n            end = activeVideo.buffered.end(i);\n          }\n        }\n        bufBar.style.width = `${Math.min(100, (end / dur) * 100)}%`;\n      }\n    }\n  }\n\n  function loadHlsScript() {\n    if (window.Hls) return Promise.resolve(true);\n    if (hlsPromise) return hlsPromise;\n    hlsPromise = new Promise(res => {\n      const s = document.createElement('script');\n      const st = setTimeout(() => { hlsPromise = null; res(false); }, 5500);\n      s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';\n      s.onload = () => { clearTimeout(st); res(!!window.Hls); };\n      s.onerror = () => { clearTimeout(st); hlsPromise = null; res(false); };\n      document.head.appendChild(s);\n    });\n    return hlsPromise;\n  }\n\n  function destroyProbe(p) {\n    if (!p || p.dead) return;\n    p.dead = true;\n    clearTimeout(p.timer);\n    if (p.hls) { try { p.hls.destroy(); } catch {} p.hls = null; }\n    try { p.el.pause(); p.el.removeAttribute('src'); p.el.load(); } catch {}\n    try { p.el.remove(); } catch {}\n  }\n\n  function cancelAllProbes() {\n    clearTimeout(staggerTimer);\n    staggerTimer = 0;\n    for (const p of activeProbes) destroyProbe(p);\n    activeProbes = [];\n  }\n\n  function detachActiveVideo() {\n    if (activeVideo) {\n      for (const [ev, fn] of activeListeners) {\n        try { activeVideo.removeEventListener(ev, fn); } catch {}\n      }\n      activeListeners = [];\n      if (activeHls) { try { activeHls.destroy(); } catch {} activeHls = null; }\n      try { activeVideo.pause(); activeVideo.removeAttribute('src'); activeVideo.load(); } catch {}\n      try { activeVideo.remove(); } catch {}\n      activeVideo = null;\n    }\n    hasFirstFrame = false;\n  }\n\n  function showFallback(reason) {\n    cancelAllProbes();\n    detachActiveVideo();\n    hideSpinner();\n    posterImg.classList.remove('visible');\n    bigPlayBtn.classList.remove('visible');\n    errSub.textContent = reason || 'Не удалось подключиться ни к одному видеопотоку.';\n    fallbackBox.classList.add('visible');\n    setControlsVisible(false);\n  }\n\n  function attemptPlay(v) {\n    v.volume = state.volume;\n    v.muted = state.muted;\n    const p = v.play();\n    if (p && typeof p.catch === 'function') {\n      p.then(() => {\n        state.autoplayMutedFallback = false;\n        updateVolumeUI();\n        updatePlayIcon();\n        bigPlayBtn.classList.remove('visible');\n      }).catch(() => {\n        if (!v.muted) {\n          v.muted = true;\n          state.autoplayMutedFallback = true;\n          updateVolumeUI();\n          v.play().then(() => {\n            updatePlayIcon();\n            bigPlayBtn.classList.remove('visible');\n          }).catch(() => {\n            bigPlayBtn.classList.add('visible');\n            updatePlayIcon();\n            pokeControls();\n          });\n        } else {\n          bigPlayBtn.classList.add('visible');\n          updatePlayIcon();\n          pokeControls();\n        }\n      });\n    }\n  }\n\n  function bindActiveVideo(v, hlsObj, cand, seekTo, resumePlay) {\n    activeVideo = v;\n    activeHls = hlsObj;\n    activeCand = cand;\n    v.classList.add('active');\n    v.controls = false;\n    v.playsInline = true;\n    v.loop = state.loop;\n    v.playbackRate = state.rate;\n    v.preload = 'auto';\n\n    function on(ev, fn) { v.addEventListener(ev, fn); activeListeners.push([ev, fn]); }\n\n    on('loadedmetadata', () => {\n      updateTimeline();\n      updateHdBadge();\n    });\n    on('loadeddata', () => {\n      hasFirstFrame = true;\n      posterImg.classList.remove('visible');\n      hideSpinner();\n      updateHdBadge();\n    });\n    on('playing', () => {\n      hasFirstFrame = true;\n      posterImg.classList.remove('visible');\n      hideSpinner();\n      bigPlayBtn.classList.remove('visible');\n      updatePlayIcon();\n      updateHdBadge();\n      pokeControls();\n    });\n    on('waiting', () => {\n      if (!v.paused && !v.ended) showSpinner('');\n    });\n    on('canplay', () => {\n      hideSpinner();\n      updateTimeline();\n    });\n    on('timeupdate', updateTimeline);\n    on('progress', updateTimeline);\n    on('durationchange', updateTimeline);\n    on('volumechange', updateVolumeUI);\n    on('play', () => { updatePlayIcon(); bigPlayBtn.classList.remove('visible'); pokeControls(); });\n    on('pause', () => { updatePlayIcon(); setControlsVisible(true); clearTimeout(hideCtrlTimer); });\n    on('ended', () => { updatePlayIcon(); bigPlayBtn.classList.add('visible'); setControlsVisible(true); clearTimeout(hideCtrlTimer); });\n    on('error', () => {\n      if (activeVideo !== v) return;\n      const code = v.error ? v.error.code : '?';\n      addLog(`playback error code=${code} on ${cand.label}`);\n      failedUrls.add(cand.url);\n      const savedT = v.currentTime || 0;\n      const remaining = candidates.filter(c => !failedUrls.has(c.url));\n      if (remaining.length > 0) {\n        startRace(remaining, savedT, !v.paused);\n      } else {\n        showFallback(`Ошибка декодирования/сети (код ${code}).`);\n      }\n    });\n\n    if (hlsObj && window.Hls) {\n      hlsObj.on(window.Hls.Events.LEVEL_SWITCHED, () => updateHdBadge());\n      hlsObj.on(window.Hls.Events.MANIFEST_PARSED, () => {\n        if (state.menuOpen && state.menuPage === 'quality') renderSettingsMenu();\n      });\n      hlsObj.on(window.Hls.Events.ERROR, (_, data) => {\n        if (activeHls !== hlsObj) return;\n        if (data && data.fatal) {\n          addLog(`HLS fatal: ${data.type}/${data.details}`);\n          if (data.type === window.Hls.ErrorTypes.NETWORK_ERROR) {\n            failedUrls.add(cand.url);\n            const savedT = v.currentTime || 0;\n            const remaining = candidates.filter(c => !failedUrls.has(c.url));\n            if (remaining.length > 0) startRace(remaining, savedT, !v.paused);\n            else showFallback(`Ошибка HLS: ${data.details}`);\n          } else {\n            try { hlsObj.recoverMediaError(); } catch {}\n          }\n        }\n      });\n    }\n\n    if (Number.isFinite(seekTo) && seekTo > 0.3) {\n      try { v.currentTime = seekTo; } catch {}\n    }\n\n    updateTimeline();\n    updateVolumeUI();\n    updateHdBadge();\n    if (resumePlay) {\n      attemptPlay(v);\n    } else {\n      updatePlayIcon();\n      bigPlayBtn.classList.remove('visible');\n      hideSpinner();\n    }\n  }\n\n  function startRace(list, seekTo = 0, autoPlay = true, saveWinner = true) {\n    const gen = ++raceGen;\n    cancelAllProbes();\n    detachActiveVideo();\n    fallbackBox.classList.remove('visible');\n    loadStartTs = performance.now();\n    winnerAttemptNo = 0;\n\n    if (!list || list.length === 0) {\n      showFallback('Steam не вернул доступных ссылок на трейлер.');\n      return;\n    }\n\n    showSpinner('');\n    clearTimeout(hintTimer);\n    hintTimer = setTimeout(() => {\n      if (gen === raceGen && !activeVideo) {\n        showSpinner('Подключение к видеопотоку...');\n      }\n    }, 1100);\n\n    // Preload hls.js eagerly if any HLS candidate exists and native HLS is missing\n    const probeElTmp = document.createElement('video');\n    const nativeHls = !!probeElTmp.canPlayType('application/vnd.apple.mpegurl');\n    if (!nativeHls && list.some(c => c.kind === 'HLS')) {\n      loadHlsScript();\n    }\n\n    const MAX_CONCURRENT = 4;\n    const STAGGER_MS = 220;\n    let nextIdx = 0;\n    let settled = false;\n    let finishedCount = 0;\n\n    function finishRaceFail() {\n      if (gen !== raceGen || settled) return;\n      settled = true;\n      cancelAllProbes();\n      showFallback('Все видеопотоки недоступны или превысили таймаут.');\n    }\n\n    function onProbeWin(p, attemptNo) {\n      if (gen !== raceGen || settled) { destroyProbe(p); return; }\n      settled = true;\n      clearTimeout(staggerTimer);\n      clearTimeout(p.timer);\n      lastLoadMs = Math.round(performance.now() - loadStartTs);\n      winnerAttemptNo = attemptNo;\n\n      // Save winning signature so next video loads on attempt #1 immediately\n      if (saveWinner) lsSet(STORE_KEYS.winner, {\n        sig: p.cand.sig,\n        kind: p.cand.kind,\n        quality: p.cand.quality,\n        scheme: p.cand.scheme,\n        host: p.cand.host\n      });\n      addLog(`OK #${attemptNo} (${p.cand.label}, ${p.cand.host}) за ${lastLoadMs}мс`);\n\n      // Keep winner, destroy all other probes immediately\n      const winningEl = p.el;\n      const winningHls = p.hls;\n      const winningCand = p.cand;\n      activeProbes = activeProbes.filter(x => x !== p);\n      cancelAllProbes();\n\n      // Remove probe listeners before active binding\n      for (const [ev, fn] of p.evList) {\n        try { winningEl.removeEventListener(ev, fn); } catch {}\n      }\n      bindActiveVideo(winningEl, winningHls, winningCand, seekTo, autoPlay);\n      if (winningEl.readyState >= 2) {\n        hasFirstFrame = true;\n        posterImg.classList.remove('visible');\n        hideSpinner();\n      }\n      pokeControls();\n    }\n\n    function onProbeFail(p, reason) {\n      if (gen !== raceGen || settled || p.dead) return;\n      addLog(`fail #${p.attemptNo} (${p.cand.label}): ${reason}`);\n      destroyProbe(p);\n      activeProbes = activeProbes.filter(x => x !== p);\n      finishedCount++;\n      if (nextIdx < list.length) {\n        launchNext();\n      } else if (finishedCount >= list.length) {\n        finishRaceFail();\n      }\n    }\n\n    function launchNext() {\n      if (gen !== raceGen || settled) return;\n      if (nextIdx >= list.length) return;\n      if (activeProbes.length >= MAX_CONCURRENT) return;\n\n      const attemptNo = nextIdx + 1;\n      const cand = list[nextIdx++];\n      const el = document.createElement('video');\n      el.className = 'yt-video';\n      el.muted = true;\n      el.playsInline = true;\n      el.preload = 'metadata';\n      videoLayer.appendChild(el);\n\n      const p = { el, hls: null, cand, attemptNo, dead: false, timer: 0, evList: [] };\n      activeProbes.push(p);\n\n      function pOn(ev, fn) { el.addEventListener(ev, fn); p.evList.push([ev, fn]); }\n      pOn('loadedmetadata', () => onProbeWin(p, attemptNo));\n      pOn('canplay', () => onProbeWin(p, attemptNo));\n      pOn('error', () => {\n        const code = el.error ? el.error.code : '?';\n        onProbeFail(p, `media error=${code}`);\n      });\n\n      if (cand.kind === 'HLS' && !nativeHls) {\n        p.timer = setTimeout(() => onProbeFail(p, 'HLS timeout'), 6500);\n        loadHlsScript().then(ok => {\n          if (gen !== raceGen || settled || p.dead) return;\n          if (!ok || !window.Hls || !window.Hls.isSupported()) {\n            onProbeFail(p, 'hls.js недоступен');\n            return;\n          }\n          try {\n            const hls = new window.Hls({\n              enableWorker: false,\n              manifestLoadingTimeOut: 4500,\n              levelLoadingTimeOut: 4500,\n              fragLoadingTimeOut: 5500\n            });\n            p.hls = hls;\n            hls.on(window.Hls.Events.ERROR, (_, data) => {\n              if (data && data.fatal) onProbeFail(p, `HLS ${data.type}/${data.details}`);\n            });\n            hls.loadSource(cand.url);\n            hls.attachMedia(el);\n          } catch (e) {\n            onProbeFail(p, `HLS exc: ${e}`);\n          }\n        });\n      } else {\n        p.timer = setTimeout(() => onProbeFail(p, 'timeout'), 5000);\n        el.src = cand.url;\n        el.load();\n      }\n\n      // Stagger next concurrent probe if current hasn't won immediately\n      if (nextIdx < list.length && activeProbes.length < MAX_CONCURRENT) {\n        clearTimeout(staggerTimer);\n        staggerTimer = setTimeout(launchNext, STAGGER_MS);\n      }\n    }\n\n    launchNext();\n  }\n\n  // Controls interactions\n  function togglePlay() {\n    if (!activeVideo) return;\n    if (activeVideo.ended) {\n      activeVideo.currentTime = 0;\n      activeVideo.play().catch(() => {});\n      triggerBezel(ICONS.play);\n      return;\n    }\n    if (activeVideo.paused) {\n      activeVideo.play().catch(() => {});\n      triggerBezel(ICONS.play);\n    } else {\n      activeVideo.pause();\n      triggerBezel(ICONS.pause);\n    }\n    pokeControls();\n  }\n\n  function toggleMute() {\n    state.autoplayMutedFallback = false;\n    if (!activeVideo) {\n      state.muted = !state.muted;\n      lsSet(STORE_KEYS.muted, state.muted);\n      updateVolumeUI();\n      return;\n    }\n    if (activeVideo.muted || activeVideo.volume <= 0.001) {\n      if (activeVideo.volume <= 0.001) {\n        state.volume = 0.5;\n        activeVideo.volume = 0.5;\n        lsSet(STORE_KEYS.volume, 0.5);\n      }\n      state.muted = false;\n      activeVideo.muted = false;\n      triggerBezel(ICONS.volHigh);\n    } else {\n      state.muted = true;\n      activeVideo.muted = true;\n      triggerBezel(ICONS.volMute);\n    }\n    lsSet(STORE_KEYS.muted, state.muted);\n    updateVolumeUI();\n    pokeControls();\n  }\n\n  function setVolume(val) {\n    val = Math.min(1, Math.max(0, val));\n    state.volume = val;\n    state.muted = (val <= 0.001);\n    state.autoplayMutedFallback = false;\n    lsSet(STORE_KEYS.volume, val);\n    lsSet(STORE_KEYS.muted, state.muted);\n    if (activeVideo) {\n      activeVideo.volume = val;\n      activeVideo.muted = state.muted;\n    }\n    updateVolumeUI();\n  }\n\n  function seekBy(delta) {\n    if (!activeVideo || !Number.isFinite(activeVideo.duration)) return;\n    activeVideo.currentTime = Math.min(activeVideo.duration, Math.max(0, activeVideo.currentTime + delta));\n    updateTimeline();\n    const r = delta < 0 ? rippleLeft : rippleRight;\n    const t = delta < 0 ? document.getElementById('rippleLeftTxt') : document.getElementById('rippleRightTxt');\n    t.textContent = `${Math.abs(delta)} секунд`;\n    r.classList.add('show');\n    clearTimeout(r._tm);\n    r._tm = setTimeout(() => r.classList.remove('show'), 520);\n    pokeControls();\n  }\n\n  function toggleFullscreen() {\n    if (document.fullscreenElement) {\n      document.exitFullscreen().catch(() => {});\n    } else {\n      (player.requestFullscreen || document.documentElement.requestFullscreen).call(player).catch(() => {});\n    }\n  }\n\n  function openExternal() {\n    if (window.chrome && window.chrome.webview) {\n      window.chrome.webview.postMessage('open_external');\n    } else if (meta.fallback) {\n      window.open(meta.fallback, '_blank');\n    }\n  }\n\n  // Progress bar scrubbing\n  function progressFromEvent(e) {\n    const rect = progressWrap.getBoundingClientRect();\n    if (!rect.width) return 0;\n    return Math.min(1, Math.max(0, (e.clientX - rect.left) / rect.width));\n  }\n  progressWrap.addEventListener('pointermove', e => {\n    const frac = progressFromEvent(e);\n    hoverBar.style.width = `${frac * 100}%`;\n    seekTooltip.style.left = `${Math.min(Math.max(frac * 100, 4), 96)}%`;\n    if (activeVideo && Number.isFinite(activeVideo.duration)) {\n      seekTooltip.textContent = fmtTime(frac * activeVideo.duration);\n      if (state.scrubbing) {\n        activeVideo.currentTime = frac * activeVideo.duration;\n        playBar.style.width = `${frac * 100}%`;\n        scrubber.style.left = `${frac * 100}%`;\n        curTimeEl.textContent = fmtTime(activeVideo.currentTime);\n      }\n    }\n  });\n  progressWrap.addEventListener('pointerleave', () => {\n    if (!state.scrubbing) hoverBar.style.width = '0%';\n  });\n  progressWrap.addEventListener('pointerdown', e => {\n    if (e.button !== 0 || !activeVideo || !Number.isFinite(activeVideo.duration)) return;\n    state.scrubbing = true;\n    progressWrap.classList.add('dragging');\n    progressWrap.setPointerCapture(e.pointerId);\n    const frac = progressFromEvent(e);\n    activeVideo.currentTime = frac * activeVideo.duration;\n    updateTimeline();\n    pokeControls();\n  });\n  progressWrap.addEventListener('pointerup', e => {\n    if (!state.scrubbing) return;\n    state.scrubbing = false;\n    progressWrap.classList.remove('dragging');\n    try { progressWrap.releasePointerCapture(e.pointerId); } catch {}\n    hoverBar.style.width = '0%';\n    pokeControls();\n  });\n\n  // Volume dragging\n  function volFromEvent(e) {\n    const rect = volSlider.getBoundingClientRect();\n    if (!rect.width) return state.volume;\n    return Math.min(1, Math.max(0, (e.clientX - rect.left) / rect.width));\n  }\n  volSlider.addEventListener('pointerdown', e => {\n    if (e.button !== 0) return;\n    state.volDragging = true;\n    volArea.classList.add('active');\n    volSlider.setPointerCapture(e.pointerId);\n    setVolume(volFromEvent(e));\n    pokeControls();\n  });\n  volSlider.addEventListener('pointermove', e => {\n    if (!state.volDragging) return;\n    setVolume(volFromEvent(e));\n  });\n  volSlider.addEventListener('pointerup', e => {\n    if (!state.volDragging) return;\n    state.volDragging = false;\n    volArea.classList.remove('active');\n    try { volSlider.releasePointerCapture(e.pointerId); } catch {}\n    pokeControls();\n  });\n\n  // Wheel volume control\n  player.addEventListener('wheel', e => {\n    if (settingsMenu.contains(e.target) || errLog.contains(e.target)) return;\n    e.preventDefault();\n    const cur = activeVideo ? (activeVideo.muted ? 0 : activeVideo.volume) : state.volume;\n    setVolume(cur + (e.deltaY < 0 ? 0.05 : -0.05));\n    showToast(`Громкость: ${Math.round(state.volume * 100)}%`);\n    pokeControls();\n  }, { passive: false });\n\n  // Click & Double-click gesture layer\n  let clickTimer = 0;\n  gestureLayer.addEventListener('click', e => {\n    if (state.menuOpen) { closeSettingsMenu(); return; }\n    if (ctxMenu.classList.contains('open')) { closeCtxMenu(); return; }\n    if (clickTimer) { clearTimeout(clickTimer); clickTimer = 0; return; }\n    clickTimer = setTimeout(() => {\n      clickTimer = 0;\n      togglePlay();\n    }, 185);\n  });\n  gestureLayer.addEventListener('dblclick', e => {\n    if (clickTimer) { clearTimeout(clickTimer); clickTimer = 0; }\n    const rect = gestureLayer.getBoundingClientRect();\n    const x = (e.clientX - rect.left) / rect.width;\n    if (x < 0.30) seekBy(-10);\n    else if (x > 0.70) seekBy(10);\n    else toggleFullscreen();\n  });\n\n  // Settings menu rendering\n  function closeSettingsMenu() {\n    state.menuOpen = false;\n    settingsMenu.classList.remove('open');\n    settingsBtn.classList.remove('open');\n    pokeControls();\n  }\n  function getCurrentQualityLabel() {\n    if (state.qualityMode.startsWith('hls:') && activeHls && activeHls.levels) {\n      const idx = Number(state.qualityMode.split(':')[1]);\n      const lvl = activeHls.levels[idx];\n      if (lvl) return `${lvl.height}p`;\n    }\n    if (activeCand) return activeCand.label;\n    return 'Авто';\n  }\n  function renderSettingsMenu() {\n    if (state.menuPage === 'main') {\n      const rateLabel = state.rate === 1 ? 'Обычная' : String(state.rate);\n      settingsMenu.innerHTML = `\n        <div class=\"yt-menu-item\" data-act=\"go-speed\">\n          <div class=\"yt-menu-left\">${ICONS.speed}<span>Скорость воспроизведения</span></div>\n          <div class=\"yt-menu-val\"><span>${rateLabel}</span>${ICONS.chevR}</div>\n        </div>\n        <div class=\"yt-menu-item\" data-act=\"go-quality\">\n          <div class=\"yt-menu-left\">${ICONS.quality}<span>Качество</span></div>\n          <div class=\"yt-menu-val\"><span>${escHtml(getCurrentQualityLabel())}</span>${ICONS.chevR}</div>\n        </div>\n        <div class=\"yt-menu-item\" data-act=\"toggle-loop\">\n          <div class=\"yt-menu-left\">${ICONS.loop}<span>Повтор</span></div>\n          <div class=\"yt-switch ${state.loop ? 'on' : ''}\"></div>\n        </div>\n        <div class=\"yt-menu-item\" data-act=\"toggle-stats\">\n          <div class=\"yt-menu-left\">${ICONS.info}<span>Статистика для сисадминов</span></div>\n          <div class=\"yt-switch ${state.statsOpen ? 'on' : ''}\"></div>\n        </div>`;\n    } else if (state.menuPage === 'speed') {\n      const rates = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];\n      settingsMenu.innerHTML = `\n        <div class=\"yt-menu-head\" data-act=\"back\">${ICONS.chevL}<span>Скорость воспроизведения</span></div>\n        ${rates.map(r => `\n          <div class=\"yt-menu-item\" data-rate=\"${r}\">\n            <div class=\"yt-menu-left\">\n              <span class=\"yt-check\">${state.rate === r ? ICONS.check : ''}</span>\n              <span>${r === 1 ? 'Обычная' : r}</span>\n            </div>\n          </div>`).join('')}`;\n    } else if (state.menuPage === 'quality') {\n      let rows = `\n        <div class=\"yt-menu-item\" data-q=\"auto\">\n          <div class=\"yt-menu-left\">\n            <span class=\"yt-check\">${state.qualityMode === 'auto' ? ICONS.check : ''}</span>\n            <span>Авто (быстрый подбор)</span>\n          </div>\n        </div>`;\n      if (activeHls && activeHls.levels && activeHls.levels.length > 1) {\n        const sorted = activeHls.levels.map((l, i) => ({ h: l.height || 0, br: l.bitrate || 0, i }))\n          .sort((a, b) => b.h - a.h || b.br - a.br);\n        for (const l of sorted) {\n          const mode = `hls:${l.i}`;\n          rows += `\n            <div class=\"yt-menu-item\" data-q=\"${escHtml(mode)}\">\n              <div class=\"yt-menu-left\">\n                <span class=\"yt-check\">${state.qualityMode === mode ? ICONS.check : ''}</span>\n                <span>${l.h ? `${l.h}p` : `HLS ${l.i}`}${l.h >= 720 ? '<span class=\"yt-hd-tag\">HD</span>' : ''}</span>\n              </div>\n            </div>`;\n        }\n      }\n      const seenLabels = new Set();\n      for (const c of candidates) {\n        const key = `${c.label}|${c.scheme}`;\n        if (seenLabels.has(key)) continue;\n        seenLabels.add(key);\n        const mode = `cand:${c.url}`;\n        const checked = (state.qualityMode === mode) || (state.qualityMode === 'auto' && activeCand && activeCand.url === c.url);\n        rows += `\n          <div class=\"yt-menu-item\" data-q=\"${escHtml(mode)}\">\n            <div class=\"yt-menu-left\">\n              <span class=\"yt-check\">${checked && state.qualityMode !== 'auto' ? ICONS.check : ''}</span>\n              <span>${escHtml(c.label)}${c.isHd ? '<span class=\"yt-hd-tag\">HD</span>' : ''}</span>\n            </div>\n            <div class=\"yt-menu-val\"><span>${activeCand && activeCand.url === c.url ? 'актив.' : ''}</span></div>\n          </div>`;\n      }\n      settingsMenu.innerHTML = `<div class=\"yt-menu-head\" data-act=\"back\">${ICONS.chevL}<span>Качество</span></div>${rows}`;\n    }\n  }\n\n  settingsMenu.addEventListener('click', e => {\n    const item = e.target.closest('[data-act],[data-rate],[data-q]');\n    if (!item) return;\n    const act = item.dataset.act;\n    if (act === 'go-speed') { state.menuPage = 'speed'; renderSettingsMenu(); return; }\n    if (act === 'go-quality') { state.menuPage = 'quality'; renderSettingsMenu(); return; }\n    if (act === 'back') { state.menuPage = 'main'; renderSettingsMenu(); return; }\n    if (act === 'toggle-loop') {\n      state.loop = !state.loop;\n      lsSet(STORE_KEYS.loop, state.loop);\n      if (activeVideo) activeVideo.loop = state.loop;\n      renderSettingsMenu();\n      showToast(state.loop ? 'Повтор включён' : 'Повтор выключен');\n      return;\n    }\n    if (act === 'toggle-stats') {\n      toggleStats(!state.statsOpen);\n      renderSettingsMenu();\n      return;\n    }\n    if (item.dataset.rate !== undefined) {\n      state.rate = Number(item.dataset.rate) || 1;\n      if (activeVideo) activeVideo.playbackRate = state.rate;\n      closeSettingsMenu();\n      showToast(`Скорость: ${state.rate === 1 ? 'Обычная' : state.rate + 'x'}`);\n      return;\n    }\n    if (item.dataset.q !== undefined) {\n      const q = item.dataset.q;\n      state.qualityMode = q;\n      closeSettingsMenu();\n      if (q === 'auto') {\n        if (activeHls) activeHls.currentLevel = -1;\n        else { failedUrls.clear(); startRace(candidates, activeVideo ? activeVideo.currentTime : 0, activeVideo ? !activeVideo.paused : true); }\n        showToast('Качество: Авто');\n      } else if (q.startsWith('hls:') && activeHls) {\n        const idx = Number(q.split(':')[1]);\n        activeHls.currentLevel = idx;\n        updateHdBadge();\n        showToast(`Качество: ${getCurrentQualityLabel()}`);\n      } else if (q.startsWith('cand:')) {\n        const url = q.slice(5);\n        const found = candidates.find(c => c.url === url);\n        if (found) {\n          const curT = activeVideo ? activeVideo.currentTime : 0;\n          const wasPlaying = activeVideo ? !activeVideo.paused : true;\n          startRace([found], curT, wasPlaying, false);\n          showToast(`Поток: ${found.label}`);\n        }\n      }\n    }\n  });\n\n  // Stats for nerds\n  function updateStats() {\n    if (!state.statsOpen) return;\n    const v = activeVideo;\n    const res = v && v.videoWidth ? `${v.videoWidth}x${v.videoHeight}` : '—';\n    let bufSec = 0;\n    if (v && v.buffered && v.buffered.length) {\n      for (let i = 0; i < v.buffered.length; i++) {\n        if (v.buffered.start(i) <= v.currentTime + 0.5) bufSec = Math.max(bufSec, v.buffered.end(i) - v.currentTime);\n      }\n    }\n    let dropped = '—';\n    if (v && typeof v.getVideoPlaybackQuality === 'function') {\n      const q = v.getVideoPlaybackQuality();\n      dropped = `${q.droppedVideoFrames} / ${q.totalVideoFrames}`;\n    }\n    statsBody.textContent =\n      `Format:     ${activeCand ? activeCand.label : '—'}\\n` +\n      `Host:       ${activeCand ? activeCand.host : '—'}\\n` +\n      `Resolution: ${res}  (speed ${state.rate}x)\\n` +\n      `Connect:    ${lastLoadMs ? `${lastLoadMs} ms (probe #${winnerAttemptNo}/${candidates.length})` : '—'}\\n` +\n      `Buffer:     ${bufSec.toFixed(1)} s\\n` +\n      `Dropped:    ${dropped}\\n` +\n      `Volume:     ${Math.round((v ? v.volume : state.volume) * 100)}%${(v ? v.muted : state.muted) ? ' (muted)' : ''}`;\n  }\n  function toggleStats(on) {\n    state.statsOpen = !!on;\n    statsPanel.classList.toggle('visible', state.statsOpen);\n    clearInterval(statsTimer);\n    if (state.statsOpen) {\n      updateStats();\n      statsTimer = setInterval(updateStats, 500);\n    }\n  }\n  statsClose.addEventListener('click', () => toggleStats(false));\n\n  // Context menu\n  function closeCtxMenu() { ctxMenu.classList.remove('open'); }\n  player.addEventListener('contextmenu', e => {\n    e.preventDefault();\n    ctxMenu.innerHTML = `\n      <div class=\"yt-ctx-item\" data-ctx=\"loop\"><span>Повтор</span><span>${state.loop ? '✓' : ''}</span></div>\n      <div class=\"yt-ctx-item\" data-ctx=\"copy\"><span>Скопировать URL потока</span></div>\n      <div class=\"yt-ctx-item\" data-ctx=\"ext\"><span>Открыть в Steam / браузере</span></div>\n      <div class=\"yt-ctx-sep\"></div>\n      <div class=\"yt-ctx-item\" data-ctx=\"reload\"><span>Переподключить поток</span></div>\n      <div class=\"yt-ctx-item\" data-ctx=\"stats\"><span>Статистика для сисадминов</span></div>`;\n    ctxMenu.classList.add('open');\n    const mw = 230, mh = 180;\n    ctxMenu.style.left = `${Math.min(e.clientX, window.innerWidth - mw)}px`;\n    ctxMenu.style.top = `${Math.min(e.clientY, window.innerHeight - mh)}px`;\n  });\n  ctxMenu.addEventListener('click', e => {\n    const it = e.target.closest('[data-ctx]');\n    if (!it) return;\n    const act = it.dataset.ctx;\n    closeCtxMenu();\n    if (act === 'loop') {\n      state.loop = !state.loop;\n      lsSet(STORE_KEYS.loop, state.loop);\n      if (activeVideo) activeVideo.loop = state.loop;\n      showToast(state.loop ? 'Повтор включён' : 'Повтор выключен');\n    } else if (act === 'copy' && activeCand) {\n      navigator.clipboard?.writeText(activeCand.url).then(() => showToast('URL скопирован')).catch(() => showToast('Не удалось скопировать'));\n    } else if (act === 'ext') {\n      openExternal();\n    } else if (act === 'reload') {\n      failedUrls.clear();\n      state.qualityMode = 'auto';\n      startRace(candidates, 0, true);\n    } else if (act === 'stats') {\n      toggleStats(!state.statsOpen);\n    }\n  });\n\n  // Buttons wiring\n  playBtn.addEventListener('click', togglePlay);\n  bigPlayBtn.addEventListener('click', togglePlay);\n  muteBtn.addEventListener('click', toggleMute);\n  unmutePill.addEventListener('click', () => {\n    state.muted = false;\n    state.autoplayMutedFallback = false;\n    lsSet(STORE_KEYS.muted, false);\n    if (activeVideo) { activeVideo.muted = false; if (activeVideo.volume < 0.05) activeVideo.volume = 0.7; }\n    updateVolumeUI();\n    triggerBezel(ICONS.volHigh);\n  });\n  settingsBtn.addEventListener('click', e => {\n    e.stopPropagation();\n    closeCtxMenu();\n    if (state.menuOpen) { closeSettingsMenu(); }\n    else {\n      state.menuOpen = true;\n      state.menuPage = 'main';\n      renderSettingsMenu();\n      settingsMenu.classList.add('open');\n      settingsBtn.classList.add('open');\n      setControlsVisible(true);\n      clearTimeout(hideCtrlTimer);\n    }\n  });\n  pipBtn.addEventListener('click', () => {\n    if (!activeVideo) return;\n    if (document.pictureInPictureElement) document.exitPictureInPicture().catch(() => {});\n    else activeVideo.requestPictureInPicture?.().catch(() => showToast('PiP недоступен'));\n  });\n  fitBtn.addEventListener('click', () => {\n    state.fill = !state.fill;\n    lsSet(STORE_KEYS.fill, state.fill);\n    player.classList.toggle('fill-mode', state.fill);\n    showToast(state.fill ? 'Режим: Заполнение' : 'Режим: По размеру');\n  });\n  fsBtn.addEventListener('click', toggleFullscreen);\n  openExtTopBtn.addEventListener('click', openExternal);\n  openExtErrBtn.addEventListener('click', openExternal);\n  retryBtn.addEventListener('click', () => {\n    logs.length = 0;\n    failedUrls.clear();\n    state.qualityMode = 'auto';\n    startRace(candidates, 0, true);\n  });\n  toggleLogBtn.addEventListener('click', () => { errLog.classList.toggle('visible'); });\n\n  document.addEventListener('fullscreenchange', updateFsIcon);\n  document.addEventListener('click', e => {\n    if (state.menuOpen && !settingsMenu.contains(e.target) && !settingsBtn.contains(e.target)) closeSettingsMenu();\n    if (ctxMenu.classList.contains('open') && !ctxMenu.contains(e.target)) closeCtxMenu();\n  });\n\n  // Auto-hide controls on mouse inactivity\n  player.addEventListener('mousemove', pokeControls);\n  player.addEventListener('mouseleave', () => { if (!state.menuOpen && !state.scrubbing) setControlsVisible(false); });\n\n  // YouTube keyboard shortcuts\n  window.addEventListener('keydown', e => {\n    if (e.ctrlKey || e.altKey || e.metaKey) return;\n    const k = e.key.toLowerCase();\n    if (k === ' ' || k === 'k') { e.preventDefault(); togglePlay(); }\n    else if (k === 'm') { e.preventDefault(); toggleMute(); }\n    else if (k === 'f') { e.preventDefault(); toggleFullscreen(); }\n    else if (k === 'j') { e.preventDefault(); seekBy(-10); }\n    else if (k === 'l') { e.preventDefault(); seekBy(10); }\n    else if (k === 'arrowleft') { e.preventDefault(); seekBy(-5); }\n    else if (k === 'arrowright') { e.preventDefault(); seekBy(5); }\n    else if (k === 'arrowup') {\n      e.preventDefault();\n      setVolume((activeVideo ? activeVideo.volume : state.volume) + 0.05);\n      showToast(`Громкость: ${Math.round(state.volume * 100)}%`);\n      pokeControls();\n    }\n    else if (k === 'arrowdown') {\n      e.preventDefault();\n      setVolume((activeVideo ? activeVideo.volume : state.volume) - 0.05);\n      showToast(`Громкость: ${Math.round(state.volume * 100)}%`);\n      pokeControls();\n    }\n    else if (k >= '0' && k <= '9' && activeVideo && Number.isFinite(activeVideo.duration)) {\n      e.preventDefault();\n      activeVideo.currentTime = activeVideo.duration * (Number(k) / 10);\n      updateTimeline();\n      pokeControls();\n    }\n    else if (k === 'escape') {\n      if (state.menuOpen) closeSettingsMenu();\n      else if (ctxMenu.classList.contains('open')) closeCtxMenu();\n      else if (state.statsOpen) toggleStats(false);\n    }\n    else if (e.key === '>' && activeVideo) {\n      state.rate = Math.min(2, +(state.rate + 0.25).toFixed(2));\n      activeVideo.playbackRate = state.rate;\n      showToast(`Скорость: ${state.rate}x`);\n    }\n    else if (e.key === '<' && activeVideo) {\n      state.rate = Math.max(0.25, +(state.rate - 0.25).toFixed(2));\n      activeVideo.playbackRate = state.rate;\n      showToast(`Скорость: ${state.rate}x`);\n    }\n    else if (k === ',' && activeVideo && activeVideo.paused) {\n      activeVideo.currentTime = Math.max(0, activeVideo.currentTime - 1 / 30);\n    }\n    else if (k === '.' && activeVideo && activeVideo.paused) {\n      activeVideo.currentTime = Math.min(activeVideo.duration || 0, activeVideo.currentTime + 1 / 30);\n    }\n  });\n\n  window.addEventListener('error', e => { addLog(`JS: ${e.message || e}`); });\n\n  // Init\n  updatePlayIcon();\n  updateVolumeUI();\n  updateFsIcon();\n  startRace(candidates, 0, true);\n})();\n</script>\n</body>\n</html>";

        private void AnyOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            bool overlayOpen =
                (SettingsOverlay?.Visibility == Visibility.Visible) ||
                (UpdateOverlay?.Visibility == Visibility.Visible) ||
                (AchievementDetailOverlay?.Visibility == Visibility.Visible);

            var webVis = overlayOpen ? Visibility.Hidden : Visibility.Visible;

            if (DiscussionsWebView != null)
                DiscussionsWebView.Visibility = webVis;

            if (FindName("ReleaseVideoWebView") is UIElement videoView)
                videoView.Visibility = webVis;
        }

        private static string BuildReleaseVideoPlayerHtml(string videoUrl, string fallbackUrl = "")
            => BuildReleaseVideoPlayerHtml(string.IsNullOrWhiteSpace(videoUrl) ? Array.Empty<string>() : new[] { videoUrl }, fallbackUrl, "", "");

        private static string BuildReleaseVideoPlayerHtml(IEnumerable<string> videoUrls, string fallbackUrl = "", string title = "", string posterUrl = "")
        {
            var cleanUrls = videoUrls
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (cleanUrls.Length == 0)
                return FallbackVideoHtml;

            string p = System.IO.Path.Combine(AppContext.BaseDirectory, "ReleaseVideoPlayer.html");
            string tpl = File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : EmbeddedPlayerHtmlTemplate;
            if (!tpl.Contains("__VIDEO_URL_JSON__", StringComparison.Ordinal))
                tpl = EmbeddedPlayerHtmlTemplate;

            string metaJson = JsonSerializer.Serialize(new
            {
                title = title ?? "",
                poster = posterUrl ?? "",
                fallback = fallbackUrl ?? ""
            });

            return tpl
                .Replace("__VIDEO_URL_JSON__", JsonSerializer.Serialize(cleanUrls))
                .Replace("__FALLBACK_URL_JSON__", JsonSerializer.Serialize(fallbackUrl ?? ""))
                .Replace("/*__VIDEO_META_JSON__*/null", metaJson);
        }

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
                        try
                        {
                            string msg = args.TryGetWebMessageAsString();
                            if (msg == "open_external")
                            {
                                uint id = _activeVideoAppId;
                                if (id != 0)
                                {
                                    string url = _settings.OpenLinksInSteam
                                        ? $"steam://store/{id}"
                                        : $"https://store.steampowered.com/app/{id}/";
                                    Dispatcher.BeginInvoke(() => OpenSteamOrWebUrl(url));
                                }
                            }
                        }
                        catch { }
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

        enum TrailerSourceKind { DirectVideo, YouTubeEmbed, None }
        private sealed record CachedVideoInfo(string Title, TrailerSourceKind Kind, string[] Candidates, string PosterUrl, DateTimeOffset ExpiresAt);

        private readonly System.Collections.Concurrent.ConcurrentDictionary<uint, CachedVideoInfo> _videoCache = new();
        private readonly SemaphoreSlim _videoPrefetchGate = new(3, 3);
        private CancellationTokenSource? _prefetchCts;

        private void PrefetchReleaseVideos(IEnumerable<uint> appIds)
        {
            _prefetchCts?.Cancel();
            _prefetchCts?.Dispose();
            _prefetchCts = new CancellationTokenSource();
            var ct = _prefetchCts.Token;

            var targets = appIds
                .Where(id => id != 0)
                .Distinct()
                .Take(6)
                .ToArray();

            _ = Task.Run(async () =>
            {
                foreach (uint appId in targets)
                {
                    if (ct.IsCancellationRequested) break;
                    if (_videoCache.TryGetValue(appId, out var existing) && existing.ExpiresAt > DateTimeOffset.UtcNow)
                        continue;

                    try
                    {
                        await _videoPrefetchGate.WaitAsync(ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { break; }

                    try
                    {
                        var info = await FetchVideoInfoAsync(appId, ct).ConfigureAwait(false);
                        if (info != null)
                            _videoCache[appId] = info;
                    }
                    catch { }
                    finally
                    {
                        _videoPrefetchGate.Release();
                    }
                }
            }, ct);
        }

        private async Task<CachedVideoInfo?> FetchVideoInfoAsync(uint appId, CancellationToken ct)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(TimeSpan.FromSeconds(8));

            string? movieName = null;
            string posterUrl = "";
            var mp4Max = new List<string>();
            var mp4Low = new List<string>();
            var webmMax = new List<string>();
            var webmLow = new List<string>();
            var hlsList = new List<string>();

            foreach (string lang in new[] { "russian", "english" })
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=movies&l={lang}";
                JsonDocument doc;
                try
                {
                    string json = await _iconHttpClient.GetStringAsync(url, linked.Token).ConfigureAwait(false);
                    doc = JsonDocument.Parse(json);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    continue;
                }

                using (doc)
                {
                    if (!doc.RootElement.TryGetProperty(appId.ToString(), out var entry) ||
                        entry.ValueKind != JsonValueKind.Object ||
                        !entry.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True ||
                        !entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
                        !data.TryGetProperty("movies", out var movies) || movies.ValueKind != JsonValueKind.Array ||
                        movies.GetArrayLength() == 0)
                        continue;

                    foreach (var movie in movies.EnumerateArray())
                    {
                        if (movie.ValueKind != JsonValueKind.Object) continue;
                        if (string.IsNullOrWhiteSpace(movieName) &&
                            movie.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                            movieName = n.GetString();

                        if (string.IsNullOrWhiteSpace(posterUrl) &&
                            movie.TryGetProperty("thumbnail", out var th) && th.ValueKind == JsonValueKind.String)
                            posterUrl = th.GetString() ?? "";

                        if (movie.TryGetProperty("mp4", out var mp4) && mp4.ValueKind == JsonValueKind.Object)
                        {
                            if (mp4.TryGetProperty("max", out var m) && m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString()))
                                mp4Max.Add(m.GetString()!);
                            if (mp4.TryGetProperty("480", out var l) && l.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(l.GetString()))
                                mp4Low.Add(l.GetString()!);
                        }

                        if (movie.TryGetProperty("webm", out var webm) && webm.ValueKind == JsonValueKind.Object)
                        {
                            if (webm.TryGetProperty("max", out var wm) && wm.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(wm.GetString()))
                                webmMax.Add(wm.GetString()!);
                            if (webm.TryGetProperty("480", out var wl) && wl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(wl.GetString()))
                                webmLow.Add(wl.GetString()!);
                        }

                        if (movie.TryGetProperty("hls_h264", out var hls) && hls.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(hls.GetString()))
                            hlsList.Add(hls.GetString()!);

                        if (mp4Max.Count > 0 || mp4Low.Count > 0 || webmMax.Count > 0 || hlsList.Count > 0)
                            break;
                    }
                }

                var list = mp4Max
                    .Concat(webmMax)
                    .Concat(hlsList)
                    .Concat(mp4Low)
                    .Concat(webmLow)
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (list.Length > 0)
                    return new CachedVideoInfo(movieName ?? $"AppID {appId}", TrailerSourceKind.DirectVideo, list, posterUrl, DateTimeOffset.UtcNow.AddMinutes(30));
            }

            return null;
        }

        private async Task OpenOfficialReleaseVideoInsideAreaAsync(bool forceReload = false)
        {
            if (FindName("ReleaseVideoWebView") is not Microsoft.Web.WebView2.Wpf.WebView2 videoView)
                return;

            var titleBlock = FindName("VideoTitleText") as TextBlock;

            uint appId = GetSelectedGameAppId();
            if (appId == 0)
                return;

            if (!forceReload && _loadedVideoAppId == appId && _releaseVideoWebViewReady && videoView.CoreWebView2 != null)
            {
                try
                {
                    _ = videoView.ExecuteScriptAsync(
                        "document.querySelectorAll('video.active').forEach(v => { if (v.paused && v.readyState >= 2) v.play().catch(() => {}); });");
                }
                catch { }
                return;
            }

            _videoLoadCts?.Cancel();
            _videoLoadCts?.Dispose();
            _videoLoadCts = new CancellationTokenSource();
            var ct = _videoLoadCts.Token;
            int loadGen = Interlocked.Increment(ref _videoLoadGen);
            _activeVideoAppId = appId;

            try
            {
                CachedVideoInfo? cached = null;
                Task<CachedVideoInfo?>? fetchTask = null;

                if (_videoCache.TryGetValue(appId, out var c) &&
                    c.ExpiresAt > DateTimeOffset.UtcNow &&
                    c.Candidates.Length > 0)
                {
                    cached = c;
                }
                else
                {
                    fetchTask = FetchVideoInfoAsync(appId, ct);
                    _ = fetchTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                }

                await EnsureReleaseVideoWebViewAsync(videoView, ct);

                if (cached == null && fetchTask != null)
                {
                    var fetched = await fetchTask;
                    if (fetched != null && fetched.Candidates.Length > 0)
                    {
                        _videoCache[appId] = fetched;
                        cached = fetched;
                    }
                }

                if (ct.IsCancellationRequested || loadGen != _videoLoadGen || _activeVideoAppId != appId)
                    return;

                if (cached == null || cached.Candidates.Length == 0)
                {
                    _loadedVideoAppId = 0;
                    videoView.NavigateToString(FallbackVideoHtml);
                    return;
                }

                _loadedVideoAppId = appId;

                if (titleBlock != null && !string.IsNullOrWhiteSpace(cached.Title))
                    titleBlock.Text = "Официальный трейлер";

                string fallbackUrl = _settings.OpenLinksInSteam
                    ? $"steam://store/{appId}"
                    : $"https://store.steampowered.com/app/{appId}/";

                string html = BuildReleaseVideoPlayerHtml(cached.Candidates, fallbackUrl, cached.Title, cached.PosterUrl);
                videoView.NavigateToString(html);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (loadGen == _videoLoadGen && _activeVideoAppId == appId)
                {
                    _loadedVideoAppId = 0;
                    videoView.NavigateToString(FallbackVideoHtml);
                }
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
        userDataFolder: userDataDir,
        options: new CoreWebView2EnvironmentOptions
        {
            AdditionalBrowserArguments = "--enable-gpu-rasterization --enable-zero-copy --ignore-gpu-blocklist"
        });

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
                if (!_discussionsWebViewReady)
                {
                    var env = await GetSharedWebViewEnvAsync();
                    await DiscussionsWebView.EnsureCoreWebView2Async(env);
        WebView2Optimizer.AttachDiscussionsFastMode(DiscussionsWebView.CoreWebView2, _tabSettings);
                    _discussionsWebViewReady = true;
                }

                if (DiscussionsWebView.CoreWebView2 != null &&
                    DiscussionsWebView.Source?.AbsoluteUri != url)
                {
                    DiscussionsWebView.Source = new Uri(url);
                }
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                _discussionsWebViewReady = false;
                ShowToast("Встроенные обсуждения недоступны, открываю в браузере", isError: true);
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

        private void BtnOpenDiscussions_Click(object sender, RoutedEventArgs e)
        { if (TabDiscussions != null) { TabDiscussions.IsChecked = true; } _ = OpenDiscussionsInsideAreaAsync(); }

        private bool MatchesAchievementFilter(AchievementItem item)
        {
            if (!IsSteamConnectedToCurrentGame() && item.IsHidden)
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

            string q = AchSearchBox?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
            if (string.IsNullOrEmpty(q)) return true;

            return (item.Name?.ToLowerInvariant().Contains(q) ?? false)
                || (item.Description?.ToLowerInvariant().Contains(q) ?? false)
                || (item.Id?.ToLowerInvariant().Contains(q) ?? false);
        }

        private void RefreshPinnedAchievementBar()
        {
            if (FindName("PinnedAchievementBar") is not FrameworkElement bar) return;

            var pinned = _achievements.FirstOrDefault(a => a.IsPinned);
            _pinnedBarAchievement = pinned;

            if (pinned == null)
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
                OpenAchievementDetails(_pinnedBarAchievement);
        }

        private void RebuildDisplayedAchievements(bool resetScroll = false)
        {
            if (AchievementsList == null) return;

            List<AchievementItem> sorted = _achievements.Where(MatchesAchievementFilter).ToList();

            bool pinToTop = _settings.PinAchievementsToTopOfList;

            IOrderedEnumerable<AchievementItem> baseOrder = pinToTop
                ? sorted.OrderByDescending(i => i.IsPinned)
                : sorted.OrderByDescending(i => false);

            sorted = _achSortMode switch
            {
                "UnlockTimeDesc" => baseOrder.ThenByDescending(i => i.UnlockTime ?? DateTime.MinValue).ToList(),
                "RarityAsc" => baseOrder.ThenBy(i => i.RarityPercent ?? double.MaxValue).ToList(),
                "RarityDesc" => baseOrder.ThenByDescending(i => i.RarityPercent ?? double.MinValue).ToList(),
                "NameAsc" => baseOrder.ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                _ => baseOrder.ToList()
            };

            if (!ReferenceEquals(AchievementsList.ItemsSource, _displayedAchievements))
                AchievementsList.ItemsSource = _displayedAchievements;

            _displayedAchievements.Clear();
            foreach (var item in sorted)
                _displayedAchievements.Add(item);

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
                ShowToast("Выделите строки достижений или нажмите «Выбрать видимые»", isError: true);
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
            if (_lastSelectedAppId != 0 && SteamClient.IsValid && _connectedAppId == _lastSelectedAppId)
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
                MessageBox.Show($"Не удалось открыть ссылку: {ex.Message}");
            }
        }

        private static bool? TryCheckSteamworksSubscription(uint appId)
        {
            try
            {
                if (!SteamClient.IsValid) return null;
                var method = typeof(SteamApps).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                    .FirstOrDefault(m => m.Name is "IsSubscribedToApp" or "IsSubscribedApp" or "BIsSubscribedApp");
                if (method == null || method.GetParameters().Length != 1) return null;
                var pType = method.GetParameters()[0].ParameterType;

                object? arg = null;
                if (pType == typeof(uint))
                {
                    arg = appId;
                }
                else
                {
                    var implicitConversion = pType
                        .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                        .FirstOrDefault(m =>
                            m.Name == "op_Implicit" &&
                            m.ReturnType == pType &&
                            m.GetParameters() is { Length: 1 } parameters &&
                            parameters[0].ParameterType == typeof(uint));

                    if (implicitConversion != null)
                        arg = implicitConversion.Invoke(null, new object[] { appId });
                }

                if (arg == null) return null;
                return method.Invoke(null, new[] { arg }) is bool result ? result : null;
            }
            catch (Exception ex) { LogCrash(ex); return null; }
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
            catch (Exception ex) { LogCrash(ex); return new LicenseCheckResult(true, "Проверка пропущена"); }
        }

        private static void ApplyLicenseToGame(SteamGame game, LicenseCheckResult result)
        {
            var propHasLicense = game.GetType().GetProperty("HasLicense");
            if (propHasLicense != null && propHasLicense.CanWrite) propHasLicense.SetValue(game, result.HasLicense);
            var propReason = game.GetType().GetProperty("LicenseReason");
            if (propReason != null && propReason.CanWrite) propReason.SetValue(game, result.Reason);
        }

        private async Task EvaluateGamesLicensesAsync(IReadOnlyList<SteamGame> games, CancellationToken ct)
        {
            if (games.Count == 0) return;
            using var throttler = new SemaphoreSlim(2);
            foreach (var game in games)
            {
                if (ct.IsCancellationRequested) return;
                await throttler.WaitAsync(ct);
                try
                {
                    var result = await Task.Run(() => CheckGameLicenseCached(game.AppId), ct);
                    _licenseCache[game.AppId] = result;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (!ct.IsCancellationRequested) ApplyLicenseToGame(game, result);
                    }, DispatcherPriority.Background);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { LogCrash(ex); }
                finally { throttler.Release(); }
            }
        }

        private void RefreshCurrentGameLicenseState()
        {
            if (_currentGame == null) { _currentGameHasLicense = false; return; }
            uint appId = _currentGame.AppId;
            if (SteamClient.IsValid && _connectedAppId == appId)
            {
                try
                {
                    if (SteamApps.IsSubscribedFromFamilySharing)
                    {
                        _currentGame.IsFromOtherAccount = true;
                        UpdateFilterCounters(_allGames);
                        _currentGameHasLicense = true;
                        ApplyLicenseToGame(_currentGame, new LicenseCheckResult(true, "Доступ через семейную библиотеку Steam"));
                        _licenseCache[appId] = new LicenseCheckResult(true, "Доступ через семейную библиотеку Steam");
                        return;
                    }
                    if (SteamApps.IsSubscribed)
                    {
                        _currentGame.IsFromOtherAccount = false;
                        _currentGameHasLicense = true;
                        ApplyLicenseToGame(_currentGame, new LicenseCheckResult(true, "Лицензия подтверждена Steam"));
                        _licenseCache[appId] = new LicenseCheckResult(true, "Лицензия подтверждена Steam");
                        return;
                    }
                }
                catch (Exception ex) { LogCrash(ex); }
            }

            bool? apiOwned = (_connectedAppId == appId) ? TryCheckSteamworksSubscription(appId) : null;
            if (apiOwned.HasValue)
            {
                _currentGameHasLicense = apiOwned.Value;
                ApplyLicenseToGame(_currentGame, new LicenseCheckResult(apiOwned.Value, apiOwned.Value ? "Steamworks" : "Нет подписки"));
                return;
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
                if (StatusText != null) StatusText.Text = "Нельзя запустить: на текущем аккаунте нет лицензии этой игры.";
                ShowToast("Нельзя запустить: нет лицензии", isError: true);
                return;
            }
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
            SteamClient.IsValid &&
            _connectedAppId != 0 &&
            _connectedAppId == _currentGame.AppId &&
            _lastSelectedAppId == _currentGame.AppId;

        private void UpdateConnectionButtonsState()
        {
            bool hasGame = _currentGame != null;
            bool isConnected = hasGame && SteamClient.IsValid && _connectedAppId == _currentGame!.AppId;

            if (!hasGame) _currentGameHasLicense = false;
            else if (_licenseCache.TryGetValue(_currentGame!.AppId, out var cachedLicense)) _currentGameHasLicense = cachedLicense.HasLicense;
            else _currentGameHasLicense = true;

            bool canLaunch = hasGame && _currentGameHasLicense;
            string launchLabel = !hasGame || _currentGameHasLicense ? "Запустить игру" : "Нельзя запустить";

            if (FindName("MenuConnectGame") is MenuItem connectItem)
            {
                connectItem.IsEnabled = hasGame;
                connectItem.IsCheckable = true;
                connectItem.IsChecked = isConnected;
                connectItem.Header = _isConnectingSteam
                    ? "Отменить подключение"
                    : (isConnected
                        ? "✓ Подключено к игре (закрытие через Steam вызовет вылет)"
                        : "Подключиться к игре (закрытие через Steam вызовет вылет)");
            }
            if (FindName("MenuLaunchManual") is MenuItem launchItem) { launchItem.IsEnabled = canLaunch; launchItem.Header = launchLabel; }
            if (FindName("BtnDiscussionsTop") is Button discussionsBtn) discussionsBtn.IsEnabled = hasGame;
            if (FindName("BtnConnectGame") is Button connectBtn)
            {
                connectBtn.IsEnabled = hasGame;
                connectBtn.Content = _isConnectingSteam ? "Отменить подключение" : (isConnected ? "Отключиться от игры" : "Подключиться к игре");
            }
            if (FindName("BtnLaunchManual") is Button launchBtn) { launchBtn.IsEnabled = canLaunch; launchBtn.Content = launchLabel; }
            if (hasGame && !_currentGameHasLicense && StatusText != null) StatusText.Text = "Нельзя запустить: нет лицензии на текущем аккаунте.";
        }

        private void StartSteamCallbackPump()
        {
            if (_steamCallbackTimer == null)
            {
                _steamCallbackTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(16)
                };
                _steamCallbackTimer.Tick += (_, _) =>
                {
                    if (!SteamClient.IsValid) return;
                    try
                    {
                        SteamClient.RunCallbacks();
                    }
                    catch (Exception ex)
                    {
                        LogCrash(ex);
                        _steamCallbackTimer?.Stop();
                        if (StatusText != null)
                            StatusText.Text = $"Ошибка обработки Steam callbacks: {ex.Message}";
                    }
                };
            }

            if (!_steamCallbackTimer.IsEnabled)
                _steamCallbackTimer.Start();
        }

        private void StopSteamCallbackPump()
        {
            _steamCallbackTimer?.Stop();
        }

        private static string? ResolveGameInstallDirectory(uint appId)
        {
            if (appId == 0)
                return null;

            string? manifestPath = TryResolveInstallDirectoryFromAllSteamLibraries(appId);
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

        private static string? TryResolveInstallDirectoryFromAllSteamLibraries(uint appId)
        {
            try
            {
                var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                void AddSteamRoot(string? candidate)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                        return;

                    try
                    {
                        string full = System.IO.Path.GetFullPath(candidate.Trim().Trim('"'));
                        if (System.IO.Path.GetFileName(full).Equals("steamapps", StringComparison.OrdinalIgnoreCase))
                            full = Directory.GetParent(full)?.FullName ?? full;

                        if (Directory.Exists(full))
                            steamRoots.Add(full);
                    }
                    catch { }
                }

                try { AddSteamRoot(SteamGameLoader.GetSteamPath()); }
                catch { }

                foreach (var view in new[]
                         {
                     Microsoft.Win32.RegistryView.Registry64,
                     Microsoft.Win32.RegistryView.Registry32
                 })
                {
                    try
                    {
                        using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(
                            Microsoft.Win32.RegistryHive.CurrentUser, view);
                        using var steamKey = baseKey.OpenSubKey(@"Software\Valve\Steam");

                        AddSteamRoot(steamKey?.GetValue("SteamPath")?.ToString());
                        AddSteamRoot(steamKey?.GetValue("InstallPath")?.ToString());
                    }
                    catch { }
                }

                try
                {
                    foreach (var process in System.Diagnostics.Process.GetProcessesByName("steam"))
                    {
                        using (process)
                        {
                            try
                            {
                                string? exePath = process.MainModule?.FileName;
                                if (!string.IsNullOrWhiteSpace(exePath))
                                    AddSteamRoot(System.IO.Path.GetDirectoryName(exePath));
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                AddSteamRoot(System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
                AddSteamRoot(System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));

                var steamAppsDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string steamRoot in steamRoots)
                {
                    string mainSteamApps = System.IO.Path.GetFullPath(System.IO.Path.Combine(steamRoot, "steamapps"));
                    if (Directory.Exists(mainSteamApps))
                        steamAppsDirectories.Add(mainSteamApps);

                    string libraryFoldersFile = System.IO.Path.Combine(mainSteamApps, "libraryfolders.vdf");
                    if (!File.Exists(libraryFoldersFile))
                        continue;

                    try
                    {
                        string vdf = File.ReadAllText(libraryFoldersFile);
                        foreach (System.Text.RegularExpressions.Match match in
                                 System.Text.RegularExpressions.Regex.Matches(
                                     vdf, @"""path""\s+""([^""]+)"""))
                        {
                            string libraryRoot = match.Groups[1].Value.Replace(@"\\", @"\");
                            string steamApps = System.IO.Path.GetFullPath(System.IO.Path.Combine(libraryRoot, "steamapps"));
                            if (Directory.Exists(steamApps))
                                steamAppsDirectories.Add(steamApps);
                        }
                    }
                    catch (Exception ex) { LogCrash(ex); }
                }

                foreach (string steamApps in steamAppsDirectories)
                {
                    string manifestPath = System.IO.Path.Combine(steamApps, $"appmanifest_{appId}.acf");
                    if (!File.Exists(manifestPath))
                        continue;

                    try
                    {
                        string manifest = File.ReadAllText(manifestPath);
                        var installDirMatch = System.Text.RegularExpressions.Regex.Match(
                            manifest,
                            @"""installdir""\s+""([^""]+)""",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                        if (!installDirMatch.Success)
                            continue;

                        string installDirectory = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                            steamApps, "common", installDirMatch.Groups[1].Value));

                        if (Directory.Exists(installDirectory))
                            return installDirectory;
                    }
                    catch (Exception ex) { LogCrash(ex); }
                }
            }
            catch (Exception ex) { LogCrash(ex); }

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
                        if (IsNonGameHelperProcess(process.ProcessName))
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

        private async void StartGameProcessMonitor(uint appId)
        {
            string? installDirectory = ResolveGameInstallDirectory(appId);
            if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
            {
                _gameProcessMonitorTimer?.Stop();
                _monitoredGameAppId = 0;
                _monitoredGameInstallDirectory = null;
                _gameProcessWasSeen = false;
                if (_currentGame?.AppId == appId && StatusText != null)
                    StatusText.Text = "Не удалось определить каталог игры. Автоотслеживание недоступно; отключение кнопкой всё равно работает.";
                return;
            }

            _monitoredGameAppId = appId;
            _monitoredGameInstallDirectory = installDirectory;

            List<int> processIds;
            try { processIds = await Task.Run(() => GetGameProcessIds(installDirectory)); }
            catch (Exception ex) { LogCrash(ex); processIds = new List<int>(); }

            if (_monitoredGameAppId != appId || _connectedAppId != appId || !SteamClient.IsValid)
                return;

            _gameProcessWasSeen = processIds.Count > 0;
            if (_currentGame?.AppId == appId)
                _currentGame.IsRunning = _gameProcessWasSeen;

            if (_gameProcessMonitorTimer == null)
            {
                _gameProcessMonitorTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = TimeSpan.FromSeconds(5)
                };
                _gameProcessMonitorTimer.Tick += async (_, _) => await CheckGameProcessAsync();
            }

            _gameProcessMonitorTimer.Start();
        }

        private async Task CheckGameProcessAsync()
        {
            if (_isCheckingGameProcesses)
                return;

            _isCheckingGameProcesses = true;
            try
            {
                uint appId = _monitoredGameAppId;
                string? directory = _monitoredGameInstallDirectory;

                if (appId == 0 || string.IsNullOrWhiteSpace(directory))
                    return;

                if (_connectedAppId != appId)
                {
                    _gameProcessMonitorTimer?.Stop();
                    return;
                }

                if (!SteamClient.IsValid)
                {
                    _gameProcessMonitorTimer?.Stop();
                    _autoSaveTimer?.Stop();
                    _autoSaveAppId = 0;
                    _monitoredGameAppId = 0;
                    _monitoredGameInstallDirectory = null;
                    _gameProcessWasSeen = false;
                    if (_currentGame?.AppId == appId) _currentGame.IsRunning = false;
                    _connectedAppId = 0;
                    UpdateConnectionButtonsState();
                    if (_currentGame?.AppId == appId && StatusText != null)
                        StatusText.Text = "Соединение со Steam завершено.";
                    return;
                }

                List<int> processes;
                try { processes = await Task.Run(() => GetGameProcessIds(directory)); }
                catch (Exception ex) { LogCrash(ex); return; }

                if (_monitoredGameAppId != appId || _connectedAppId != appId || !SteamClient.IsValid)
                    return;

                bool running = processes.Count > 0;
                if (_currentGame?.AppId == appId) _currentGame.IsRunning = running;

                if (running) { _gameProcessWasSeen = true; return; }
                if (!_gameProcessWasSeen) return;

                _gameProcessMonitorTimer?.Stop();
                _autoSaveTimer?.Stop();
                _autoSaveAppId = 0;
                _monitoredGameAppId = 0;
                _monitoredGameInstallDirectory = null;
                _gameProcessWasSeen = false;
                if (_currentGame?.AppId == appId) _currentGame.IsRunning = false;
                UpdateConnectionButtonsState();

                if (_currentGame?.AppId == appId && StatusText != null)
                {
                    StatusText.Text =
                        "Игра закрыта. Лаунчер работает. " +
                        "Steamworks остаётся подключённым — отключите его кнопкой.";
                }
            }
            catch (Exception ex) { LogCrash(ex); }
            finally { _isCheckingGameProcesses = false; }
        }

        private static async Task WaitForProcessExitSafelyAsync(Process process)
        {
            try { await process.WaitForExitAsync(); }
            catch { }
        }

        private async Task CloseGameAndDisconnectAsync(uint appId, string gameName)
        {
            if (!SteamClient.IsValid || _connectedAppId != appId)
                return;

            _gameProcessMonitorTimer?.Stop();
            string? directory = ResolveGameInstallDirectory(appId);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                await DisconnectFromGameAsync("Каталог игры не найден: Steamworks отключён. Саму игру закрой через Steam или внутри игры.");
                return;
            }

            List<int> processIds = await Task.Run(() => GetGameProcessIds(directory));
            if (processIds.Count == 0)
            {
                await DisconnectFromGameAsync("Процесс игры не обнаружен: Steamworks отключён. Проверь, закрыта ли сама игра.");
                return;
            }

            var trackedProcesses = new List<Process>();
            bool closeRequested = false;
            foreach (int processId in processIds)
            {
                try
                {
                    var process = Process.GetProcessById(processId);
                    if (process.HasExited) { process.Dispose(); continue; }
                    trackedProcesses.Add(process);
                    closeRequested |= process.CloseMainWindow();
                }
                catch (Exception ex) { LogCrash(ex); }
            }

            try
            {
                Task allExitTasks = Task.WhenAll(trackedProcesses.Select(WaitForProcessExitSafelyAsync));
                await Task.WhenAny(allExitTasks, Task.Delay(TimeSpan.FromSeconds(15)));

                bool stillRunning = trackedProcesses.Any(process =>
                {
                    try { return !process.HasExited; }
                    catch { return false; }
                });

                if (_currentGame?.AppId == appId) _currentGame.IsRunning = stillRunning;

                string status = !stillRunning
                    ? $"Игра «{gameName}» закрыта. Steamworks отключён."
                    : closeRequested
                        ? $"Запрос на закрытие «{gameName}» отправлен, но игра ещё работает. Steamworks отключён; закрой игру вручную, если она осталась открыта."
                        : $"Не удалось отправить запрос на закрытие «{gameName}». Steamworks отключён; закрой игру через Steam или внутри игры.";

                await DisconnectFromGameAsync(status);
            }
            finally
            {
                foreach (var process in trackedProcesses) process.Dispose();
            }
        }

        private async Task DisconnectFromGameAsync(string? reasonStatus = null, bool showToast = true)
        {
            _autoSaveTimer?.Stop();
            _autoSaveAppId = 0;

            bool lockAcquired = false;
            try
            {
                lockAcquired = await _steamLock.WaitAsync(TimeSpan.FromSeconds(3));
                if (!lockAcquired)
                {
                    if (StatusText != null)
                        StatusText.Text = "Steam занят другим действием. Соединение пока не отключено — нажми кнопку ещё раз.";
                    if (_connectedAppId != 0 && SteamClient.IsValid)
                        _gameProcessMonitorTimer?.Start();
                    return;
                }

                _gameProcessMonitorTimer?.Stop();
                _monitoredGameAppId = 0;
                _monitoredGameInstallDirectory = null;
                _gameProcessWasSeen = false;

                StopSteamCallbackPump();

                Exception? shutdownError = null;
                await Task.Run(() =>
                {
                    try { if (SteamClient.IsValid) SteamClient.Shutdown(); }
                    catch (Exception ex) { shutdownError = ex; LogCrash(ex); }
                    finally
                    {
                        Environment.SetEnvironmentVariable("SteamAppId", null);
                        Environment.SetEnvironmentVariable("SteamGameId", null);
                    }
                });

                if (shutdownError != null && SteamClient.IsValid)
                {
                    _gameProcessMonitorTimer?.Start();
                    if (StatusText != null)
                        StatusText.Text = "Steamworks не удалось отключить. Соединение остаётся активным; попробуй ещё раз.";
                    UpdateConnectionButtonsState();
                    return;
                }

                _connectedAppId = 0;
            }
            finally
            {
                if (lockAcquired) _steamLock.Release();
            }

            UpdateConnectionButtonsState();
            if (!string.IsNullOrWhiteSpace(reasonStatus) && StatusText != null)
                StatusText.Text = reasonStatus;
            if (showToast)
                ShowToast("Сессия SteamClient закрыта");
        }

        private async void BtnConnectGame_Click(object sender, RoutedEventArgs e)
        {
            if (_currentGame == null) return;

            if (_isConnectingSteam)
            {
                _connectCts?.Cancel();
                Interlocked.Increment(ref _connectGeneration);
                _isConnectingSteam = false;
                UpdateConnectionButtonsState();
                if (StatusText != null) StatusText.Text = "Подключение отменено.";
                if (_achievements.Count == 0)
                    await LoadAchievementsFallbackPreviewAsync(_currentGame.AppId);
                return;
            }

            uint appId = _currentGame.AppId;

            if (SteamClient.IsValid && _connectedAppId == appId)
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
            if (RootLayoutGrid == null || ActualWidth <= 0 || ActualHeight <= 0) return;
            double scale = 1.0;
            if (WindowState == WindowState.Maximized)
            {
                double target = Math.Min(ActualWidth / BaseWidth, ActualHeight / BaseHeight);
                scale = Math.Clamp(1.0 + (target - 1.0) * 0.45, 1.0, MaxFullscreenScale);
            }
            if (RootLayoutGrid.LayoutTransform is ScaleTransform st) { st.ScaleX = scale; st.ScaleY = scale; }
            else RootLayoutGrid.LayoutTransform = new ScaleTransform(scale, scale);

            if (scale > 1.0001) { RootLayoutGrid.Width = ActualWidth / scale; RootLayoutGrid.Height = ActualHeight / scale; }
            else { RootLayoutGrid.ClearValue(WidthProperty); RootLayoutGrid.ClearValue(HeightProperty); }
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
                ThemeHintText.Text = isAuto ? $"По сезону: сейчас {palette.Label.ToLowerInvariant()}" : $"Активна тема: {palette.Label}";
            ApplySeasonEffect(palette.EffectKind);
            if (_isGamesLoaded) ApplyFilterButtonColors();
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
            if (kind == "none" || _settings.ReducedMotion) return;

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
            double width = Math.Max(ActualWidth, Width), height = Math.Max(ActualHeight, Height);
            if (width <= 1 || height <= 1) return;

            int baseCount = kind == "winter" ? 42 : 24;
            int count = Math.Max(6, (int)Math.Round(baseCount * GetParticleDensityMultiplier(_settings.ParticleDensity)));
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
                Canvas.SetLeft(visual, x); Canvas.SetTop(visual, y);
                SeasonEffectsCanvas.Children.Add(visual);
                _seasonParticles.Add(new SeasonParticle
                {
                    Visual = visual,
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
            double now = _seasonStopwatch.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastSeasonSeconds, 0.001, 0.1);
            _lastSeasonSeconds = now;
            double width = Math.Max(ActualWidth, Width), height = Math.Max(ActualHeight, Height);
            if (_seasonParticles.Count == 0 || width <= 1 || height <= 1) return;

            foreach (var p in _seasonParticles)
            {
                p.Phase += p.SwaySpeed * dt; p.Y += p.SpeedY * dt; p.X += Math.Cos(p.Phase) * p.SwayAmplitude * dt;
                p.Angle = (p.Angle + p.SpinSpeed * dt) % 360; p.Rotate.Angle = p.Angle;
                if (p.Y > height + 24) { p.Y = -18; p.X = Random.Shared.NextDouble() * width; }
                if (p.X < -24) p.X = width + 16; else if (p.X > width + 24) p.X = -16;
                Canvas.SetLeft(p.Visual, p.X); Canvas.SetTop(p.Visual, p.Y);
            }
        }

        private void ApplyFilterButtonColors()
        {
            if (BtnFilterInstalled == null || BtnFilterAll == null || BtnFilterShared == null || BtnFilterDemos == null) return;
            var selectedBg = (Brush)FindResource("BgSelected");
            var elevatedBg = (Brush)FindResource("BgElevated");
            var primaryFg = (Brush)FindResource("TextPrimary");
            var secondaryFg = (Brush)FindResource("TextSecondary");

            SetFilterButtonVisual(BtnFilterInstalled, _showOnlyInstalled && !_showOnlyShared && !_showOnlyDemos, selectedBg, elevatedBg, primaryFg, secondaryFg);
            SetFilterButtonVisual(BtnFilterAll, !_showOnlyInstalled && !_showOnlyShared && !_showOnlyDemos, selectedBg, elevatedBg, primaryFg, secondaryFg);
            SetFilterButtonVisual(BtnFilterShared, _showOnlyShared, selectedBg, elevatedBg, primaryFg, secondaryFg);
            SetFilterButtonVisual(BtnFilterDemos, _showOnlyDemos, selectedBg, elevatedBg, primaryFg, secondaryFg);
        }

        private static void SetFilterButtonVisual(Button button, bool selected, Brush selectedBg, Brush elevatedBg, Brush primaryFg, Brush secondaryFg)
        {
            button.Background = selected ? selectedBg : elevatedBg;
            button.Foreground = selected ? primaryFg : secondaryFg;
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
                SaveSettings(); ShowToast($"FPS эффектов: {_settings.EffectsFps}");
            }
        }

        private void ParticleDensityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || ParticleDensityComboBox?.SelectedItem is not ComboBoxItem item) return;
            _settings.ParticleDensity = item.Tag?.ToString() ?? "medium";
            if (_activeEffectKind != "none" && !_settings.ReducedMotion) RebuildSeasonParticles(_activeEffectKind);
            SaveSettings(); ShowToast($"Плотность частиц: {item.Content}");
        }

        private void BitmapQualityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || BitmapQualityComboBox?.SelectedItem is not ComboBoxItem item) return;
            _settings.BitmapQuality = item.Tag?.ToString() ?? "high";
            ApplyBitmapScalingSettings(); SaveSettings(); ShowToast($"Масштабирование: {item.Content}");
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
            ApplyTheme(); ApplySettingsVisuals(); ApplyBitmapScalingSettings(); RebuildDisplayedAchievements(); SaveSettings();
            ShowToast("Настройки сброшены по умолчанию");
        }

        private void StartSearchPlaceholderRotation()
        {
            UpdateSearchPlaceholderVisibility();
            _placeholderTimer?.Stop();
            _placeholderTimer = new DispatcherTimer(TimeSpan.FromSeconds(4.2), DispatcherPriority.Background, (_, _) =>
            {
                if (SearchBox == null || SearchPlaceholderText == null) return;
                if (!string.IsNullOrEmpty(SearchBox.Text)) { SearchPlaceholderText.Visibility = Visibility.Collapsed; return; }
                int nextIndex = Random.Shared.Next(_searchPlaceholders.Length);
                if (_searchPlaceholders.Length > 1 && nextIndex == _lastPlaceholderIndex) nextIndex = (nextIndex + 1) % _searchPlaceholders.Length;
                _lastPlaceholderIndex = nextIndex;
                SearchPlaceholderText.Text = _searchPlaceholders[nextIndex];
                SearchPlaceholderText.Visibility = Visibility.Visible;
            }, Dispatcher);
            _placeholderTimer.Start();
        }

        private void UpdateSearchPlaceholderVisibility()
        {
            if (SearchBox != null && SearchPlaceholderText != null)
                SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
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

        private void LoadSettings()
        {
            _isLoadingSettings = true;
            try
            {
                var loaded = PrivacyStorageService.LoadProtectedJson<AppSettings>(ProtectedSettingsPath);
                if (loaded == null && File.Exists(LegacySettingsPath))
                {
                    loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(LegacySettingsPath));
                    if (loaded != null)
                    {
                        PrivacyStorageService.SaveProtectedJson(ProtectedSettingsPath, loaded);
                        try { File.Delete(LegacySettingsPath); } catch { }
                    }
                }
                if (loaded != null)
                {
                    _settings = loaded;
                    MigrateLegacyPinnedAchievements();
                    _settings.PinnedAchievementsByApp ??= new Dictionary<uint, List<string>>();
                }
            }
            catch { }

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
            try { PrivacyStorageService.SaveProtectedJson(ProtectedSettingsPath, _settings); }
            catch { }
        }

        private void ApplySettingsVisuals()
        {
            ApplyWindowMaximizePolicy();
            OnPropertyChanged(nameof(ShowAppIds));
            OnPropertyChanged(nameof(ShowAchievementDescriptions));
            if (GamesList == null) return;
            var baseStyle = (Style)FindResource(typeof(ListBoxItem));
            var gameItemStyle = new Style(typeof(ListBoxItem), baseStyle);
            gameItemStyle.Setters.Add(new Setter(Control.PaddingProperty, _settings.CompactGamesList ? new Thickness(10, 4, 10, 4) : new Thickness(10, 8, 10, 8)));
            gameItemStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            GamesList.ItemContainerStyle = gameItemStyle;
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Visible; }
        private void BtnCloseSettings_Click(object sender, RoutedEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Collapsed; }
        private void SettingsOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (SettingsOverlay != null) SettingsOverlay.Visibility = Visibility.Collapsed; }
        private void SettingsCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

        private void SettingChanged(object sender, RoutedEventArgs e)
        {
            if (FindName("ChkOpenLinksInSteam") is CheckBox openInSteamChk)
                _settings.OpenLinksInSteam = openInSteamChk.IsChecked == true;
            if (FindName("ChkPinAchievementsToTop") is CheckBox pinToTopChk)
                _settings.PinAchievementsToTopOfList = pinToTopChk.IsChecked == true;
            if (_isLoadingSettings) return;
            _settings.ShowAppIds = ChkShowAppIds?.IsChecked == true;
            _settings.CompactGamesList = ChkCompactGames?.IsChecked == true;
            _settings.ShowAchievementDescriptions = ChkShowAchDescriptions?.IsChecked == true;
            _settings.ReducedMotion = ChkReducedMotion?.IsChecked == true;
            _settings.ConfirmBulkActions = ChkConfirmBulkActions?.IsChecked == true;
            _settings.RestoreLastGame = ChkRestoreLastGame?.IsChecked == true;
            if (FindName("ChkAllowFullscreen") is CheckBox allowFullscreenChk)
                _settings.AllowFullscreen = allowFullscreenChk.IsChecked == true;
            if (FindName("ChkDisconnectOnGameChange") is CheckBox disconnectChk) _settings.DisconnectOnGameChange = disconnectChk.IsChecked == true;

            ApplySettingsVisuals();
            var palette = ResolvePalette(_settings.ThemeMode, out _);
            ApplySeasonEffect(palette.EffectKind);
            RebuildDisplayedAchievements();
            SaveSettings();
        }

        private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloadingUpdate)
            {
                _updateCts?.Cancel();
                if (UpdateStatusText != null) UpdateStatusText.Text = "Отмена загрузки...";
                return;
            }

            _updateCts?.Cancel();
            _updateCts?.Dispose();
            _updateCts = new CancellationTokenSource();
            var ct = _updateCts.Token;

            var btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;
            if (UpdateStatusText != null) UpdateStatusText.Text = "Проверка обновлений...";

            try
            {
                var info = await _updateService.CheckForUpdateAsync(ct);
                if (!info.HasUpdate || string.IsNullOrWhiteSpace(info.DownloadUrl) || string.IsNullOrWhiteSpace(info.AssetName))
                {
                    if (UpdateStatusText != null) UpdateStatusText.Text = $"Актуальная версия ({info.CurrentVersion})";
                    ShowToast($"Установлена актуальная версия {info.CurrentVersion}");
                    return;
                }

                _pendingUpdateInfo = info;
                if (UpdateStatusText != null) UpdateStatusText.Text = $"Доступна {info.LatestVersion}";

                if (UpdateCurrentVersionText != null) UpdateCurrentVersionText.Text = info.CurrentVersion;
                if (UpdateLatestVersionText != null) UpdateLatestVersionText.Text = info.LatestVersion;
                if (UpdateReleaseNotesText != null)
                {
                    UpdateReleaseNotesText.Text = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                        ? "Улучшения стабильности и исправления ошибок."
                        : info.ReleaseNotes.Trim();
                }

                ResetUpdateModalState();
                if (UpdateOverlay != null) UpdateOverlay.Visibility = Visibility.Visible;
            }
            catch (OperationCanceledException)
            {
                if (UpdateStatusText != null) UpdateStatusText.Text = "Проверка отменена";
                ShowToast("Проверка обновлений отменена");
            }
            catch (HttpRequestException ex)
            {
                LogCrash(ex);
                if (UpdateStatusText != null) UpdateStatusText.Text = "Ошибка сети при проверке GitHub";
                ShowToast("Не удалось связаться с GitHub Releases", isError: true);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (UpdateStatusText != null) UpdateStatusText.Text = $"Ошибка: {ex.Message}";
                ShowToast($"Ошибка обновления: {ex.Message}", isError: true);
            }
            finally
            {
                if (btn != null && !_isDownloadingUpdate)
                    btn.IsEnabled = true;
            }
        }

        private void ResetUpdateModalState()
        {
            if (UpdateProgressPanel != null) UpdateProgressPanel.Visibility = Visibility.Collapsed;
            if (UpdateProgressBar != null) UpdateProgressBar.Value = 0;
            if (UpdateProgressPercentText != null) UpdateProgressPercentText.Text = "0%";
            if (UpdateProgressLabel != null) UpdateProgressLabel.Text = "Скачивание установщика...";
            if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = "Новая версия Achievement Launcher готова к установке";
            if (BtnUpdateLater != null) { BtnUpdateLater.Content = "Позже"; BtnUpdateLater.IsEnabled = true; }
            if (BtnInstallUpdate != null) { BtnInstallUpdate.Content = "Обновить сейчас"; BtnInstallUpdate.IsEnabled = true; }
            if (BtnCloseUpdateModal != null) BtnCloseUpdateModal.IsEnabled = true;
        }

        private async void BtnInstallUpdate_Click(object sender, RoutedEventArgs e)
        {
            var pending = _pendingUpdateInfo;
            if (pending == null || _isDownloadingUpdate) return;
            string downloadUrl = Convert.ToString((object?)pending.DownloadUrl) ?? string.Empty;
            string assetName = Convert.ToString(pending.AssetName) ?? "";
            string latestVersion = Convert.ToString(pending.LatestVersion) ?? "";
            if (string.IsNullOrWhiteSpace(downloadUrl)) return;
            _updateCts?.Cancel(); _updateCts?.Dispose(); _updateCts = new CancellationTokenSource(); var ct = _updateCts.Token;
            _isDownloadingUpdate = true;
            if (UpdateProgressPanel != null) UpdateProgressPanel.Visibility = Visibility.Visible;
            if (UpdateModalSubtitle != null) UpdateModalSubtitle.Text = $"Загружаю версию {latestVersion}...";
            if (BtnInstallUpdate != null) { BtnInstallUpdate.Content = "Скачивание..."; BtnInstallUpdate.IsEnabled = false; }
            if (BtnUpdateLater != null) BtnUpdateLater.Content = "Отменить";
            if (BtnCloseUpdateModal != null) BtnCloseUpdateModal.IsEnabled = false;
            if (BtnCheckUpdates != null) { BtnCheckUpdates.Content = "Отменить"; BtnCheckUpdates.IsEnabled = true; }
            try
            {
                var progress = new Progress<int>(pct => { if (UpdateProgressBar != null) UpdateProgressBar.Value = pct; if (UpdateProgressPercentText != null) UpdateProgressPercentText.Text = $"{pct}%"; if (UpdateStatusText != null) UpdateStatusText.Text = $"Скачивание {latestVersion}: {pct}%"; });
                string installerPath = await _updateService.DownloadInstallerAsync(downloadUrl, assetName, progress, ct);
                if (UpdateProgressLabel != null) UpdateProgressLabel.Text = "Запуск установщика...";
                if (UpdateStatusText != null) UpdateStatusText.Text = "Запуск установщика...";
                ShowToast("Запускаю установщик обновления...");
                GitHubUpdateService.LaunchInstallerAndExit(installerPath);
            }
            catch (OperationCanceledException) { if (UpdateStatusText != null) UpdateStatusText.Text = "Загрузка отменена"; ShowToast("Загрузка обновления отменена"); ResetUpdateModalState(); }
            catch (Exception ex) { LogCrash(ex); if (UpdateStatusText != null) UpdateStatusText.Text = $"Ошибка: {ex.Message}"; ShowToast($"Ошибка загрузки: {ex.Message}", isError: true); ResetUpdateModalState(); }
            finally { _isDownloadingUpdate = false; if (BtnCheckUpdates != null) { BtnCheckUpdates.Content = "Проверить"; BtnCheckUpdates.IsEnabled = true; } _updateCts?.Dispose(); _updateCts = null; }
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
                    StatusText.Text = failedCount == 0 ? $"Кеш иконок очищен (удалено файлов: {deletedCount})." : $"Кеш очищен частично: удалено {deletedCount}, занято {failedCount}.";
                ShowToast(failedCount == 0 ? $"Кеш иконок очищен ({deletedCount})" : $"Удалено {deletedCount}, занято {failedCount}", isError: failedCount > 0);
            }
            catch (Exception ex) { LogCrash(ex); if (StatusText != null) StatusText.Text = $"Ошибка очистки кеша: {ex.Message}"; ShowToast($"Ошибка очистки кеша: {ex.Message}", isError: true); }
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
            int installed = _allGames.Count(g => g.IsInstalled && !g.IsDemo);
            int demos = _allGames.Count(g => g.IsDemo);
            return $"Найдено: {found}\nУстановлено: {installed} · Демо: {demos}";
        }

        private async void LoadGames()
        {
            if (LibraryStatusText != null)
                LibraryStatusText.Text = "Поиск игр Steam…";

            List<SteamGame> rawGames;
            try
            {
                rawGames = await Task.Run(() => SteamGameLoader.LoadAllLibraryGames() ?? new List<SteamGame>());
                _allGames = NormalizeGamesList(rawGames);
                _isGamesLoaded = true;
                ApplyGamesFilter();
                if (LibraryStatusText != null)
                    LibraryStatusText.Text = _allGames.Count > 0
                        ? BuildLibrarySummaryText()
                        : "Найдено: 0\nУстановлено: 0 · Демо: 0";
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (LibraryStatusText != null)
                    LibraryStatusText.Text = $"Ошибка поиска игр: {ex.Message}";
                return;
            }

            _gameTypeScanCts?.Cancel();
            _gameTypeScanCts?.Dispose();
            _gameTypeScanCts = new CancellationTokenSource();
            _ = ClassifyLibraryGamesAsync(_allGames.ToList(), _gameTypeScanCts.Token);

            _licenseScanCts?.Cancel(); _licenseScanCts?.Dispose();
            _licenseScanCts = new CancellationTokenSource();
            var scanToken = _licenseScanCts.Token;

            _ = Task.Delay(1500, scanToken).ContinueWith(async _ =>
            {
                if (!scanToken.IsCancellationRequested)
                    await EvaluateGamesLicensesAsync(_allGames, scanToken);
            }, TaskScheduler.Default);
        }

        private async Task ClassifyLibraryGamesAsync(List<SteamGame> games, CancellationToken ct)
        {
            using var throttle = new SemaphoreSlim(3, 3);
            var pending = games
                .Where(g => string.IsNullOrWhiteSpace(g.StoreType) || IsPlaceholderGameName(g.Name, g.AppId))
                .ToList();
            int completed = 0;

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
                        bool removed = false;
                        if (!game.IsValidGame)
                            removed = _allGames.RemoveAll(g => g.AppId == game.AppId) > 0;

                        completed++;
                        if (removed || completed % 10 == 0)
                            RefreshGamesListPreservingView();

                        if (LibraryStatusText != null && completed < pending.Count)
                            LibraryStatusText.Text = $"Поиск игр: {completed}/{pending.Count}\nНайдено: {_allGames.Count} · Демо: {_allGames.Count(g => g.IsDemo)}";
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
                    RefreshGamesListPreservingView();
                    if (LibraryStatusText != null)
                        LibraryStatusText.Text = BuildLibrarySummaryText();
                });
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) { UpdateSearchPlaceholderVisibility(); ApplyGamesFilter(); }
        private void BtnFilterInstalled_Click(object sender, RoutedEventArgs e) { _showOnlyInstalled = true; _showOnlyShared = false; _showOnlyDemos = false; ApplyFilterButtonColors(); ApplyGamesFilter(); }
        private void BtnFilterAll_Click(object sender, RoutedEventArgs e) { _showOnlyInstalled = false; _showOnlyShared = false; _showOnlyDemos = false; ApplyFilterButtonColors(); ApplyGamesFilter(); }
        private void BtnFilterShared_Click(object sender, RoutedEventArgs e) { _showOnlyInstalled = false; _showOnlyShared = true; _showOnlyDemos = false; ApplyFilterButtonColors(); ApplyGamesFilter(); }
        private void BtnFilterDemos_Click(object sender, RoutedEventArgs e) { _showOnlyInstalled = false; _showOnlyShared = false; _showOnlyDemos = true; ApplyFilterButtonColors(); ApplyGamesFilter(); }

        private void UpdateFilterCounters(IReadOnlyList<SteamGame> snapshot)
        {
            if (!_isGamesLoaded || BtnFilterInstalled == null || BtnFilterAll == null || BtnFilterShared == null || BtnFilterDemos == null) return;
            var regularGames = snapshot.Where(g => !g.IsDemo).ToList();
            BtnFilterInstalled.Content = $"Уст. {regularGames.Count(g => g.IsInstalled)}";
            BtnFilterAll.Content = $"Все {snapshot.Count}";
            BtnFilterShared.Content = $"Чужие {regularGames.Count(g => g.IsFromOtherAccount)}";
            BtnFilterDemos.Content = $"Demo {snapshot.Count(g => g.IsDemo)}";
        }

        private void ApplyGamesFilter()
        {
            if (GamesList == null || SearchBox == null) return;
            var snapshot = _allGames;
            UpdateFilterCounters(snapshot);
            ApplyFilterButtonColors();
            string query = SearchBox.Text.Trim().ToLowerInvariant();
            IEnumerable<SteamGame> filtered = _showOnlyDemos
                ? snapshot.Where(g => g.IsDemo)
                : _showOnlyShared
                    ? snapshot.Where(g => !g.IsDemo && g.IsFromOtherAccount)
                    : _showOnlyInstalled
                        ? snapshot.Where(g => !g.IsDemo && g.IsInstalled)
                        : snapshot;
            if (!string.IsNullOrEmpty(query))
                filtered = filtered.Where(g => (g.Name ?? string.Empty).ToLowerInvariant().Contains(query) || g.AppId.ToString().Contains(query));

            var list = filtered.ToList();
            GamesList.ItemsSource = list;

            if (!_restoredLastGame && _settings.RestoreLastGame && _settings.LastOpenedAppId != 0)
            {
                var match = list.FirstOrDefault(g => g.AppId == _settings.LastOpenedAppId);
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
            if (GamesList == null || (Math.Abs(e.VerticalChange) < 0.1 && Math.Abs(e.ExtentHeightChange) < 0.1))
                return;

            for (int i = 0; i < GamesList.Items.Count; i++)
            {
                if (GamesList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container &&
                    container.IsVisible &&
                    container.DataContext is SteamGame game &&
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
            if (SidebarPanel == null || SidebarColumn == null || MainContentGrid == null || BtnBackToGames == null) return;
            _sidebarTimer?.Stop();
            bool opening = !_isSidebarOpen;
            _isSidebarOpen = opening;
            const double targetWidth = 305;
            var contentTranslate = EnsureSidebarContentTranslate();
            contentTranslate.BeginAnimation(TranslateTransform.XProperty, null);

            if (_settings.ReducedMotion)
            {
                SidebarPanel.ClipToBounds = true;
                SidebarColumn.Width = new GridLength(opening ? targetWidth : 0, GridUnitType.Pixel);
                SidebarPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
                SidebarPanel.Opacity = opening ? 1.0 : 0.0;
                MainContentGrid.Margin = opening ? new Thickness(14, 14, 14, 14) : new Thickness(52, 14, 14, 14);
                BtnBackToGames.Visibility = opening ? Visibility.Collapsed : Visibility.Visible;
                contentTranslate.X = 0;
                return;
            }

            double startWidth = SidebarColumn.Width.IsAbsolute ? SidebarColumn.Width.Value : (SidebarPanel.Visibility == Visibility.Visible && SidebarPanel.ActualWidth > 0 ? SidebarPanel.ActualWidth : (opening ? 0 : targetWidth));
            double endWidth = opening ? targetWidth : 0;
            SidebarPanel.ClipToBounds = true; SidebarPanel.Visibility = Visibility.Visible;
            SidebarPanel.BeginAnimation(MaxWidthProperty, null); SidebarPanel.MaxWidth = targetWidth;
            if (opening) { MainContentGrid.Margin = new Thickness(14, 14, 14, 14); BtnBackToGames.Visibility = Visibility.Collapsed; }

            int fps = NormalizeFps(_settings.EffectsFps);
            TimeSpan duration = fps switch { <= 30 => TimeSpan.FromMilliseconds(130), <= 60 => TimeSpan.FromMilliseconds(190), _ => TimeSpan.FromMilliseconds(250) };
            var stopwatch = Stopwatch.StartNew();
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

            _sidebarTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000.0 / fps), DispatcherPriority.Render, (_, _) =>
            {
                double t = Math.Min(1.0, stopwatch.Elapsed.TotalMilliseconds / duration.TotalMilliseconds);
                double eased = ease.Ease(t);
                SidebarColumn.Width = new GridLength(startWidth + (endWidth - startWidth) * eased, GridUnitType.Pixel);
                contentTranslate.X = opening ? -targetWidth * (1.0 - eased) : -targetWidth * eased;
                SidebarPanel.Opacity = opening ? eased : (1.0 - eased);
                if (t >= 1.0)
                {
                    stopwatch.Stop(); _sidebarTimer?.Stop(); _sidebarTimer = null;
                    SidebarPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
                    SidebarColumn.Width = new GridLength(opening ? targetWidth : 0, GridUnitType.Pixel);
                    MainContentGrid.Margin = opening ? new Thickness(14, 14, 14, 14) : new Thickness(52, 14, 14, 14);
                    BtnBackToGames.Visibility = opening ? Visibility.Collapsed : Visibility.Visible;
                    SidebarPanel.Opacity = 1.0; contentTranslate.X = 0;
                }
            }, Dispatcher);
            _sidebarTimer.Start();
        }

        private static bool IsPlaceholderGameName(string? name, uint appId)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;

            string value = name.Trim();

            return value.Equals($"Игра (AppID {appId})", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("Игра (AppID ", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("appid_", StringComparison.OrdinalIgnoreCase)
                || value.Equals("Ошибка веб-страницы", StringComparison.OrdinalIgnoreCase)
                || value.Equals("Steam", StringComparison.OrdinalIgnoreCase)
                || value.Contains("Steam Community", StringComparison.OrdinalIgnoreCase);
        }

        private void CurrentGame_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(SteamGame.Name) &&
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
                if (_currentGame?.AppId != game.AppId)
                    return;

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
            _autoSaveTimer?.Stop();
            _connectCts?.Cancel();
            Interlocked.Increment(ref _connectGeneration);
            _isConnectingSteam = false;

            if (_currentGame != null)
                _currentGame.PropertyChanged -= CurrentGame_PropertyChanged;

            _currentGame = game;
            _currentGame.PropertyChanged += CurrentGame_PropertyChanged;

            _lastSelectedAppId = game.AppId;

            if (_settings.RestoreLastGame && _settings.LastOpenedAppId != game.AppId)
            {
                _settings.LastOpenedAppId = game.AppId;
                _ = Task.Run(SaveSettings);
            }

            _iconCts?.Cancel(); _iconCts?.Dispose(); _iconCts = new CancellationTokenSource();
            _detailsCts?.Cancel(); _detailsCts?.Dispose(); _detailsCts = new CancellationTokenSource();

            if (IsPlaceholderGameName(game.Name, game.AppId))
                game.Name = $"Игра (AppID {game.AppId})";

            if (SelectedGameTitle != null) SelectedGameTitle.Text = game.Name ?? string.Empty;
            ApplyBannerVisual(_bannerCache.TryGetValue(game.AppId, out var cached) ? cached : null);
            UpdateMetaAndDescription(game);
            UpdateConnectionButtonsState();

            var neighbors = GamesList.Items
                .OfType<SteamGame>()
                .SkipWhile(g => g.AppId != game.AppId)
                .Skip(1)
                .Take(4)
                .Select(g => g.AppId)
                .Prepend(game.AppId);
            PrefetchReleaseVideos(neighbors);

            if (TabDiscussions?.IsChecked == true)
                _ = OpenDiscussionsInsideAreaAsync();
            else if ((FindName("TabVideos") as RadioButton)?.IsChecked == true)
                _ = OpenOfficialReleaseVideoInsideAreaAsync(forceReload: false);

            _ = LoadBannerAsync(game);
            _ = LoadDetailsAsync(game, _detailsCts.Token);
            _ = LoadAchievementsFallbackPreviewAsync(game.AppId);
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
                    manifest = JsonSerializer.Deserialize<Dictionary<string, AchievementIconManifestEntry>>(json);
                    if (manifest != null && manifest.Count > 0)
                        _manifestCache[appId] = new Dictionary<string, AchievementIconManifestEntry>(manifest, StringComparer.OrdinalIgnoreCase);
                }

                bool needsXmlMetadata = manifest == null || manifest.Count == 0 ||
                    manifest.Values.Any(v => string.IsNullOrWhiteSpace(v.Name) && string.IsNullOrWhiteSpace(v.Description));

                List<AchievementItem> items;
                if (needsXmlMetadata)
                {
                    if (StatusText != null) StatusText.Text = "Загрузка названий и описаний из Steam Community...";
                    var xmlItems = await FetchPublicAchievementsFromXmlAsync(appId, manifest, ct);

                    if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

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
                        if (StatusText != null) StatusText.Text = "Без запуска не удалось получить список достижений. Нажмите «Подключиться к игре».";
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
                if (StatusText != null) StatusText.Text = $"Показаны публичные достижения ({_achievements.Count}). Нажмите «Подключиться к игре» для статуса и скрытых.";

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
            _displayedAchievements.Clear();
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
            string meta = "";
            if (!string.IsNullOrEmpty(game.Developer)) meta += game.Developer;
            if (!string.IsNullOrEmpty(game.ReleaseDate)) meta += (meta.Length > 0 ? "  •  " : "") + game.ReleaseDate;
            if (GameMetaText != null) GameMetaText.Text = meta;
            if (GameDescriptionText != null) GameDescriptionText.Text = !string.IsNullOrWhiteSpace(game.ShortDescription) ? game.ShortDescription : (isLoading ? "Загрузка описания..." : "Описание недоступно.");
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

        private static async Task FetchStoreDetailsFastAsync(SteamGame game, CancellationToken ct)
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
                        !string.IsNullOrWhiteSpace(cached.StoreType))
                    {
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

            foreach (string lang in new[] { "russian", "english" })
            {
                try
                {
                    string raw = await _iconHttpClient.GetStringAsync(
                        $"https://store.steampowered.com/api/appdetails?appids={game.AppId}&l={lang}", ct);
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.TryGetProperty(game.AppId.ToString(), out var appNode) &&
                        appNode.TryGetProperty("success", out var succ) && succ.GetBoolean() &&
                        appNode.TryGetProperty("data", out var data))
                    {
                        if (data.TryGetProperty("type", out var typeEl) && string.IsNullOrWhiteSpace(game.StoreType))
                            game.StoreType = typeEl.GetString()?.ToLowerInvariant() ?? string.Empty;
                        if (data.TryGetProperty("name", out var nameEl))
                        {
                            string? storeName = nameEl.GetString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(storeName) &&
                                !IsPlaceholderGameName(storeName, game.AppId))
                            {
                                game.Name = storeName;
                            }
                        }
                        if (data.TryGetProperty("short_description", out var descEl) && !string.IsNullOrWhiteSpace(descEl.GetString()))
                            game.ShortDescription = WebUtility.HtmlDecode(descEl.GetString() ?? string.Empty).Trim();
                        if (data.TryGetProperty("header_image", out var imgEl) && !string.IsNullOrWhiteSpace(imgEl.GetString()))
                            game.HeaderImageUrl = imgEl.GetString()!;
                        if (data.TryGetProperty("developers", out var devsEl) && devsEl.ValueKind == JsonValueKind.Array && devsEl.GetArrayLength() > 0 && string.IsNullOrWhiteSpace(game.Developer))
                            game.Developer = devsEl[0].GetString() ?? string.Empty;
                        if (data.TryGetProperty("release_date", out var relEl) && relEl.TryGetProperty("date", out var dateEl) && string.IsNullOrWhiteSpace(game.ReleaseDate))
                            game.ReleaseDate = dateEl.GetString() ?? string.Empty;

                        if (!string.IsNullOrWhiteSpace(game.ShortDescription))
                            break;
                    }
                }
                catch { }
            }

            if (IsPlaceholderGameName(game.Name, game.AppId))
                game.Name = $"Игра (AppID {game.AppId})";

            if (!IsPlaceholderGameName(game.Name, game.AppId))
            {
                game.DetailsLoaded = true;
                var toCache = new CachedGameDetails
                {
                    Name = game.Name,
                    Developer = game.Developer,
                    ReleaseDate = game.ReleaseDate,
                    ShortDescription = game.ShortDescription,
                    HeaderImageUrl = game.HeaderImageUrl,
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

                if (IsPlaceholderGameName(game.Name, game.AppId))
                    await RefreshGameNameAsync(game, linkedCts.Token);
                else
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
            catch (Exception ex)
            {
                LogCrash(ex);

                if (_lastSelectedAppId == game.AppId)
                    UpdateMetaAndDescription(game);
            }
        }

        private static List<Achievement> SafeReadSteamAchievements()
        {
            var result = new List<Achievement>();
            if (!SteamClient.IsValid) return result;
            IEnumerable<Achievement>? src = null;
            try { src = SteamUserStats.Achievements; } catch (Exception ex) { LogCrash(ex); return result; }
            if (src == null) return result;
            IEnumerator<Achievement>? en = null;
            try { en = src.GetEnumerator(); } catch (Exception ex) { LogCrash(ex); return result; }
            if (en == null) return result;
            using (en)
            {
                while (true)
                {
                    Achievement cur;
                    try { if (!en.MoveNext()) break; cur = en.Current; } catch (Exception ex) { LogCrash(ex); break; }
                    try { if (!string.IsNullOrWhiteSpace(cur.Identifier)) result.Add(cur); } catch (Exception ex) { LogCrash(ex); }
                }
            }
            return result;
        }

        private async Task LoadAchievementsAsync(uint appId)
        {
            if (SteamClient.IsValid && _connectedAppId == appId) { RefreshAchievementsFromSteam(); UpdateConnectionButtonsState(); return; }

            _connectCts?.Cancel(); _connectCts?.Dispose(); _connectCts = new CancellationTokenSource();
            var ct = _connectCts.Token;
            long generation = Interlocked.Increment(ref _connectGeneration);

            _isConnectingSteam = true;
            UpdateConnectionButtonsState();
            if (StatusText != null) StatusText.Text = "Подключение...";

            bool lockAcquired = false;
            TaskCompletionSource<Result>? statsReceivedTcs = null;
            Action<SteamId, Result>? statsReceivedHandler = null;
            try
            {
                lockAcquired = await _steamLock.WaitAsync(TimeSpan.FromSeconds(2), ct);
                if (!lockAcquired) { if (StatusText != null) StatusText.Text = "Steam занят. Нажмите ещё раз или смотрите кэш."; return; }
                if (ct.IsCancellationRequested || generation != _connectGeneration || _lastSelectedAppId != appId) return;

                if (SteamClient.IsValid && _connectedAppId != appId)
                {
                    StopSteamCallbackPump();
                    var shutdownTask = Task.Run(() =>
                    {
                        try
                        {
                            if (SteamClient.IsValid)
                                SteamClient.Shutdown();
                        }
                        catch (Exception ex) { LogCrash(ex); }
                        finally
                        {
                            Environment.SetEnvironmentVariable("SteamAppId", null);
                            Environment.SetEnvironmentVariable("SteamGameId", null);
                        }
                    });

                    if (await Task.WhenAny(shutdownTask, Task.Delay(800, ct)) != shutdownTask)
                    {
                        lockAcquired = false;
                        _ = shutdownTask.ContinueWith(
                            _ => _steamLock.Release(),
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default);

                        _connectedAppId = 0;
                        if (StatusText != null)
                            StatusText.Text = "Отключение предыдущей игры заняло слишком много времени. Повторите подключение.";
                        if (_achievements.Count == 0)
                        {
                            await LoadAchievementsFallbackPreviewAsync(appId);
                            UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                        }
                        return;
                    }

                    _connectedAppId = 0;
                }

                bool initOk = false;
                Exception? initError = null;
                uint initializedAppId = 0;

                statsReceivedTcs = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
                TaskCompletionSource<Result> statsSignal = statsReceivedTcs;
                statsReceivedHandler = (steamId, result) =>
                {
                    if (SteamClient.IsValid && steamId == SteamClient.SteamId)
                        statsSignal.TrySetResult(result);
                };
                SteamUserStats.OnUserStatsReceived += statsReceivedHandler;

                var initTask = Task.Run(() =>
                {
                    try
                    {
                        Environment.SetEnvironmentVariable("SteamAppId", appId.ToString());
                        Environment.SetEnvironmentVariable("SteamGameId", appId.ToString());
                        SteamClient.Init(appId, asyncCallbacks: false);
                        initializedAppId = appId;
                        initOk = true;
                    }
                    catch (Exception ex) { initError = ex; }
                });

                if (await Task.WhenAny(initTask, Task.Delay(2500, ct)) != initTask)
                {
                    _connectedAppId = 0;
                    lockAcquired = false;
                    _ = initTask.ContinueWith(
                        _ =>
                        {
                            try { if (SteamClient.IsValid) SteamClient.Shutdown(); }
                            catch (Exception ex) { LogCrash(ex); }
                            finally
                            {
                                Environment.SetEnvironmentVariable("SteamAppId", null);
                                Environment.SetEnvironmentVariable("SteamGameId", null);
                                _steamLock.Release();
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);

                    if (StatusText != null) StatusText.Text = $"Таймаут подключения к Steam (AppID {appId}).";
                    if (_achievements.Count == 0)
                    {
                        await LoadAchievementsFallbackPreviewAsync(appId);
                        UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                    }
                    return;
                }

                if (!initOk)
                {
                    try { if (SteamClient.IsValid) SteamClient.Shutdown(); }
                    catch (Exception ex) { LogCrash(ex); }
                    finally
                    {
                        Environment.SetEnvironmentVariable("SteamAppId", null);
                        Environment.SetEnvironmentVariable("SteamGameId", null);
                    }

                    throw initError ?? new InvalidOperationException("SteamClient.Init вернул ошибку");
                }

                if (ct.IsCancellationRequested || generation != _connectGeneration || _lastSelectedAppId != appId)
                {
                    await Task.Run(() =>
                    {
                        try { if (SteamClient.IsValid) SteamClient.Shutdown(); }
                        catch (Exception ex) { LogCrash(ex); }
                        finally
                        {
                            Environment.SetEnvironmentVariable("SteamAppId", null);
                            Environment.SetEnvironmentVariable("SteamGameId", null);
                        }
                    });

                    _connectedAppId = 0;
                    return;
                }

                _connectedAppId = initializedAppId;
                StartSteamCallbackPump();

                Task<Result> statsTask = statsReceivedTcs!.Task;
                Task statsTimeoutTask = Task.Delay(TimeSpan.FromSeconds(10), ct);
                if (await Task.WhenAny(statsTask, statsTimeoutTask) != statsTask)
                {
                    ct.ThrowIfCancellationRequested();
                    if (_achievements.Count == 0)
                    {
                        await LoadAchievementsFallbackPreviewAsync(appId);
                        UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                    }
                    if (StatusText != null)
                        StatusText.Text = "Steam не ответил на запрос статистики за 10 секунд. Проверьте подключение к Steam и попробуйте ещё раз.";
                    return;
                }

                Result statsResult = await statsTask;
                if (ct.IsCancellationRequested || generation != _connectGeneration || _lastSelectedAppId != appId)
                    return;

                if (statsResult != Result.OK)
                {
                    if (_achievements.Count == 0)
                    {
                        await LoadAchievementsFallbackPreviewAsync(appId);
                        UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                    }
                    if (StatusText != null)
                        StatusText.Text = $"Steam не смог загрузить статистику: {statsResult}. Проверьте аккаунт и доступ к игре.";
                    return;
                }

                List<Achievement> rawList = SafeReadSteamAchievements();
                FillAchievementsList(rawList);
                ApplyPinnedStateForApp(appId, _achievements);
                RebuildDisplayedAchievements();
                RefreshPinnedAchievementBar();
                _ = LoadRarityForCurrentAchievementsAsync(appId, _iconCts?.Token ?? CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                if (generation == _connectGeneration && _lastSelectedAppId == appId && StatusText != null)
                    StatusText.Text = "Подключение отменено.";
            }
            catch (Exception ex)
            {
                LogCrash(ex); _connectedAppId = 0;
                if (_lastSelectedAppId == appId)
                {
                    if (StatusText != null) StatusText.Text = $"Не удалось подключиться к Steam ({ex.Message}).";
                    if (_achievements.Count == 0)
                    {
                        await LoadAchievementsFallbackPreviewAsync(appId);
                        UpdateEmptyAchievementsOverlay(requiresLaunchToView: true);
                    }
                }
            }
            finally
            {
                if (statsReceivedHandler != null)
                    SteamUserStats.OnUserStatsReceived -= statsReceivedHandler;

                if (generation == _connectGeneration)
                {
                    _isConnectingSteam = false;
                    UpdateConnectionButtonsState();
                }

                if (lockAcquired)
                {
                    _steamLock.Release();
                    lockAcquired = false;
                }

                if (generation == _connectGeneration &&
                    !ct.IsCancellationRequested &&
                    !Dispatcher.HasShutdownStarted &&
                    SteamClient.IsValid &&
                    _connectedAppId == appId)
                {
                    StartGameProcessMonitor(appId);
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
                if (_achSortMode is "RarityAsc" or "RarityDesc")
                    RebuildDisplayedAchievements();
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private void RefreshAchievementsFromSteam()
        {
            try
            {
                FillAchievementsList(SafeReadSteamAchievements());
                _ = LoadRarityForCurrentAchievementsAsync(_lastSelectedAppId, _iconCts?.Token ?? CancellationToken.None);
            }
            catch (Exception ex) { LogCrash(ex); if (StatusText != null) StatusText.Text = $"Ошибка обновления: {ex.Message}"; }
        }

        private void FillAchievementsList(List<Achievement> rawList)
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
                    UnlockTime = isUnlocked ? ach.UnlockTime : null,
                    IsHidden = string.IsNullOrWhiteSpace(desc),
                    IsDlcAchievement = DetectDlcAchievement(achId, desc),
                    RawAchievement = ach
                });
            }

            ReplaceAchievementsList(items);
            if (StatusText != null)
            {
                StatusText.Text = _achievements.Count == 0
                    ? "У этой игры нет достижений."
                    : $"Открыто: {unlockedCount} из {_achievements.Count} | Аккаунт: {SteamClient.Name}";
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
                StatusText.Text = SteamClient.IsValid ? $"Открыто: {unlockedNow} из {_achievements.Count} (автосохранение...)" : $"Открыто: {unlockedNow} из {_achievements.Count}";
            ScheduleAutoSave(appId);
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

        private async Task AutoSaveAchievementsAsync(uint expectedAppId)
        {
            if (!SteamClient.IsValid || _currentGame == null || _connectedAppId != expectedAppId || _lastSelectedAppId != expectedAppId) return;
            await _steamLock.WaitAsync();
            try
            {
                if (!SteamClient.IsValid || _currentGame == null || _connectedAppId != expectedAppId || _lastSelectedAppId != expectedAppId) return;
                var fresh = SafeReadSteamAchievements().GroupBy(a => a.Identifier).ToDictionary(g => g.Key, g => g.First());
                bool anyChanged = false;
                foreach (var item in _achievements)
                {
                    if (string.IsNullOrWhiteSpace(item.Id) || !fresh.TryGetValue(item.Id, out var ach)) continue;
                    if (item.IsUnlocked && !ach.State) { ach.Trigger(); anyChanged = true; }
                    else if (!item.IsUnlocked && ach.State) { ach.Clear(); anyChanged = true; }
                }
                if (anyChanged)
                {
                    SteamUserStats.StoreStats();
                    await Task.Delay(300);
                }
                fresh = SafeReadSteamAchievements().GroupBy(a => a.Identifier).ToDictionary(g => g.Key, g => g.First());
                _isSyncingAchievements = true;
                int unlockedCount = 0;
                try
                {
                    foreach (var item in _achievements)
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State; item.UnlockTime = ach.State ? ach.UnlockTime : null;
                            ApplyAchievementIconForState(expectedAppId, item);
                            if (ach.State) unlockedCount++;
                        }
                }
                finally { _isSyncingAchievements = false; }
                RebuildDisplayedAchievements();
                if (StatusText != null) StatusText.Text = $"Открыто: {unlockedCount} из {_achievements.Count} | Аккаунт: {SteamClient.Name}";
            }
            catch (Exception ex) { LogCrash(ex); if (StatusText != null) StatusText.Text = $"Ошибка автосинхронизации: {ex.Message}"; }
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

                if (SteamClient.IsValid && _connectedAppId == appId)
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
                var diskHits = new ConcurrentBag<(AchievementItem Item, BitmapSource Bmp)>();
                var toLoad = new List<AchievementItem>();

                await Task.Run(() =>
                {
                    foreach (var item in items)
                    {
                        if (ct.IsCancellationRequested || string.IsNullOrWhiteSpace(item.Id)) continue;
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
                foreach (var (item, bmp) in diskHits) item.Icon = bmp;
                if (toLoad.Count == 0) return;

                if (SteamClient.IsValid && _connectedAppId == appId && _lastSelectedAppId == appId)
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
            if (ct.IsCancellationRequested || !SteamClient.IsValid || _connectedAppId != appId ||
                _lastSelectedAppId != appId || string.IsNullOrWhiteSpace(item.Id) || item.Icon != null)
                return false;

            string flightKey = $"steam:{appId}:{item.Id}:{item.IsUnlocked}";
            if (!_inFlightIcons.TryAdd(flightKey, 0)) return false;
            try
            {
                Steamworks.Data.Image? imageResult = await item.RawAchievement.GetIconAsync(8000);
                if (!imageResult.HasValue) return false;

                Steamworks.Data.Image image = imageResult.Value;
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return false;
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
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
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
                ShowToast("Сначала загрузите достижения игры.", isError: true);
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
            if (_lastSelectedAppId != 0 && SteamClient.IsValid && _connectedAppId == _lastSelectedAppId)
                ScheduleAutoSave(_lastSelectedAppId);
        }

        private async void BtnLockAll_Click(object sender, RoutedEventArgs e)
        {
            var currentGame = _currentGame;
            if (currentGame == null || !IsSteamConnectedToCurrentGame())
            {
                MessageBox.Show("Сначала подключитесь к выбранной игре через «Действия → Подключиться к игре».");
                return;
            }

            uint expectedAppId = currentGame.AppId;
            if (_settings.ConfirmBulkActions && MessageBox.Show($"Сбросить все достижения для «{currentGame.Name}»?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _autoSaveTimer?.Stop();
            await _steamLock.WaitAsync();
            try
            {
                if (!IsSteamConnectedToCurrentGame() || _currentGame?.AppId != expectedAppId)
                {
                    if (StatusText != null) StatusText.Text = "Выбранная игра изменилась. Подключитесь к ней ещё раз.";
                    return;
                }

                foreach (var ach in SafeReadSteamAchievements()) if (ach.State) ach.Clear();
                SteamUserStats.ResetAll(false);
                bool stored = SteamUserStats.StoreStats();
                await Task.Delay(500);
                if (!IsSteamConnectedToCurrentGame() || _currentGame?.AppId != expectedAppId)
                {
                    if (StatusText != null) StatusText.Text = "Сессия Steam изменилась до завершения сброса.";
                    return;
                }
                var fresh = SafeReadSteamAchievements().GroupBy(a => a.Identifier).ToDictionary(g => g.Key, g => g.First());
                _isSyncingAchievements = true;
                int stillUnlocked = 0;
                try
                {
                    foreach (var item in _achievements)
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State; item.UnlockTime = ach.State ? ach.UnlockTime : null;
                            ApplyAchievementIconForState(_lastSelectedAppId, item);
                            if (ach.State) stillUnlocked++;
                        }
                }
                finally { _isSyncingAchievements = false; }
                RebuildDisplayedAchievements();
                if (StatusText != null)
                    StatusText.Text = !stored ? "Не удалось сохранить изменения." : stillUnlocked == 0 ? $"Все достижения сброшены! (0 из {_achievements.Count})" : $"Осталось открыто: {stillUnlocked} из {_achievements.Count}.";
            }
            catch (Exception ex) { LogCrash(ex); MessageBox.Show($"Ошибка сброса: {ex.Message}"); }
            finally { _steamLock.Release(); }
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var currentGame = _currentGame;
            if (currentGame == null || !IsSteamConnectedToCurrentGame())
            {
                MessageBox.Show("Сначала подключитесь к выбранной игре через «Действия → Подключиться к игре».");
                return;
            }

            uint expectedAppId = currentGame.AppId;
            _autoSaveTimer?.Stop();
            await _steamLock.WaitAsync();
            try
            {
                if (!IsSteamConnectedToCurrentGame() || _currentGame?.AppId != expectedAppId)
                {
                    if (StatusText != null) StatusText.Text = "Выбранная игра изменилась. Подключитесь к ней ещё раз.";
                    return;
                }

                var fresh = SafeReadSteamAchievements().GroupBy(a => a.Identifier).ToDictionary(g => g.Key, g => g.First());
                foreach (var item in _achievements)
                {
                    if (string.IsNullOrWhiteSpace(item.Id) || !fresh.TryGetValue(item.Id, out var ach)) continue;
                    if (item.IsUnlocked && !ach.State) ach.Trigger(); else if (!item.IsUnlocked && ach.State) ach.Clear();
                }
                SteamUserStats.StoreStats();
                await Task.Delay(300);
                if (!IsSteamConnectedToCurrentGame() || _currentGame?.AppId != expectedAppId)
                {
                    if (StatusText != null) StatusText.Text = "Сессия Steam изменилась до завершения сохранения.";
                    return;
                }
                fresh = SafeReadSteamAchievements().GroupBy(a => a.Identifier).ToDictionary(g => g.Key, g => g.First());
                _isSyncingAchievements = true;
                int unlockedCount = 0;
                try
                {
                    foreach (var item in _achievements)
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State; item.UnlockTime = ach.State ? ach.UnlockTime : null;
                            ApplyAchievementIconForState(_lastSelectedAppId, item);
                            if (ach.State) unlockedCount++;
                        }
                }
                finally { _isSyncingAchievements = false; }
                RebuildDisplayedAchievements();
                if (StatusText != null) StatusText.Text = $"Сохранено! Открыто: {unlockedCount} из {_achievements.Count}";
                ShowToast($"Сохранено в Steam ({unlockedCount}/{_achievements.Count})");
            }
            catch (Exception ex) { LogCrash(ex); MessageBox.Show($"Ошибка сохранения: {ex.Message}"); }
            finally { _steamLock.Release(); }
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
                    : "Ищу описание в Steam Community...";
            }

            if (AchDetailStatusText != null)
                AchDetailStatusText.Text = item.IsUnlocked ? "Открыто" : "Закрыто";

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

            string gameName = _currentGame?.Name ?? SelectedGameTitle?.Text ?? string.Empty;
            string achName = string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name;
            string baseQuery = $"{gameName} {achName} achievement".Trim();

            var videos = new List<AchievementVideoLink>
            {
                new AchievementVideoLink
                {
                    Title = "Гайд (YouTube)",
                    Subtitle = "Поиск по видео",
                    Url = $"https://www.youtube.com/results?search_query={WebUtility.UrlEncode(baseQuery + " guide")}"
                },
                new AchievementVideoLink
                {
                    Title = "На русском",
                    Subtitle = "Как получить",
                    Url = $"https://www.youtube.com/results?search_query={WebUtility.UrlEncode($"{gameName} {achName} достижение как получить")}"
                },
                new AchievementVideoLink
                {
                    Title = "Короткий разбор",
                    Subtitle = "Walkthrough / Shorts",
                    Url = $"https://www.youtube.com/results?search_query={WebUtility.UrlEncode(baseQuery + " walkthrough")}"
                }
            };

            if (AchDetailVideosList != null)
                AchDetailVideosList.ItemsSource = videos;

            if (AchievementDetailOverlay != null)
                AchievementDetailOverlay.Visibility = Visibility.Visible;

            if (_currentGame != null)
            {
                uint appId = _currentGame.AppId;
                _ = LoadAchievementMetaAndVideosAsync(appId, item, gameName, videos, needsDescription, ct);
            }
        }

        private async Task LoadAchievementMetaAndVideosAsync(
            uint appId,
            AchievementItem item,
            string gameName,
            List<AchievementVideoLink> videoSlots,
            bool needsDescription,
            CancellationToken ct)
        {
            if (needsDescription)
            {
                var (foundName, foundDesc) = await FetchAchievementInfoFromSteamAsync(appId, item.Id, item.Name, ct);
                if (!ct.IsCancellationRequested && _selectedDetailAchievement == item)
                {
                    if (!string.IsNullOrWhiteSpace(foundName) && string.Equals(item.Name, item.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        item.Name = foundName;
                        if (AchDetailTitle != null) AchDetailTitle.Text = foundName;
                    }

                    if (!string.IsNullOrWhiteSpace(foundDesc))
                    {
                        item.Description = foundDesc;
                        if (AchDetailDescription != null) AchDetailDescription.Text = foundDesc;
                    }
                    else if (AchDetailDescription != null && string.IsNullOrWhiteSpace(item.Description))
                    {
                        AchDetailDescription.Text = "Описание в Steam Community не найдено (возможно, достижение скрытое). Посмотрите гайд или видео ниже.";
                    }
                }
            }

            string searchName = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : item.Id;
            string ytQuery = $"{gameName} {searchName} achievement guide".Trim();
            await PopulateYouTubeVideosAsync(ytQuery, videoSlots, ct);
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

        private async Task PopulateYouTubeVideosAsync(string query, List<AchievementVideoLink> slots, CancellationToken ct)
        {
            try
            {
                string searchUrl = $"https://www.youtube.com/results?search_query={WebUtility.UrlEncode(query)}";
                string html = await _iconHttpClient.GetStringAsync(searchUrl, ct);

                var found = new List<(string VideoId, string Title, string Channel)>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                var blocks = html.Split("\"videoRenderer\":{", StringSplitOptions.RemoveEmptyEntries);
                for (int b = 1; b < blocks.Length && found.Count < slots.Count; b++)
                {
                    string chunk = blocks[b];
                    if (chunk.Length > 4000) chunk = chunk.Substring(0, 4000);

                    var vidMatch = Regex.Match(chunk, @"""videoId"":""([a-zA-Z0-9_-]{11})""");
                    if (!vidMatch.Success) continue;

                    string vid = vidMatch.Groups[1].Value;
                    if (!seen.Add(vid)) continue;

                    string title = "Видео-гайд на YouTube";
                    var titleMatch = Regex.Match(chunk, @"""title"":\{""runs"":\[\{""text"":""((?:\\.|[^""])+)""");
                    if (titleMatch.Success)
                        title = WebUtility.HtmlDecode(Regex.Unescape(titleMatch.Groups[1].Value));

                    string channel = "YouTube";
                    var chMatch = Regex.Match(chunk, @"""ownerText"":\{""runs"":\[\{""text"":""((?:\\.|[^""])+)""");
                    if (chMatch.Success)
                        channel = WebUtility.HtmlDecode(Regex.Unescape(chMatch.Groups[1].Value));

                    found.Add((vid, title, channel));
                }

                for (int i = 0; i < Math.Min(found.Count, slots.Count); i++)
                {
                    if (ct.IsCancellationRequested) return;
                    var (vid, title, channel) = found[i];
                    var slot = slots[i];

                    slot.Title = title;
                    slot.Subtitle = channel;
                    slot.Url = $"https://www.youtube.com/watch?v={vid}";

                    try
                    {
                        byte[] thumbBytes = await _iconHttpClient.GetByteArrayAsync(
                            $"https://i.ytimg.com/vi/{vid}/mqdefault.jpg", ct);
                        var bmp = DecodeBitmap(thumbBytes);
                        if (bmp != null && !ct.IsCancellationRequested)
                            await Dispatcher.InvokeAsync(() => slot.Thumbnail = bmp);
                    }
                    catch { }
                }
            }
            catch { }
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
            if (_selectedDetailAchievement == null) return;
            string achName = _selectedDetailAchievement.Name ?? string.Empty;
            string encodedName = WebUtility.UrlEncode(achName);

            string webUrl = _currentGame != null
                ? $"https://steamcommunity.com/app/{_currentGame.AppId}/guides/?searchText={encodedName}"
                : $"https://steamcommunity.com/search/guides/?text={WebUtility.UrlEncode($"{SelectedGameTitle?.Text} {achName}")}";

            OpenSteamOrWebUrl(_settings.OpenLinksInSteam ? $"steam://openurl/{webUrl}" : webUrl);
        }

        private void BtnAchGuideGoogle_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedDetailAchievement == null) return;
            string gameName = _currentGame?.Name ?? SelectedGameTitle?.Text ?? string.Empty;
            string query = $"{gameName} {_selectedDetailAchievement.Name} achievement guide".Trim();
            OpenSteamOrWebUrl($"https://www.google.com/search?q={WebUtility.UrlEncode(query)}");
        }

        private void BtnOpenAchVideo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string url && !string.IsNullOrWhiteSpace(url))
                OpenSteamOrWebUrl(url);
        }

        protected override void OnClosed(EventArgs e)
        {
            SaveSettings();
            StopSteamCallbackPump();
            _gameProcessMonitorTimer?.Stop();

            _autoSaveTimer?.Stop();
            _sidebarTimer?.Stop();
            _toastTimer?.Stop();
            _placeholderTimer?.Stop();
            _seasonTimer?.Stop();
            _seasonStopwatch.Stop();
            _prefetchCts?.Cancel(); _prefetchCts?.Dispose();
            _videoLoadCts?.Cancel(); _videoLoadCts?.Dispose();
            _connectCts?.Cancel(); _connectCts?.Dispose();
            _achDetailCts?.Cancel(); _achDetailCts?.Dispose();
            _licenseScanCts?.Cancel(); _licenseScanCts?.Dispose();
            _gameTypeScanCts?.Cancel(); _gameTypeScanCts?.Dispose();
            _iconCts?.Cancel(); _iconCts?.Dispose();
            _detailsCts?.Cancel(); _detailsCts?.Dispose();
            _updateCts?.Cancel(); _updateCts?.Dispose();
            _preloader.Stop();

            if (_steamLock.Wait(0))
            {
                try
                {
                    if (SteamClient.IsValid)
                        SteamClient.Shutdown();
                }
                catch (Exception ex) { LogCrash(ex); }
                finally
                {
                    Environment.SetEnvironmentVariable("SteamAppId", null);
                    Environment.SetEnvironmentVariable("SteamGameId", null);
                    _steamLock.Release();
                }
            }
            else
            {
                _ = Task.Run(async () =>
                {
                    bool acquired = false;
                    try
                    {
                        await _steamLock.WaitAsync();
                        acquired = true;
                        if (SteamClient.IsValid)
                            SteamClient.Shutdown();
                    }
                    catch (Exception ex) { LogCrash(ex); }
                    finally
                    {
                        Environment.SetEnvironmentVariable("SteamAppId", null);
                        Environment.SetEnvironmentVariable("SteamGameId", null);
                        if (acquired)
                            _steamLock.Release();
                    }
                });
            }

            base.OnClosed(e);
        }
    
    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        SidebarTabController.HandlePreviewKeyDown(e, null!, SidebarColumn, _tabSettings);
    }
}
}
