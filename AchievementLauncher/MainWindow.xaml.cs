using AchievementLauncher.Services;
using Steamworks;
using Steamworks.Data;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;

namespace AchievementLauncher
{
    public class AchievementItem : INotifyPropertyChanged
    {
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

        public Achievement RawAchievement { get; set; }

        private BitmapSource? _icon;
        public BitmapSource? Icon
        {
            get => _icon;
            set
            {
                _icon = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private const double BaseWidth = 1140.0;
        private const double BaseHeight = 720.0;
        private const double MaxFullscreenScale = 1.22;

        private sealed class AchievementIconManifestEntry
        {
            public string? Closed { get; set; }
            public string? Open { get; set; }
        }

        private sealed class AppSettings
        {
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
            string BgMain,
            string BgPanel,
            string BgElevated,
            string BgHover,
            string BgSelected,
            string BgAchItem,
            string BgAchUnlocked,
            string BgAchUnlockedHover,
            string BgBannerSlot,
            string BgOverlay,
            string BorderSubtle,
            string BorderControl,
            string TextPrimary,
            string TextSecondary,
            string TextDescription,
            string AccentBlue,
            string AccentGreen,
            string AccentRed,
            string ScrollThumb,
            string ScrollThumbHover,
            string ScrollThumbDrag,
            string Label,
            string EffectKind);

        private static readonly HttpClient _iconHttpClient = CreateIconHttpClient();
        private static readonly string AppDataDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher");
        private static readonly string IconsCacheDir = System.IO.Path.Combine(AppDataDir, "cache", "icons");
        private static readonly string SettingsPath = System.IO.Path.Combine(AppDataDir, "settings.json");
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
        private readonly ConcurrentDictionary<string, byte> _inFlightIcons = new();
        private readonly SemaphoreSlim _steamLock = new(1, 1);
        private readonly SemaphoreSlim _visibleIconSemaphore = new(16);
        private readonly SemaphoreSlim _bgIconSemaphore = new(8);
        private readonly SmartPreloader _preloader = new();
        private readonly GitHubUpdateService _updateService = new();
        private readonly List<SeasonParticle> _seasonParticles = new();
        private readonly Stopwatch _seasonStopwatch = new();

        private List<SteamGame> _allGames = new();
        private readonly ObservableCollection<AchievementItem> _achievements = new();
        private SteamGame? _currentGame;
        private AppSettings _settings = new();
        private uint _lastSelectedAppId;
        private uint _connectedAppId;
        private uint _autoSaveAppId;
        private bool _showOnlyInstalled = true;
        private bool _isSidebarOpen = true;
        private bool _isGamesLoaded;
        private bool _isLoadingSettings;
        private bool _restoredLastGame;
        private bool _isSyncingAchievements;
        private bool _isDownloadingUpdate;
        private int _lastPlaceholderIndex = -1;
        private double _lastSeasonSeconds;
        private string _activeEffectKind = "none";
        private CancellationTokenSource? _iconCts;
        private CancellationTokenSource? _updateCts;
        private ScrollViewer? _achievementsScrollViewer;
        private DispatcherTimer? _sidebarTimer;
        private DispatcherTimer? _toastTimer;
        private DispatcherTimer? _placeholderTimer;
        private DispatcherTimer? _seasonTimer;
        private DispatcherTimer? _autoSaveTimer;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool ShowAppIds
        {
            get => _settings.ShowAppIds;
            set
            {
                _settings.ShowAppIds = value;
                OnPropertyChanged(nameof(ShowAppIds));
            }
        }

        public bool ShowAchievementDescriptions
        {
            get => _settings.ShowAchievementDescriptions;
            set
            {
                _settings.ShowAchievementDescriptions = value;
                OnPropertyChanged(nameof(ShowAchievementDescriptions));
            }
        }

        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private static HttpClient CreateIconHttpClient()
        {
            var handler = new SocketsHttpHandler
            {
                MaxConnectionsPerServer = 24,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            return client;
        }

        private static void LogCrash(Exception? ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(AppDataDir);
                File.AppendAllText(CrashLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n---\n");
            }
            catch { }
        }

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;
            Directory.CreateDirectory(IconsCacheDir);
            AchievementsList.ItemsSource = _achievements;
            AchievementsList.Loaded += AchievementsList_Loaded;

            SizeChanged += MainWindow_SizeChanged;
            StateChanged += MainWindow_StateChanged;
            Loaded += (_, _) => UpdateFullscreenScaling();

            Application.Current.DispatcherUnhandledException += (_, args) =>
            {
                args.Handled = true;
                var ex = args.Exception;
                LogCrash(ex);

                var root = ex;
                while (root?.InnerException != null)
                    root = root.InnerException;

                string typeName = root?.GetType().Name ?? "Exception";
                string message = root?.Message ?? "Unknown error";

                if (root is ArgumentNullException argNull &&
                    string.Equals(argNull.ParamName, "key", StringComparison.Ordinal))
                {
                    if (_achievements.Count == 0 && _lastSelectedAppId != 0)
                        StatusText.Text = "Не удалось прочитать достижения Steam (детали в crash.log).";
                }
                else
                {
                    StatusText.Text = $"Ошибка ({typeName}): {message}";
                }

                Debug.WriteLine(ex?.ToString());
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                args.SetObserved();
                LogCrash(args.Exception);
            };

            StartSearchPlaceholderRotation();
            LoadSettings();
            LoadGames();
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e) =>
            UpdateFullscreenScaling();

        private void MainWindow_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            UpdateFullscreenScaling();

            if (_activeEffectKind != "none" && !_settings.ReducedMotion)
                RebuildSeasonParticles(_activeEffectKind);
        }

        private void UpdateFullscreenScaling()
        {
            if (RootLayoutGrid == null || ActualWidth <= 0 || ActualHeight <= 0)
                return;

            double scale = 1.0;

            if (WindowState == WindowState.Maximized)
            {
                double ratioW = ActualWidth / BaseWidth;
                double ratioH = ActualHeight / BaseHeight;
                double target = Math.Min(ratioW, ratioH);

                scale = 1.0 + (target - 1.0) * 0.45;
                scale = Math.Clamp(scale, 1.0, MaxFullscreenScale);
            }

            if (RootLayoutGrid.LayoutTransform is ScaleTransform st)
            {
                st.ScaleX = scale;
                st.ScaleY = scale;
            }
            else
            {
                RootLayoutGrid.LayoutTransform = new ScaleTransform(scale, scale);
            }

            if (scale > 1.0001)
            {
                RootLayoutGrid.Width = ActualWidth / scale;
                RootLayoutGrid.Height = ActualHeight / scale;
            }
            else
            {
                RootLayoutGrid.ClearValue(WidthProperty);
                RootLayoutGrid.ClearValue(HeightProperty);
            }
        }

        private static string GetCurrentSeasonKey()
        {
            int month = DateTime.Now.Month;
            return month switch
            {
                3 or 4 or 5 => "spring",
                6 or 7 or 8 => "summer",
                9 or 10 or 11 => "autumn",
                _ => "winter"
            };
        }

        private static ThemePalette ResolvePalette(string mode, out bool isSeasonalAuto)
        {
            isSeasonalAuto = false;
            string normalized = (mode ?? "dark").Trim().ToLowerInvariant();
            if (normalized == "seasonal")
            {
                isSeasonalAuto = true;
                normalized = GetCurrentSeasonKey();
            }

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
            var color = (System.Windows.Media.Color)ColorConverter.ConvertFromString(hex);
            Resources[key] = new SolidColorBrush(color);
        }

        private void ApplyTheme()
        {
            var palette = ResolvePalette(_settings.ThemeMode, out bool isAuto);

            SetBrushResource("BgMain", palette.BgMain);
            SetBrushResource("BgPanel", palette.BgPanel);
            SetBrushResource("BgElevated", palette.BgElevated);
            SetBrushResource("BgHover", palette.BgHover);
            SetBrushResource("BgSelected", palette.BgSelected);
            SetBrushResource("BgAchItem", palette.BgAchItem);
            SetBrushResource("BgAchUnlocked", palette.BgAchUnlocked);
            SetBrushResource("BgAchUnlockedHover", palette.BgAchUnlockedHover);
            SetBrushResource("BgBannerSlot", palette.BgBannerSlot);
            SetBrushResource("BgOverlay", palette.BgOverlay);
            SetBrushResource("BorderSubtle", palette.BorderSubtle);
            SetBrushResource("BorderControl", palette.BorderControl);
            SetBrushResource("TextPrimary", palette.TextPrimary);
            SetBrushResource("TextSecondary", palette.TextSecondary);
            SetBrushResource("TextDescription", palette.TextDescription);
            SetBrushResource("AccentBlue", palette.AccentBlue);
            SetBrushResource("AccentGreen", palette.AccentGreen);
            SetBrushResource("AccentRed", palette.AccentRed);
            SetBrushResource("ScrollThumbBrush", palette.ScrollThumb);
            SetBrushResource("ScrollThumbHoverBrush", palette.ScrollThumbHover);
            SetBrushResource("ScrollThumbDragBrush", palette.ScrollThumbDrag);

            ThemeHintText.Text = isAuto
                ? $"По сезону: сейчас {palette.Label.ToLowerInvariant()}"
                : $"Активна тема: {palette.Label}";

            ApplySeasonEffect(palette.EffectKind);

            if (_isGamesLoaded)
                ApplyFilterButtonColors();
        }

        private int NormalizeFps(int fps) => fps switch
        {
            <= 30 => 30,
            <= 60 => 60,
            _ => 120
        };

        private static double GetParticleDensityMultiplier(string? density) =>
            (density ?? "medium").Trim().ToLowerInvariant() switch
            {
                "low" => 0.5,
                "high" => 1.7,
                _ => 1.0
            };

        private static BitmapScalingMode GetBitmapScalingMode(string? quality) =>
            string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase)
                ? BitmapScalingMode.LowQuality
                : BitmapScalingMode.HighQuality;

