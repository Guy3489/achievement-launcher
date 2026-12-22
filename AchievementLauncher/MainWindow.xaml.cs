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
                await OpenOfficialReleaseVideoInsideAreaAsync(forceReload: true);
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

        private static string BuildReleaseVideoPlayerHtml(string videoUrl, string fallbackUrl = "")
        {
            string p = System.IO.Path.Combine(AppContext.BaseDirectory, "ReleaseVideoPlayer.html");
            string tpl = File.Exists(p)
                ? File.ReadAllText(p, Encoding.UTF8)
                : "<!doctype html><html><head><meta charset=\"utf-8\"><style>" +
                  "html,body{margin:0;width:100%;height:100%;background:#0f1115;color:#e6edf3;display:flex;align-items:center;justify-content:center;font:500 14px/1.4 \"Segoe UI\",sans-serif;overflow:hidden}" +
                  "video{width:100%;height:100%;background:#0f1115;object-fit:contain}" +
                  ".box{text-align:center;display:none;flex-direction:column;align-items:center;gap:12px}" +
                  "button{background:#e11d48;color:#fff;border:0;border-radius:7px;padding:9px 18px;font:600 13px/1 \"Segoe UI\",sans-serif;cursor:pointer}" +
                  "</style></head><body><video id=\"v\" controls autoplay muted playsinline preload=\"auto\"></video>" +
                  "<div id=\"fb\" class=\"box\"><div>Трейлер недоступен</div><button type=\"button\" onclick=\"window.chrome?.webview?.postMessage('open_external')\">Открыть в браузере</button></div>" +
                  "<script>const src=__VIDEO_URL_JSON__;const v=document.getElementById('v');const fb=document.getElementById('fb');" +
                  "function showFb(){v.style.display='none';fb.style.display='flex';}" +
                  "if(!src){showFb();}else{const t=setTimeout(showFb,6000);v.addEventListener('canplay',()=>clearTimeout(t),{once:true});" +
                  "v.addEventListener('error',()=>{clearTimeout(t);showFb();},{once:true});v.src=src;v.load();}</script></body></html>";

            if (!tpl.Contains("__VIDEO_URL_JSON__", StringComparison.Ordinal))
                return FallbackVideoHtml;

            return tpl
                .Replace("__VIDEO_URL_JSON__", JsonSerializer.Serialize(videoUrl ?? ""))
                .Replace("__FALLBACK_URL_JSON__", JsonSerializer.Serialize(fallbackUrl ?? ""));
        }

        private async Task EnsureReleaseVideoWebViewAsync(Microsoft.Web.WebView2.Wpf.WebView2 videoView)
        {
            if (!_releaseVideoWebViewReady)
            {
                var env = await CoreWebView2Environment.CreateAsync(
                    null,
                    null,
                    new CoreWebView2EnvironmentOptions
                    {
                        AdditionalBrowserArguments = "--enable-gpu-rasterization --enable-zero-copy --ignore-gpu-blocklist"
                    });
                await videoView.EnsureCoreWebView2Async(env);
                _releaseVideoWebViewReady = true;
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

        enum TrailerSourceKind{DirectVideo,YouTubeEmbed,None} private sealed record CachedVideoInfo(string Title,TrailerSourceKind Kind,string[] Candidates,DateTimeOffset ExpiresAt);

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

                    await _videoPrefetchGate.WaitAsync(ct).ConfigureAwait(false);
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
            linked.CancelAfter(TimeSpan.FromSeconds(4));

            string? movieName = null;
            string? mp4Low = null, mp4Max = null, webmMax = null, hlsUrl = null;

            foreach (string lang in new[] { "russian", "english" })
            {
                string url = $"https://store.steampowered.com/api/appdetails?appids={appId}&l={lang}";
                string json = await _iconHttpClient.GetStringAsync(url, linked.Token).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);

                if (!doc.RootElement.TryGetProperty(appId.ToString(), out var entry) ||
                    !entry.TryGetProperty("success", out var ok) || !ok.GetBoolean() ||
                    !entry.TryGetProperty("data", out var data) ||
                    !data.TryGetProperty("movies", out var movies) || movies.GetArrayLength() == 0)
                    continue;

                var movie = movies[0];
                if (movie.TryGetProperty("name", out var n)) movieName = n.GetString();
                if (movie.TryGetProperty("mp4", out var mp4))
                {
                    if (mp4.TryGetProperty("480", out var l) && !string.IsNullOrWhiteSpace(l.GetString())) mp4Low = l.GetString();
                    if (mp4.TryGetProperty("max", out var m) && !string.IsNullOrWhiteSpace(m.GetString())) mp4Max = m.GetString();
                }
                if (movie.TryGetProperty("webm", out var webm) && webm.TryGetProperty("max", out var w) && !string.IsNullOrWhiteSpace(w.GetString()))
                    webmMax = w.GetString();
                if (movie.TryGetProperty("hls_h264", out var hls) && hls.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(hls.GetString()))
                    hlsUrl = hls.GetString();

                var list = new[] { mp4Max, mp4Low, webmMax, hlsUrl }
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (list.Length > 0)
            return new CachedVideoInfo(movieName ?? $"AppID {appId}", TrailerSourceKind.DirectVideo, list!, DateTimeOffset.UtcNow.AddMinutes(30));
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
                        "document.querySelectorAll('video').forEach(v => { v.play().catch(() => {}); });");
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
                await EnsureReleaseVideoWebViewAsync(videoView);

                string? videoUrl = null;
                string? movieName = null;

                if (_videoCache.TryGetValue(appId, out var cached) &&
                    cached.ExpiresAt > DateTimeOffset.UtcNow &&
                    cached.Candidates.Length > 0)
                {
                    videoUrl = cached.Candidates[0];
                    movieName = cached.Title;
                }
                else
                {
                    var fetched = await FetchVideoInfoAsync(appId, ct);
                    if (fetched != null && fetched.Candidates.Length > 0)
                    {
                        _videoCache[appId] = fetched;
                        videoUrl = fetched.Candidates[0];
                        movieName = fetched.Title;
                    }
                }

                if (ct.IsCancellationRequested || loadGen != _videoLoadGen || _activeVideoAppId != appId)
                    return;

                _loadedVideoAppId = appId;

                if (string.IsNullOrWhiteSpace(videoUrl))
                {
                    videoView.NavigateToString(FallbackVideoHtml);
                    return;
                }

                if (titleBlock != null && !string.IsNullOrWhiteSpace(movieName))
                    titleBlock.Text = "Официальный трейлер";

                string html = BuildReleaseVideoPlayerHtml(videoUrl);
                videoView.NavigateToString(html);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (loadGen == _videoLoadGen && _activeVideoAppId == appId)
                    videoView.NavigateToString(FallbackVideoHtml);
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
                _ = OpenOfficialReleaseVideoInsideAreaAsync(forceReload: true);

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
    }
}