        private void ApplySeasonEffect(string kind)
        {
            _activeEffectKind = kind;
            _seasonTimer?.Stop();
            _seasonTimer = null;
            _seasonStopwatch.Stop();
            SeasonEffectsCanvas.Children.Clear();
            _seasonParticles.Clear();

            if (kind == "none" || _settings.ReducedMotion) return;

            RebuildSeasonParticles(kind);

            int targetFps = NormalizeFps(_settings.EffectsFps);
            double intervalMs = 1000.0 / targetFps;

            _seasonStopwatch.Restart();
            _seasonTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(intervalMs),
                DispatcherPriority.Render,
                (_, _) => UpdateSeasonParticles(),
                Dispatcher);
            _seasonTimer.Start();
        }

        private void RebuildSeasonParticles(string kind)
        {
            SeasonEffectsCanvas.Children.Clear();
            _seasonParticles.Clear();

            if (_settings.ReducedMotion) return;

            double width = Math.Max(ActualWidth, Width);
            double height = Math.Max(ActualHeight, Height);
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

                double x = rng.NextDouble() * width;
                double y = rng.NextDouble() * height;
                Canvas.SetLeft(visual, x);
                Canvas.SetTop(visual, y);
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

        private static FrameworkElement CreateSnowflake(Random rng, RotateTransform rotate)
        {
            double size = 4 + rng.NextDouble() * 5;
            return new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 226, 242, 255)),
                RenderTransform = rotate,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
        }

        private static FrameworkElement CreateLeaf(Random rng, RotateTransform rotate, string[] palette)
        {
            string hex = palette[rng.Next(palette.Length)];
            var color = (System.Windows.Media.Color)ColorConverter.ConvertFromString(hex);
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

            double width = Math.Max(ActualWidth, Width);
            double height = Math.Max(ActualHeight, Height);
            if (_seasonParticles.Count == 0 || width <= 1 || height <= 1) return;

            foreach (var p in _seasonParticles)
            {
                p.Phase += p.SwaySpeed * dt;
                p.Y += p.SpeedY * dt;
                p.X += Math.Cos(p.Phase) * p.SwayAmplitude * dt;
                p.Angle = (p.Angle + p.SpinSpeed * dt) % 360;
                p.Rotate.Angle = p.Angle;

                if (p.Y > height + 24)
                {
                    p.Y = -18;
                    p.X = Random.Shared.NextDouble() * width;
                }
                if (p.X < -24) p.X = width + 16;
                else if (p.X > width + 24) p.X = -16;

                Canvas.SetLeft(p.Visual, p.X);
                Canvas.SetTop(p.Visual, p.Y);
            }
        }

        private void ApplyFilterButtonColors()
        {
            var selectedBg = (Brush)FindResource("BgSelected");
            var elevatedBg = (Brush)FindResource("BgElevated");
            var primaryFg = (Brush)FindResource("TextPrimary");
            var secondaryFg = (Brush)FindResource("TextSecondary");

            if (_showOnlyInstalled)
            {
                BtnFilterInstalled.Background = selectedBg;
                BtnFilterInstalled.Foreground = primaryFg;
                BtnFilterAll.Background = elevatedBg;
                BtnFilterAll.Foreground = secondaryFg;
            }
            else
            {
                BtnFilterAll.Background = selectedBg;
                BtnFilterAll.Foreground = primaryFg;
                BtnFilterInstalled.Background = elevatedBg;
                BtnFilterInstalled.Foreground = secondaryFg;
            }
        }

        private void SelectComboItemByTag(ComboBox comboBox, string? tag, int fallbackIndex = 0)
        {
            string target = (tag ?? string.Empty).Trim().ToLowerInvariant();
            foreach (ComboBoxItem item in comboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    comboBox.SelectedItem = item;
                    return;
                }
            }
            if (comboBox.Items.Count > 0)
                comboBox.SelectedIndex = Math.Clamp(fallbackIndex, 0, comboBox.Items.Count - 1);
        }

        private void SelectThemeComboItem(string mode) =>
            SelectComboItemByTag(ThemeComboBox, mode, 0);

        private void SelectFpsComboItem(int fps) =>
            SelectComboItemByTag(FpsComboBox, NormalizeFps(fps).ToString(), 1);

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || ThemeComboBox.SelectedItem is not ComboBoxItem item) return;
            _settings.ThemeMode = item.Tag?.ToString() ?? "dark";
            ApplyTheme();
            SaveSettings();
        }

        private void FpsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || FpsComboBox.SelectedItem is not ComboBoxItem item) return;
            if (int.TryParse(item.Tag?.ToString(), out int fps))
            {
                _settings.EffectsFps = NormalizeFps(fps);
                if (_activeEffectKind != "none" && !_settings.ReducedMotion)
                    ApplySeasonEffect(_activeEffectKind);
                SaveSettings();
                ShowToast($"FPS эффектов: {_settings.EffectsFps}");
            }
        }

        private void ParticleDensityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || ParticleDensityComboBox.SelectedItem is not ComboBoxItem item) return;
            _settings.ParticleDensity = item.Tag?.ToString() ?? "medium";
            if (_activeEffectKind != "none" && !_settings.ReducedMotion)
                RebuildSeasonParticles(_activeEffectKind);
            SaveSettings();
            ShowToast($"Плотность частиц: {item.Content}");
        }

        private void BitmapQualityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings || BitmapQualityComboBox.SelectedItem is not ComboBoxItem item) return;
            _settings.BitmapQuality = item.Tag?.ToString() ?? "high";
            ApplyBitmapScalingSettings();
            SaveSettings();
            ShowToast($"Масштабирование: {item.Content}");
        }

        private void ApplyBitmapScalingSettings()
        {
            var mode = GetBitmapScalingMode(_settings.BitmapQuality);
            RenderOptions.SetBitmapScalingMode(GameBanner, mode);
            var backdrop = FindName("GameBannerBackdrop") as System.Windows.Controls.Image;
            if (backdrop != null)
                RenderOptions.SetBitmapScalingMode(backdrop, BitmapScalingMode.LowQuality);
            RenderOptions.SetBitmapScalingMode(AchievementsList, mode);
        }

        private void BtnResetSettings_Click(object sender, RoutedEventArgs e)
        {
            uint prevLastAppId = _settings.LastOpenedAppId;

            _isLoadingSettings = true;
            _settings = new AppSettings { LastOpenedAppId = prevLastAppId };

            SelectThemeComboItem(_settings.ThemeMode);
            SelectFpsComboItem(_settings.EffectsFps);
            SelectComboItemByTag(ParticleDensityComboBox, _settings.ParticleDensity, 1);
            SelectComboItemByTag(BitmapQualityComboBox, _settings.BitmapQuality, 1);

            ChkShowAppIds.IsChecked = _settings.ShowAppIds;
            ChkCompactGames.IsChecked = _settings.CompactGamesList;
            ChkShowAchDescriptions.IsChecked = _settings.ShowAchievementDescriptions;
            ChkReducedMotion.IsChecked = _settings.ReducedMotion;
            ChkConfirmBulkActions.IsChecked = _settings.ConfirmBulkActions;
            ChkRestoreLastGame.IsChecked = _settings.RestoreLastGame;

            _isLoadingSettings = false;

            ApplyTheme();
            ApplySettingsVisuals();
            ApplyBitmapScalingSettings();
            SaveSettings();
            ShowToast("Настройки сброшены по умолчанию");
        }

        private void StartSearchPlaceholderRotation()
        {
            UpdateSearchPlaceholderVisibility();

            _placeholderTimer?.Stop();
            _placeholderTimer = new DispatcherTimer(
                TimeSpan.FromSeconds(4.2),
                DispatcherPriority.Background,
                (_, _) =>
                {
                    if (!string.IsNullOrEmpty(SearchBox.Text))
                    {
                        SearchPlaceholderText.Visibility = Visibility.Collapsed;
                        return;
                    }

                    int nextIndex = Random.Shared.Next(_searchPlaceholders.Length);
                    if (_searchPlaceholders.Length > 1 && nextIndex == _lastPlaceholderIndex)
                        nextIndex = (nextIndex + 1) % _searchPlaceholders.Length;

                    _lastPlaceholderIndex = nextIndex;
                    SearchPlaceholderText.Text = _searchPlaceholders[nextIndex];
                    SearchPlaceholderText.Visibility = Visibility.Visible;
                },
                Dispatcher);

            _placeholderTimer.Start();
        }

        private void UpdateSearchPlaceholderVisibility()
        {
            SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ShowToast(string message, bool isError = false)
        {
            _toastTimer?.Stop();

            ToastText.Text = message;
            ToastBanner.BorderBrush = new SolidColorBrush(
                isError
                    ? System.Windows.Media.Color.FromRgb(0xC9, 0x4A, 0x5A)
                    : ((SolidColorBrush)FindResource("AccentGreen")).Color);
            ToastDot.Fill = new SolidColorBrush(
                isError
                    ? System.Windows.Media.Color.FromRgb(0xE0, 0x52, 0x63)
                    : ((SolidColorBrush)FindResource("AccentGreen")).Color);

            ToastBanner.Visibility = Visibility.Visible;
            ToastBanner.Opacity = 1.0;

            _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(2.8), DispatcherPriority.Normal, (_, _) =>
            {
                _toastTimer?.Stop();
                ToastBanner.Opacity = 0.0;
                ToastBanner.Visibility = Visibility.Collapsed;
            }, Dispatcher);
            _toastTimer.Start();
        }

        private void LoadSettings()
        {
            _isLoadingSettings = true;
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                    if (loaded != null) _settings = loaded;
                }
            }
            catch { }

            _settings.EffectsFps = NormalizeFps(_settings.EffectsFps);
            SelectThemeComboItem(_settings.ThemeMode);
            SelectFpsComboItem(_settings.EffectsFps);
            SelectComboItemByTag(ParticleDensityComboBox, _settings.ParticleDensity, 1);
            SelectComboItemByTag(BitmapQualityComboBox, _settings.BitmapQuality, 1);

            ChkShowAppIds.IsChecked = _settings.ShowAppIds;
            ChkCompactGames.IsChecked = _settings.CompactGamesList;
            ChkShowAchDescriptions.IsChecked = _settings.ShowAchievementDescriptions;
            ChkReducedMotion.IsChecked = _settings.ReducedMotion;
            ChkConfirmBulkActions.IsChecked = _settings.ConfirmBulkActions;
            ChkRestoreLastGame.IsChecked = _settings.RestoreLastGame;

            ApplyTheme();
            ApplySettingsVisuals();
            ApplyBitmapScalingSettings();
            _isLoadingSettings = false;
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        private void ApplySettingsVisuals()
        {
            OnPropertyChanged(nameof(ShowAppIds));
            OnPropertyChanged(nameof(ShowAchievementDescriptions));

            var baseStyle = (Style)FindResource(typeof(ListBoxItem));
            var gameItemStyle = new Style(typeof(ListBoxItem), baseStyle);
            gameItemStyle.Setters.Add(new Setter(Control.PaddingProperty,
                _settings.CompactGamesList ? new Thickness(10, 4, 10, 4) : new Thickness(10, 8, 10, 8)));
            GamesList.ItemContainerStyle = gameItemStyle;
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e) =>
            SettingsOverlay.Visibility = Visibility.Visible;

        private void BtnCloseSettings_Click(object sender, RoutedEventArgs e) =>
            SettingsOverlay.Visibility = Visibility.Collapsed;

        private void SettingsOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
            SettingsOverlay.Visibility = Visibility.Collapsed;

        private void SettingsCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
            e.Handled = true;

        private void SettingChanged(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;
            _settings.ShowAppIds = ChkShowAppIds.IsChecked == true;
            _settings.CompactGamesList = ChkCompactGames.IsChecked == true;
            _settings.ShowAchievementDescriptions = ChkShowAchDescriptions.IsChecked == true;
            _settings.ReducedMotion = ChkReducedMotion.IsChecked == true;
            _settings.ConfirmBulkActions = ChkConfirmBulkActions.IsChecked == true;
            _settings.RestoreLastGame = ChkRestoreLastGame.IsChecked == true;

            ApplySettingsVisuals();
            var palette = ResolvePalette(_settings.ThemeMode, out _);
            ApplySeasonEffect(palette.EffectKind);
            SaveSettings();
        }

        private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloadingUpdate)
            {
                _updateCts?.Cancel();
                UpdateStatusText.Text = "Отмена загрузки...";
                return;
            }

            _updateCts?.Cancel();
            _updateCts?.Dispose();
            _updateCts = new CancellationTokenSource();

            var ct = _updateCts.Token;
            var btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;

            UpdateStatusText.Text = "Проверка обновлений...";

            try
            {
                var info = await _updateService.CheckForUpdateAsync(ct);

                if (!info.HasUpdate || string.IsNullOrWhiteSpace(info.DownloadUrl) || string.IsNullOrWhiteSpace(info.AssetName))
                {
                    UpdateStatusText.Text = $"Актуальная версия ({info.CurrentVersion})";
                    ShowToast($"Установлена актуальная версия {info.CurrentVersion}");
                    return;
                }

                string notesPart = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                    ? string.Empty
                    : $"\n\nЧто нового:\n{info.ReleaseNotes.Trim()}";

                var answer = MessageBox.Show(
                    $"Доступна версия {info.LatestVersion} (текущая: {info.CurrentVersion}).\nСкачать и запустить установщик?{notesPart}",
                    "Обновление Achievement Launcher",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer != MessageBoxResult.Yes)
                {
                    UpdateStatusText.Text = $"Доступна {info.LatestVersion}";
                    return;
                }

                _isDownloadingUpdate = true;
                if (btn != null)
                {
                    btn.Content = "Отменить";
                    btn.IsEnabled = true;
                }

                var progress = new Progress<int>(pct =>
                {
                    UpdateStatusText.Text = $"Скачивание {info.LatestVersion}: {pct}%";
                });

                string installerPath = await _updateService.DownloadInstallerAsync(
                    info.DownloadUrl,
                    info.AssetName,
                    progress,
                    ct);

                UpdateStatusText.Text = "Запуск установщика...";
                ShowToast("Запускаю установщик обновления...");

                GitHubUpdateService.LaunchInstallerAndExit(installerPath);
            }
            catch (OperationCanceledException)
            {
                UpdateStatusText.Text = "Проверка/загрузка отменена";
                ShowToast("Обновление отменено");
            }
            catch (HttpRequestException ex)
            {
                LogCrash(ex);
                UpdateStatusText.Text = "Ошибка сети при проверке GitHub";
                ShowToast("Не удалось связаться с GitHub Releases", isError: true);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                UpdateStatusText.Text = $"Ошибка: {ex.Message}";
                ShowToast($"Ошибка обновления: {ex.Message}", isError: true);
            }
            finally
            {
                _isDownloadingUpdate = false;
                if (btn != null)
                {
                    btn.Content = "Проверить обновления";
                    btn.IsEnabled = true;
                }
                _updateCts?.Dispose();
                _updateCts = null;
            }
        }

        private void BtnClearIconCache_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _iconCache.Clear();
                _manifestCache.Clear();
                if (Directory.Exists(IconsCacheDir))
                {
                    foreach (var file in Directory.GetFiles(IconsCacheDir))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
                StatusText.Text = "Кеш иконок очищен.";
                ShowToast("Кеш иконок очищен");
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка очистки кеша: {ex.Message}";
                ShowToast($"Ошибка очистки кеша: {ex.Message}", isError: true);
            }
        }

        private void AchievementsList_Loaded(object sender, RoutedEventArgs e)
        {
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
            return games
                .Where(g => g != null && g.AppId > 0 && g.IsValidGame && !string.IsNullOrWhiteSpace(g.Name) && !g.Name.StartsWith("appid_", StringComparison.OrdinalIgnoreCase))
                .GroupBy(g => g.AppId)
                .Select(grp =>
                {
                    var installed = grp.FirstOrDefault(x => x.IsInstalled);
                    var chosen = installed ?? grp.First();
                    chosen.IsInstalled = grp.Any(x => x.IsInstalled);
                    return chosen;
                })
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private async void LoadGames()
        {
            await _steamLock.WaitAsync();
            try
            {
                var rawGames = SteamGameLoader.LoadAllLibraryGames() ?? new List<SteamGame>();
                _allGames = NormalizeGamesList(rawGames);
                _isGamesLoaded = true;
                ApplyGamesFilter();

                StatusText.Text = _allGames.Count > 0
                    ? $"Найдено игр: {_allGames.Count}"
                    : "Не удалось найти игры Steam.";

                var unnamedGames = rawGames
                    .Where(g => g != null && g.IsValidGame && (g.Name ?? string.Empty).StartsWith("appid_", StringComparison.OrdinalIgnoreCase))
                    .GroupBy(g => g.AppId)
                    .Select(grp => grp.First())
                    .ToList();

                if (unnamedGames.Count > 0)
                {
                    using var throttler = new SemaphoreSlim(5);
                    var tasks = unnamedGames.Select(async g =>
                    {
                        await throttler.WaitAsync();
                        try
                        {
                            await SteamGameLoader.FetchGameDetailsAsync(g);
                        }
                        catch (Exception ex) { LogCrash(ex); }
                        finally
                        {
                            throttler.Release();
                        }
                    });

                    await Task.WhenAll(tasks);

                    var merged = rawGames.Concat(unnamedGames);
                    _allGames = NormalizeGamesList(merged);
                    ApplyGamesFilter();
                }

                try
                {
                    _preloader.StartBackgroundPreload(_allGames, game =>
                    {
                        if (game == null || game.AppId == 0) return;
                        try
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (_lastSelectedAppId == game.AppId)
                                {
                                    SelectedGameTitle.Text = game.Name ?? string.Empty;
                                    UpdateMetaAndDescription(game);
                                }
                            });
                        }
                        catch (Exception ex) { LogCrash(ex); }
                    });
                }
                catch (Exception ex) { LogCrash(ex); }
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                StatusText.Text = $"Ошибка загрузки игр: {ex.Message}";
            }
            finally
            {
                _steamLock.Release();
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSearchPlaceholderVisibility();
            ApplyGamesFilter();
        }

        private void BtnFilterInstalled_Click(object sender, RoutedEventArgs e)
        {
            _showOnlyInstalled = true;
            ApplyFilterButtonColors();
            ApplyGamesFilter();
        }

        private void BtnFilterAll_Click(object sender, RoutedEventArgs e)
        {
            _showOnlyInstalled = false;
            ApplyFilterButtonColors();
            ApplyGamesFilter();
        }

        private void UpdateFilterCounters(IReadOnlyList<SteamGame> snapshot)
        {
            if (!_isGamesLoaded) return;

            int installedCount = snapshot.Count(g => g.IsInstalled);
            int allCount = snapshot.Count;

            BtnFilterInstalled.Content = $"Установленные ({installedCount})";
            BtnFilterAll.Content = $"Все игры ({allCount})";
        }

        private void ApplyGamesFilter()
        {
            var snapshot = _allGames;
            UpdateFilterCounters(snapshot);
            ApplyFilterButtonColors();

            string query = SearchBox.Text.Trim().ToLowerInvariant();
            IEnumerable<SteamGame> filtered = snapshot;

            if (_showOnlyInstalled)
                filtered = filtered.Where(g => g.IsInstalled);

            if (!string.IsNullOrEmpty(query))
                filtered = filtered.Where(g => (g.Name ?? string.Empty).ToLowerInvariant().Contains(query) || g.AppId.ToString().Contains(query));

            var list = filtered.ToList();
            GamesList.ItemsSource = list;

            if (!_restoredLastGame && _settings.RestoreLastGame && _settings.LastOpenedAppId != 0)
            {
                var match = list.FirstOrDefault(g => g.AppId == _settings.LastOpenedAppId);
                if (match != null)
                {
                    _restoredLastGame = true;
                    GamesList.SelectedItem = match;
                }
            }
        }

        private TranslateTransform EnsureSidebarContentTranslate()
        {
            if (SidebarPanel.Child is FrameworkElement content)
            {
                if (content.RenderTransform is TranslateTransform existing)
                    return existing;

                var transform = new TranslateTransform(0, 0);
                content.RenderTransform = transform;
                return transform;
            }

            if (SidebarPanel.RenderTransform is TranslateTransform fallback)
                return fallback;

            var panelTransform = new TranslateTransform(0, 0);
            SidebarPanel.RenderTransform = panelTransform;
            return panelTransform;
        }

        private void BtnBackToGames_Click(object sender, RoutedEventArgs e)
        {
            if (_isSidebarOpen) return;

            BtnToggleSidebar_Click(sender, e);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                if (GamesList.SelectedItem != null)
                    GamesList.ScrollIntoView(GamesList.SelectedItem);
            }), DispatcherPriority.Input);
        }

        private void SetBackButtonVisible(bool visible, bool animate)
        {
            if (!animate || _settings.ReducedMotion)
            {
                BtnBackToGames.BeginAnimation(UIElement.OpacityProperty, null);
                BtnBackToGames.Opacity = visible ? 1.0 : 0.0;
                BtnBackToGames.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            if (visible)
            {
                BtnBackToGames.Visibility = Visibility.Visible;
                var anim = new System.Windows.Media.Animation.DoubleAnimation
                {
                    From = BtnBackToGames.Opacity,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(160),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                BtnBackToGames.BeginAnimation(UIElement.OpacityProperty, anim);
            }
            else
            {
                var anim = new System.Windows.Media.Animation.DoubleAnimation
                {
                    From = BtnBackToGames.Opacity,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(120),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                anim.Completed += (_, _) =>
                {
                    if (!_isSidebarOpen) return;
                    BtnBackToGames.Visibility = Visibility.Collapsed;
                };
                BtnBackToGames.BeginAnimation(UIElement.OpacityProperty, anim);
            }
        }

        private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
        {
            _sidebarTimer?.Stop();

            bool opening = !_isSidebarOpen;
            _isSidebarOpen = opening;

            const double targetWidth = 305;
            var contentTranslate = EnsureSidebarContentTranslate();
            contentTranslate.BeginAnimation(TranslateTransform.XProperty, null);

            if (_settings.ReducedMotion)
            {
                SidebarPanel.ClipToBounds = true;
                if (opening)
                {
                    SidebarColumn.Width = new GridLength(targetWidth, GridUnitType.Pixel);
                    SidebarPanel.Visibility = Visibility.Visible;
                    SidebarPanel.Opacity = 1.0;
                    MainContentGrid.Margin = new Thickness(24, 20, 24, 20);
                    BtnBackToGames.Visibility = Visibility.Collapsed;
                }
                else
                {
                    SidebarPanel.Visibility = Visibility.Collapsed;
                    SidebarColumn.Width = new GridLength(0, GridUnitType.Pixel);
                    MainContentGrid.Margin = new Thickness(52, 20, 24, 20);
                    BtnBackToGames.Visibility = Visibility.Visible;
                }
                contentTranslate.X = 0;
                return;
            }

            double startWidth = SidebarColumn.Width.IsAbsolute
                ? SidebarColumn.Width.Value
                : (SidebarPanel.Visibility == Visibility.Visible && SidebarPanel.ActualWidth > 0
                    ? SidebarPanel.ActualWidth
                    : (opening ? 0 : targetWidth));

            double endWidth = opening ? targetWidth : 0;

            SidebarPanel.ClipToBounds = true;
            SidebarPanel.Visibility = Visibility.Visible;
            SidebarPanel.BeginAnimation(MaxWidthProperty, null);
            SidebarPanel.MaxWidth = targetWidth;

            if (opening)
            {
                MainContentGrid.Margin = new Thickness(24, 20, 24, 20);
                BtnBackToGames.Visibility = Visibility.Collapsed;
            }

            int fps = NormalizeFps(_settings.EffectsFps);
            double tickMs = 1000.0 / fps;
            TimeSpan duration = fps switch
            {
                <= 30 => TimeSpan.FromMilliseconds(130),
                <= 60 => TimeSpan.FromMilliseconds(190),
                _ => TimeSpan.FromMilliseconds(250)
            };

            var stopwatch = Stopwatch.StartNew();
            var ease = fps switch
            {
                <= 30 => (IEasingFunction)new QuadraticEase { EasingMode = EasingMode.EaseOut },
                <= 60 => new CubicEase { EasingMode = EasingMode.EaseInOut },
                _ => new QuinticEase { EasingMode = EasingMode.EaseOut }
            };

            _sidebarTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(tickMs),
                DispatcherPriority.Render,
                (_, _) =>
                {
                    double t = Math.Min(1.0, stopwatch.Elapsed.TotalMilliseconds / duration.TotalMilliseconds);
                    double eased = ease.Ease(t);

                    double currentWidth = startWidth + (endWidth - startWidth) * eased;
                    SidebarColumn.Width = new GridLength(currentWidth, GridUnitType.Pixel);

                    double slideOffset = fps <= 30 ? targetWidth * 0.35 : targetWidth;
                    contentTranslate.X = opening
                        ? -slideOffset * (1.0 - eased)
                        : -slideOffset * eased;

                    SidebarPanel.Opacity = opening ? eased : (1.0 - eased);

                    if (t >= 1.0)
                    {
                        stopwatch.Stop();
                        _sidebarTimer?.Stop();
                        _sidebarTimer = null;

                        if (!opening)
                        {
                            SidebarPanel.Visibility = Visibility.Collapsed;
                            SidebarColumn.Width = new GridLength(0, GridUnitType.Pixel);
                            MainContentGrid.Margin = new Thickness(52, 20, 24, 20);
                            BtnBackToGames.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            SidebarColumn.Width = new GridLength(targetWidth, GridUnitType.Pixel);
                            SidebarPanel.Opacity = 1.0;
                            BtnBackToGames.Visibility = Visibility.Collapsed;
                        }

                        contentTranslate.X = 0;
                    }
                },
                Dispatcher);

            _sidebarTimer.Start();
        }

        private void GamesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (GamesList.SelectedItem is not SteamGame game) return;
            _autoSaveTimer?.Stop();
            _currentGame = game;
            _lastSelectedAppId = game.AppId;

            try { _preloader.RecordGameOpen(game.AppId); }
            catch (Exception ex) { LogCrash(ex); }

            if (_settings.RestoreLastGame && _settings.LastOpenedAppId != game.AppId)
            {
                _settings.LastOpenedAppId = game.AppId;
                SaveSettings();
            }

            _iconCts?.Cancel();
            _iconCts?.Dispose();
            _iconCts = new CancellationTokenSource();

            SelectedGameTitle.Text = game.Name ?? string.Empty;
            if (_bannerCache.TryGetValue(game.AppId, out var cached))
                ApplyBannerVisual(cached);
            else
                ApplyBannerVisual(null);
            UpdateMetaAndDescription(game);

            _ = LoadBannerAsync(game);
            _ = LoadDetailsAsync(game);
            _ = LoadAchievementsAsync(game.AppId);
        }

        private void ApplyBannerVisual(BitmapImage? bitmap)
        {
            var backdrop = FindName("GameBannerBackdrop") as System.Windows.Controls.Image;
            var translate = FindName("GameBannerTranslate") as TranslateTransform;

            if (backdrop != null)
                backdrop.Source = bitmap;

            GameBanner.Source = bitmap;

            if (translate == null)
            {
                if (GameBanner.RenderTransform is TranslateTransform existing)
                    translate = existing;
                else
                {
                    translate = new TranslateTransform(0, 0);
                    GameBanner.RenderTransform = translate;
                }
            }

            if (bitmap == null)
            {
                translate.X = 0;
                translate.Y = 0;
                return;
            }

            double bias = ComputeInterestHorizontalBias(bitmap);
            const double maxShift = 14.0;
            translate.X = -bias * maxShift;
            translate.Y = 0;
        }

        private void UpdateMetaAndDescription(SteamGame game)
        {
            string meta = "";
            if (!string.IsNullOrEmpty(game.Developer)) meta += game.Developer;
            if (!string.IsNullOrEmpty(game.ReleaseDate)) meta += (meta.Length > 0 ? "  •  " : "") + game.ReleaseDate;
            GameMetaText.Text = meta;
            GameDescriptionText.Text = string.IsNullOrWhiteSpace(game.ShortDescription)
                ? "Загрузка описания..."
                : game.ShortDescription;
        }

        private async Task LoadBannerAsync(SteamGame game)
        {
            try
            {
                if (_bannerCache.TryGetValue(game.AppId, out var cached))
                {
                    if (_lastSelectedAppId == game.AppId)
                        ApplyBannerVisual(cached);
                    return;
                }

                byte[]? imageBytes = await SteamGameLoader.DownloadImageBytesAsync(game.AppId, game.HeaderImageUrl);
                if (imageBytes == null || imageBytes.Length == 0) return;

                var bitmap = await Task.Run(() =>
                {
                    try
                    {
                        using var ms = new MemoryStream(imageBytes);
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                    catch
                    {
                        return null;
                    }
                });

                if (bitmap == null) return;

                if (_bannerCache.Count > 25)
                    _bannerCache.Clear();

                _bannerCache[game.AppId] = bitmap;
                if (_lastSelectedAppId == game.AppId)
                    ApplyBannerVisual(bitmap);
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async Task LoadDetailsAsync(SteamGame game)
        {
            try
            {
                if (game.DetailsLoaded) return;

                await SteamGameLoader.FetchGameDetailsAsync(game);
                if (_lastSelectedAppId != game.AppId) return;

                SelectedGameTitle.Text = game.Name ?? string.Empty;
                UpdateMetaAndDescription(game);

                if (!_bannerCache.ContainsKey(game.AppId) && !string.IsNullOrWhiteSpace(game.HeaderImageUrl))
                    _ = LoadBannerAsync(game);
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private static List<Achievement> SafeReadSteamAchievements()
        {
            var result = new List<Achievement>();
            if (!SteamClient.IsValid)
                return result;

            IEnumerable<Achievement>? achievementsSource = null;
            try
            {
                achievementsSource = SteamUserStats.Achievements;
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                return result;
            }

            if (achievementsSource == null)
                return result;

            IEnumerator<Achievement>? enumerator = null;
            try
            {
                enumerator = achievementsSource.GetEnumerator();
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                return result;
            }

            if (enumerator == null)
                return result;

            using (enumerator)
            {
                while (true)
                {
                    Achievement current;
                    try
                    {
                        if (!enumerator.MoveNext())
                            break;
                        current = enumerator.Current;
                    }
                    catch (Exception ex)
                    {
                        LogCrash(ex);
                        break;
                    }

                    try
                    {
                        if (!string.IsNullOrWhiteSpace(current.Identifier))
                            result.Add(current);
                    }
                    catch (Exception ex)
                    {
                        LogCrash(ex);
                    }
                }
            }

            return result;
        }

        private async Task LoadAchievementsAsync(uint appId)
        {
            if (SteamClient.IsValid && _connectedAppId == appId)
            {
                RefreshAchievementsFromSteam();
                return;
            }

            _isSyncingAchievements = true;
            try
            {
                foreach (var old in _achievements)
                    old.PropertyChanged -= AchievementItem_PropertyChanged;
                _achievements.Clear();
            }
            finally
            {
                _isSyncingAchievements = false;
            }

            StatusText.Text = "Подключение...";

            await _steamLock.WaitAsync();
            try
            {
                if (_lastSelectedAppId != appId) return;

                if (!SteamClient.IsValid || _connectedAppId != appId)
                {
                    await Task.Run(() =>
                    {
                        try
                        {
                            if (SteamClient.IsValid)
                                SteamClient.Shutdown();
                        }
                        catch { }

                        _connectedAppId = 0;
                        SteamClient.Init(appId, asyncCallbacks: false);
                        _connectedAppId = appId;
                        try { SteamUserStats.RequestCurrentStats(); }
                        catch (Exception ex) { LogCrash(ex); }
                    });
                }

                List<Achievement> rawList = new();
                for (int i = 0; i < 40; i++)
                {
                    if (_lastSelectedAppId != appId) return;

                    try { SteamClient.RunCallbacks(); } catch (Exception ex) { LogCrash(ex); }
                    rawList = SafeReadSteamAchievements();
                    if (rawList.Count > 0) break;

                    await Task.Delay(15);
                }

                if (_lastSelectedAppId != appId) return;

                FillAchievementsList(rawList);
            }
            catch (ArgumentNullException ex) when (string.Equals(ex.ParamName, "key", StringComparison.Ordinal))
            {
                LogCrash(ex);
                _connectedAppId = 0;
                if (_lastSelectedAppId == appId)
                    StatusText.Text = "Не удалось прочитать достижения Steam (детали в crash.log).";
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                _connectedAppId = 0;
                if (_lastSelectedAppId == appId)
                    StatusText.Text = $"Ошибка Steamworks ({ex.GetType().Name}): {ex.Message}";
            }
            finally
            {
                _steamLock.Release();
            }
        }

        private void RefreshAchievementsFromSteam()
        {
            try
            {
                try { SteamClient.RunCallbacks(); } catch (Exception ex) { LogCrash(ex); }
                var rawList = SafeReadSteamAchievements();
                FillAchievementsList(rawList);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                StatusText.Text = $"Ошибка обновления: {ex.Message}";
            }
        }

        private void FillAchievementsList(List<Achievement> rawList)
        {
            _isSyncingAchievements = true;
            int unlockedCount = 0;
            try
            {
                foreach (var old in _achievements)
                    old.PropertyChanged -= AchievementItem_PropertyChanged;

                _achievements.Clear();

                foreach (var ach in rawList)
                {
                    string achId = ach.Identifier ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(achId)) continue;

                    bool isUnlocked = ach.State;
                    if (isUnlocked) unlockedCount++;

                    var item = new AchievementItem
                    {
                        Id = achId,
                        Name = string.IsNullOrWhiteSpace(ach.Name) ? achId : ach.Name,
                        Description = ach.Description ?? string.Empty,
                        IsUnlocked = isUnlocked,
                        RawAchievement = ach
                    };

                    item.PropertyChanged += AchievementItem_PropertyChanged;
                    _achievements.Add(item);
                }

                if (!ReferenceEquals(AchievementsList.ItemsSource, _achievements))
                    AchievementsList.ItemsSource = _achievements;

                StatusText.Text = _achievements.Count == 0
                    ? "У этой игры нет достижений."
                    : $"Открыто: {unlockedCount} из {_achievements.Count} | Аккаунт: {SteamClient.Name}";
            }
            finally
            {
                _isSyncingAchievements = false;
            }

            uint appId = _lastSelectedAppId;
            var token = _iconCts?.Token ?? CancellationToken.None;
            _ = LoadAchievementIconsAsync(appId, _achievements.ToList(), token);
        }

        private void AchievementItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(AchievementItem.IsUnlocked)) return;
            if (sender is not AchievementItem item) return;

            uint appId = _lastSelectedAppId;
            if (appId == 0) return;

            ApplyAchievementIconForState(appId, item);

            if (_isSyncingAchievements) return;

            int unlockedNow = _achievements.Count(a => a.IsUnlocked);
            StatusText.Text = SteamClient.IsValid
                ? $"Открыто: {unlockedNow} из {_achievements.Count} (автосохранение...) | Аккаунт: {SteamClient.Name}"
                : $"Открыто: {unlockedNow} из {_achievements.Count}";

            ScheduleAutoSave(appId);
        }

        private void ApplyAchievementIconForState(uint appId, AchievementItem item)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) return;

            var cacheKey = (appId, item.Id, item.IsUnlocked);
            if (_iconCache.TryGetValue(cacheKey, out var cached))
            {
                item.Icon = cached;
                return;
            }

            string diskPath = GetIconCachePath(appId, item.Id, item.IsUnlocked);
            if (File.Exists(diskPath))
            {
                try
                {
                    var bmp = DecodeBitmap(File.ReadAllBytes(diskPath));
                    if (bmp != null)
                    {
                        _iconCache[cacheKey] = bmp;
                        item.Icon = bmp;
                        return;
                    }
                }
                catch { }
            }

            if (_manifestCache.TryGetValue(appId, out var manifest) && manifest.TryGetValue(item.Id, out var entry))
            {
                var token = _iconCts?.Token ?? CancellationToken.None;
                _ = LoadOrDownloadIconAsync(appId, item, entry, isHighPriority: true, token);
            }
        }

        private void ScheduleAutoSave(uint appId)
        {
            _autoSaveAppId = appId;
            _autoSaveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, async (_, _) =>
            {
                _autoSaveTimer?.Stop();
                await AutoSaveAchievementsAsync(_autoSaveAppId);
            }, Dispatcher);

            _autoSaveTimer.Stop();
            _autoSaveTimer.Start();
        }

        private async Task AutoSaveAchievementsAsync(uint expectedAppId)
        {
            if (!SteamClient.IsValid || _currentGame == null || _connectedAppId != expectedAppId || _lastSelectedAppId != expectedAppId)
                return;

            await _steamLock.WaitAsync();
            try
            {
                if (!SteamClient.IsValid || _connectedAppId != expectedAppId || _lastSelectedAppId != expectedAppId)
                    return;

                var fresh = SafeReadSteamAchievements()
                    .GroupBy(a => a.Identifier)
                    .ToDictionary(g => g.Key, g => g.First());

                bool anyChanged = false;
                foreach (var item in _achievements)
                {
                    if (string.IsNullOrWhiteSpace(item.Id) || !fresh.TryGetValue(item.Id, out var ach)) continue;

                    if (item.IsUnlocked && !ach.State)
                    {
                        ach.Trigger();
                        anyChanged = true;
                    }
                    else if (!item.IsUnlocked && ach.State)
                    {
                        ach.Clear();
                        anyChanged = true;
                    }
                }

                if (anyChanged)
                {
                    SteamUserStats.StoreStats();
                    for (int i = 0; i < 6; i++)
                    {
                        try { SteamClient.RunCallbacks(); } catch (Exception ex) { LogCrash(ex); }
                        await Task.Delay(50);
                    }
                }

                fresh = SafeReadSteamAchievements()
                    .GroupBy(a => a.Identifier)
                    .ToDictionary(g => g.Key, g => g.First());

                _isSyncingAchievements = true;
                int unlockedCount = 0;
                try
                {
                    foreach (var item in _achievements)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State;
                            ApplyAchievementIconForState(expectedAppId, item);
                            if (ach.State) unlockedCount++;
                        }
                    }
                }
                finally
                {
                    _isSyncingAchievements = false;
                }

                StatusText.Text = $"Открыто: {unlockedCount} из {_achievements.Count} | Аккаунт: {SteamClient.Name}";
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                StatusText.Text = $"Ошибка автосинхронизации: {ex.Message}";
            }
            finally
            {
                _steamLock.Release();
            }
        }

        private static string GetIconCachePath(uint appId, string achId, bool isUnlocked)
        {
            string safeId = Regex.Replace(achId ?? "unknown", @"[^\w\-]", "_");
            string suffix = isUnlocked ? "o" : "c";
            return System.IO.Path.Combine(IconsCacheDir, $"{appId}_{safeId}_{suffix}.img");
        }

        private static string GetManifestCachePath(uint appId) =>
            System.IO.Path.Combine(IconsCacheDir, $"{appId}_manifest.json");

        private static string NormalizeTitle(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string decoded = WebUtility.HtmlDecode(text);
            return Regex.Replace(decoded, @"\s+", " ").Trim().ToLowerInvariant();
        }

        private static string? PickIconUrl(AchievementIconManifestEntry? entry, bool isUnlocked) =>
            entry == null ? null : (isUnlocked ? (entry.Open ?? entry.Closed) : (entry.Closed ?? entry.Open));

        private async Task ParseHtmlIconsAsync(
            uint appId,
            string lang,
            Dictionary<string, AchievementItem> byTitle,
            Dictionary<string, AchievementIconManifestEntry> manifest,
            CancellationToken ct)
        {
            try
            {
                string htmlUrl = $"https://steamcommunity.com/stats/{appId}/achievements/?l={lang}";
                string html = await _iconHttpClient.GetStringAsync(htmlUrl, ct);

                var matches = Regex.Matches(
                    html,
                    @"achieveImgHolder[^>]*>\s*<img[^>]*src\s*=\s*[""']([^""']+)[""'][^>]*>.*?<h3[^>]*>(.*?)</h3>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                foreach (Match m in matches)
                {
                    string imgUrl = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                    string titlePlain = Regex.Replace(m.Groups[2].Value, @"<[^>]+>", " ");
                    string normTitle = NormalizeTitle(titlePlain);
                    if (string.IsNullOrWhiteSpace(imgUrl) || string.IsNullOrWhiteSpace(normTitle)) continue;

                    if (!byTitle.TryGetValue(normTitle, out var item)) continue;
                    if (string.IsNullOrWhiteSpace(item.Id)) continue;

                    if (!manifest.TryGetValue(item.Id, out var entry))
                    {
                        entry = new AchievementIconManifestEntry();
                        manifest[item.Id] = entry;
                    }

                    bool isLockedIcon = imgUrl.Contains("_bw.", StringComparison.OrdinalIgnoreCase)
                                     || imgUrl.Contains("gray", StringComparison.OrdinalIgnoreCase);

                    if (isLockedIcon)
                        entry.Closed ??= imgUrl;
                    else
                        entry.Open ??= imgUrl;
                }
            }
            catch { }
        }

        private async Task<Dictionary<string, AchievementIconManifestEntry>> EnsureManifestAsync(
            uint appId,
            List<AchievementItem> items,
            CancellationToken ct)
        {
            if (_manifestCache.TryGetValue(appId, out var cached))
                return cached;

            string manifestPath = GetManifestCachePath(appId);
            if (File.Exists(manifestPath))
            {
                try
                {
                    string json = await File.ReadAllTextAsync(manifestPath, ct);
                    var diskManifest = JsonSerializer.Deserialize<Dictionary<string, AchievementIconManifestEntry>>(json);
                    if (diskManifest != null && diskManifest.Count > 0)
                    {
                        var cmp = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);
                        foreach (var kv in diskManifest)
                        {
                            if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                                cmp[kv.Key] = kv.Value;
                        }
                        if (cmp.Count > 0)
                        {
                            _manifestCache[appId] = cmp;
                            return cmp;
                        }
                    }
                }
                catch { }
            }

            var manifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);
            var byId = new Dictionary<string, AchievementItem>(StringComparer.OrdinalIgnoreCase);
            var byTitle = new Dictionary<string, AchievementItem>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item.Id) && !byId.ContainsKey(item.Id))
                    byId[item.Id] = item;

                string norm = NormalizeTitle(item.Name);
                if (!string.IsNullOrEmpty(norm) && !byTitle.ContainsKey(norm))
                    byTitle[norm] = item;
            }

            var ruManifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);
            var enManifest = new Dictionary<string, AchievementIconManifestEntry>(StringComparer.OrdinalIgnoreCase);

            var fetchXml = Task.Run(async () =>
            {
                try
                {
                    string xml = await _iconHttpClient.GetStringAsync($"https://steamcommunity.com/stats/{appId}/achievements/?xml=1", ct);
                    if (string.IsNullOrWhiteSpace(xml) || !xml.Contains("<achievement")) return;

                    var doc = XDocument.Parse(xml);
                    foreach (var node in doc.Descendants("achievement"))
                    {
                        string? apiName = node.Element("apiname")?.Value?.Trim();
                        if (string.IsNullOrWhiteSpace(apiName) || !byId.ContainsKey(apiName)) continue;

                        manifest[apiName] = new AchievementIconManifestEntry
                        {
                            Closed = node.Element("iconClosed")?.Value?.Trim(),
                            Open = node.Element("iconOpen")?.Value?.Trim()
                        };
                    }
                }
                catch { }
            }, ct);

            var fetchRu = ParseHtmlIconsAsync(appId, "russian", byTitle, ruManifest, ct);
            var fetchEn = ParseHtmlIconsAsync(appId, "english", byTitle, enManifest, ct);

            await Task.WhenAll(fetchXml, fetchRu, fetchEn);

            foreach (var src in new[] { ruManifest, enManifest })
            {
                foreach (var kv in src)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key)) continue;

                    if (!manifest.TryGetValue(kv.Key, out var e))
                        manifest[kv.Key] = kv.Value;
                    else
                    {
                        e.Closed ??= kv.Value.Closed;
                        e.Open ??= kv.Value.Open;
                    }
                }
            }

            if (manifest.Count > 0)
            {
                _manifestCache[appId] = manifest;
                _ = Task.Run(async () =>
                {
                    try { await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest)); } catch { }
                });
            }

            return manifest;
        }

        private List<AchievementItem> GetVisibleAndNearbyItems(int bufferCount = 16)
        {
            var result = new List<AchievementItem>();
            if (_achievements.Count == 0) return result;

            if (_achievementsScrollViewer == null)
                return _achievements.Take(bufferCount * 2).ToList();

            double itemHeight = 64.0;
            int firstIndex = Math.Max(0, (int)(_achievementsScrollViewer.VerticalOffset / itemHeight) - bufferCount);
            int visibleCount = Math.Max(1, (int)(_achievementsScrollViewer.ViewportHeight / itemHeight)) + bufferCount * 2;
            int lastIndex = Math.Min(_achievements.Count - 1, firstIndex + visibleCount);

            for (int i = firstIndex; i <= lastIndex; i++)
                result.Add(_achievements[i]);

            return result;
        }

        private async Task PrioritizeVisibleIconsAsync(uint appId, CancellationToken ct)
        {
            try
            {
                if (!_manifestCache.TryGetValue(appId, out var manifest)) return;

                var visible = GetVisibleAndNearbyItems(bufferCount: 12)
                    .Where(i => !string.IsNullOrWhiteSpace(i.Id) && i.Icon == null && manifest.ContainsKey(i.Id))
                    .ToList();

                if (visible.Count == 0) return;

                await Task.WhenAll(visible.Select(item =>
                    LoadOrDownloadIconAsync(appId, item, manifest[item.Id], isHighPriority: true, ct)));
            }
            catch (Exception ex) { LogCrash(ex); }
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
                        if (ct.IsCancellationRequested) return;
                        if (string.IsNullOrWhiteSpace(item.Id)) continue;

                        var cacheKey = (appId, item.Id, item.IsUnlocked);
                        if (_iconCache.TryGetValue(cacheKey, out var cachedIcon))
                        {
                            diskHits.Add((item, cachedIcon));
                            continue;
                        }

                        string diskPath = GetIconCachePath(appId, item.Id, item.IsUnlocked);
                        if (File.Exists(diskPath))
                        {
                            try
                            {
                                byte[] bytes = File.ReadAllBytes(diskPath);
                                var bmp = DecodeBitmap(bytes);
                                if (bmp != null)
                                {
                                    _iconCache[cacheKey] = bmp;
                                    diskHits.Add((item, bmp));
                                    continue;
                                }
                            }
                            catch { }
                        }

                        toLoad.Add(item);
                    }
                }, ct);

                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

                foreach (var (item, bmp) in diskHits)
                    item.Icon = bmp;

                if (toLoad.Count == 0) return;

                var manifest = await EnsureManifestAsync(appId, toLoad, ct);
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

                var visibleIds = new HashSet<string>(GetVisibleAndNearbyItems(bufferCount: 14).Where(i => !string.IsNullOrWhiteSpace(i.Id)).Select(i => i.Id));
                var visibleItems = toLoad.Where(i => visibleIds.Contains(i.Id) && manifest.ContainsKey(i.Id)).ToList();
                if (visibleItems.Count > 0)
                {
                    await Task.WhenAll(visibleItems.Select(item =>
                        LoadOrDownloadIconAsync(appId, item, manifest[item.Id], isHighPriority: true, ct)));
                }

                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

                var remaining = toLoad.Where(i => i.Icon == null && manifest.ContainsKey(i.Id)).ToList();
                if (remaining.Count > 0)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var tasks = remaining.Select(item =>
                                LoadOrDownloadIconAsync(appId, item, manifest[item.Id], isHighPriority: false, ct));
                            await Task.WhenAll(tasks);
                        }
                        catch { }
                    }, ct);
                }

                var steamFallback = toLoad.Where(i => i.Icon == null).ToList();
                if (steamFallback.Count > 0)
                {
                    _ = Task.Run(async () =>
                    {
                        foreach (var item in steamFallback)
                        {
                            if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
                            try
                            {
                                await Dispatcher.InvokeAsync(() =>
                                {
                                    try { SteamClient.RunCallbacks(); } catch { }
                                });

                                var steamImg = await item.RawAchievement.GetIconAsync(1500);
                                if (!steamImg.HasValue || steamImg.Value.Width == 0 || steamImg.Value.Height == 0)
                                    continue;

                                var img = steamImg.Value;
                                byte[] data = img.Data;
                                bool hasVisiblePixels = false;
                                for (int i = 3; i < data.Length; i += 4)
                                {
                                    if (data[i] > 0) { hasVisiblePixels = true; break; }
                                }
                                if (!hasVisiblePixels) continue;

                                byte[] bgra = new byte[data.Length];
                                for (int i = 0; i < data.Length; i += 4)
                                {
                                    bgra[i] = data[i + 2];
                                    bgra[i + 1] = data[i + 1];
                                    bgra[i + 2] = data[i];
                                    bgra[i + 3] = data[i + 3];
                                }

                                var bmp = BitmapSource.Create(
                                    (int)img.Width, (int)img.Height,
                                    96, 96, PixelFormats.Bgra32, null,
                                    bgra, (int)img.Width * 4);
                                bmp.Freeze();

                                _iconCache[(appId, item.Id, item.IsUnlocked)] = bmp;
                                await Dispatcher.InvokeAsync(() =>
                                {
                                    if (_lastSelectedAppId == appId && item.Icon == null)
                                        item.Icon = bmp;
                                });
                            }
                            catch { }
                        }
                    }, ct);
                }
            }
            catch (Exception ex) { LogCrash(ex); }
        }

        private async Task LoadOrDownloadIconAsync(
            uint appId,
            AchievementItem item,
            AchievementIconManifestEntry entry,
            bool isHighPriority,
            CancellationToken ct)
        {
            if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;
            if (string.IsNullOrWhiteSpace(item.Id)) return;

            string? url = PickIconUrl(entry, item.IsUnlocked);
            if (string.IsNullOrWhiteSpace(url)) return;

            var cacheKey = (appId, item.Id, item.IsUnlocked);
            string flightKey = $"{appId}:{item.Id}:{item.IsUnlocked}";
            if (!_inFlightIcons.TryAdd(flightKey, 0)) return;

            var sem = isHighPriority ? _visibleIconSemaphore : _bgIconSemaphore;
            await sem.WaitAsync(ct);
            try
            {
                if (ct.IsCancellationRequested || _lastSelectedAppId != appId) return;

                if (_iconCache.TryGetValue(cacheKey, out var cached))
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_lastSelectedAppId == appId)
                            item.Icon = cached;
                    });
                    return;
                }

                byte[] bytes = await _iconHttpClient.GetByteArrayAsync(url, ct);
                if (bytes.Length == 0) return;

                var bmp = DecodeBitmap(bytes);
                if (bmp == null) return;

                _iconCache[cacheKey] = bmp;
                _ = Task.Run(async () =>
                {
                    try { await File.WriteAllBytesAsync(GetIconCachePath(appId, item.Id, item.IsUnlocked), bytes); } catch { }
                });

                await Dispatcher.InvokeAsync(() =>
                {
                    if (_lastSelectedAppId == appId)
                        item.Icon = bmp;
                });
            }
            catch { }
            finally
            {
                sem.Release();
                _inFlightIcons.TryRemove(flightKey, out _);
            }
        }

        private static BitmapImage? DecodeBitmap(byte[] bytes)
        {
            if (bytes.Length < 100) return null;
            try
            {
                using var ms = new MemoryStream(bytes);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = ms;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private static double ComputeInterestHorizontalBias(BitmapSource bitmap)
        {
            try
            {
                var scaled = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                var thumb = new TransformedBitmap(
                    scaled,
                    new ScaleTransform(64.0 / Math.Max(1, scaled.PixelWidth), 32.0 / Math.Max(1, scaled.PixelHeight)));

                int w = thumb.PixelWidth;
                int h = thumb.PixelHeight;
                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                thumb.CopyPixels(pixels, stride, 0);

                double sumX = 0;
                double sumWeight = 0;

                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int i = row + x * 4;
                        byte b = pixels[i];
                        byte g = pixels[i + 1];
                        byte r = pixels[i + 2];

                        int max = Math.Max(r, Math.Max(g, b));
                        int min = Math.Min(r, Math.Min(g, b));
                        double sat = max == 0 ? 0 : (max - min) / (double)max;
                        double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;

                        double weight = (sat * 1.4 + lum * 0.6);
                        if (weight > 0.25)
                        {
                            double normX = (x / (double)Math.Max(1, w - 1)) * 2.0 - 1.0;
                            sumX += normX * weight;
                            sumWeight += weight;
                        }
                    }
                }

                if (sumWeight <= 0.001) return 0;
                return Math.Clamp(sumX / sumWeight, -1.0, 1.0);
            }
            catch
            {
                return 0;
            }
        }

        private void BtnUnlockAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _achievements)
                item.IsUnlocked = true;
            AchievementsList.Items.Refresh();
            if (_lastSelectedAppId != 0) ScheduleAutoSave(_lastSelectedAppId);
        }

        private async void BtnLockAll_Click(object sender, RoutedEventArgs e)
        {
            if (!SteamClient.IsValid || _currentGame == null)
            {
                MessageBox.Show("Сначала выберите игру и дождитесь подключения к Steam.");
                return;
            }

            if (_settings.ConfirmBulkActions)
            {
                var result = MessageBox.Show(
                    $"Сбросить все достижения для «{_currentGame.Name}»?",
                    "Подтверждение",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result != MessageBoxResult.Yes) return;
            }

            _autoSaveTimer?.Stop();

            await _steamLock.WaitAsync();
            try
            {
                foreach (var ach in SafeReadSteamAchievements())
                {
                    if (ach.State)
                        ach.Clear();
                }

                SteamUserStats.ResetAll(false);
                bool stored = SteamUserStats.StoreStats();

                for (int i = 0; i < 20; i++)
                {
                    try { SteamClient.RunCallbacks(); } catch (Exception ex) { LogCrash(ex); }
                    await Task.Delay(50);
                }

                int stillUnlocked = 0;
                var fresh = SafeReadSteamAchievements()
                    .GroupBy(a => a.Identifier)
                    .ToDictionary(g => g.Key, g => g.First());

                _isSyncingAchievements = true;
                try
                {
                    foreach (var item in _achievements)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State;
                            ApplyAchievementIconForState(_lastSelectedAppId, item);
                            if (ach.State) stillUnlocked++;
                        }
                    }
                }
                finally
                {
                    _isSyncingAchievements = false;
                }

                AchievementsList.Items.Refresh();

                if (!stored)
                    StatusText.Text = "Не удалось сохранить изменения. Попробуйте другую игру.";
                else if (stillUnlocked == 0)
                    StatusText.Text = $"Все достижения сброшены! (0 из {_achievements.Count})";
                else
                    StatusText.Text = $"Осталось открыто: {stillUnlocked} из {_achievements.Count} (возможно, серверные ачивки).";
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                MessageBox.Show($"Ошибка сброса: {ex.Message}");
            }
            finally
            {
                _steamLock.Release();
            }
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!SteamClient.IsValid || _currentGame == null)
            {
                MessageBox.Show("Сначала выберите игру и дождитесь подключения к Steam.");
                return;
            }

            _autoSaveTimer?.Stop();

            await _steamLock.WaitAsync();
            try
            {
                var fresh = SafeReadSteamAchievements()
                    .GroupBy(a => a.Identifier)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var item in _achievements)
                {
                    if (string.IsNullOrWhiteSpace(item.Id) || !fresh.TryGetValue(item.Id, out var ach)) continue;

                    if (item.IsUnlocked && !ach.State)
                        ach.Trigger();
                    else if (!item.IsUnlocked && ach.State)
                        ach.Clear();
                }

                SteamUserStats.StoreStats();
                for (int i = 0; i < 6; i++)
                {
                    try { SteamClient.RunCallbacks(); } catch (Exception ex) { LogCrash(ex); }
                    await Task.Delay(50);
                }

                int unlockedCount = 0;
                fresh = SafeReadSteamAchievements()
                    .GroupBy(a => a.Identifier)
                    .ToDictionary(g => g.Key, g => g.First());

                _isSyncingAchievements = true;
                try
                {
                    foreach (var item in _achievements)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Id) && fresh.TryGetValue(item.Id, out var ach))
                        {
                            item.IsUnlocked = ach.State;
                            ApplyAchievementIconForState(_lastSelectedAppId, item);
                            if (ach.State) unlockedCount++;
                        }
                    }
                }
                finally
                {
                    _isSyncingAchievements = false;
                }

                AchievementsList.Items.Refresh();
                StatusText.Text = $"Сохранено! Открыто: {unlockedCount} из {_achievements.Count}";
                ShowToast($"Сохранено в Steam ({unlockedCount}/{_achievements.Count})");
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                MessageBox.Show($"Ошибка сохранения: {ex.Message}");
            }
            finally
            {
                _steamLock.Release();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _autoSaveTimer?.Stop();
            _sidebarTimer?.Stop();
            _toastTimer?.Stop();
            _placeholderTimer?.Stop();
            _seasonTimer?.Stop();
            _seasonStopwatch.Stop();
            _iconCts?.Cancel();
            _iconCts?.Dispose();
            _updateCts?.Cancel();
            _updateCts?.Dispose();
            _preloader.Stop();
            try
            {
                if (SteamClient.IsValid)
                    SteamClient.Shutdown();
            }
            catch { }
            base.OnClosed(e);
        }
    }
}