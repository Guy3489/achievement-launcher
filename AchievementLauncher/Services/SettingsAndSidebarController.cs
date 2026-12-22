using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace AchievementLauncher.Services;

#region AppSettings (гибкие настройки + пресеты + SAM)

public enum PerformancePreset { Balanced, Fast, Reliable, Custom }
public enum GpuMode { Auto, Software, NoCompositing }
public enum ProxyMode { System, Direct, Custom }
public enum TrailerSourcePreference { Auto, SteamMp4First, SteamHlsFirst, EmbedFirst }
public enum DiscussionsMode { WebViewFast, WebViewFull, ExternalOnly }
public enum CommitMode { ManualLikeSam, Instant }
public enum AchievementSort { Default, Name, GlobalPercentAsc, GlobalPercentDesc, UnlockedFirst, LockedFirst }
public enum LogLevel { Error, Info, Debug }

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 2;
    public PerformancePreset Preset { get; set; } = PerformancePreset.Balanced;

    public GeneralSettings General { get; set; } = new();
    public PlayerSettings Player { get; set; } = new();
    public DiscussionsSettings Discussions { get; set; } = new();
    public NetworkSettings Network { get; set; } = new();
    public WebViewSettings WebView { get; set; } = new();
    public SamSettings Sam { get; set; } = new();
    public DiagnosticsSettings Diagnostics { get; set; } = new();

    public void ApplyPreset(PerformancePreset preset)
    {
        Preset = preset;
        switch (preset)
        {
            case PerformancePreset.Balanced:
                General.ReduceAnimations = false;
                Player.AutoPlay = true;
                Player.MuteOnStart = false;
                Player.DisableQuic = true;
                Player.PlayWatchdogTimeoutSeconds = 8;
                Player.MaxRetriesPerCandidate = 1;
                Discussions.Mode = DiscussionsMode.WebViewFast;
                Discussions.FastModeBlockHeavyAssets = true;
                Discussions.PrefetchOnGameSelect = true;
                Discussions.CacheTtlMinutes = 10;
                WebView.HardwareAcceleration = GpuMode.Auto;
                WebView.PrewarmOnStartup = true;
                Network.RequestTimeoutSeconds = 10;
                Sam.BatchDelayMs = 50;
                break;

            case PerformancePreset.Fast:
                General.ReduceAnimations = true;
                Player.AutoPlay = false;
                Player.MuteOnStart = true;
                Player.DisableQuic = true;
                Player.PlayWatchdogTimeoutSeconds = 5;
                Player.MaxRetriesPerCandidate = 1;
                Discussions.Mode = DiscussionsMode.WebViewFast;
                Discussions.FastModeBlockHeavyAssets = true;
                Discussions.PrefetchOnGameSelect = true;
                Discussions.CacheTtlMinutes = 30;
                WebView.HardwareAcceleration = GpuMode.Auto;
                WebView.PrewarmOnStartup = true;
                Network.RequestTimeoutSeconds = 8;
                Sam.KeepWorkerAliveForCurrentGame = true;
                Sam.BatchDelayMs = 20;
                break;

            case PerformancePreset.Reliable:
                General.ReduceAnimations = true;
                Player.AutoPlay = true;
                Player.MuteOnStart = false;
                Player.DisableQuic = true;
                Player.PlayWatchdogTimeoutSeconds = 15;
                Player.MaxRetriesPerCandidate = 2;
                Discussions.Mode = DiscussionsMode.WebViewFast;
                Discussions.FastModeBlockHeavyAssets = true;
                Discussions.CacheTtlMinutes = 20;
                WebView.HardwareAcceleration = GpuMode.Software;
                WebView.PrewarmOnStartup = true;
                Network.RequestTimeoutSeconds = 20;
                Network.MaxHttpRetries = 3;
                Sam.ConfirmBulkOperations = true;
                Sam.AutoBackupBeforeBulkChange = true;
                Sam.BatchDelayMs = 150;
                break;
        }
    }
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = false;
    public bool RestoreLastSelectedGame { get; set; } = true;
    public bool ReduceAnimations { get; set; } = false;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool IsSidebarCollapsed { get; set; } = false;
    public bool ToggleSidebarWithTab { get; set; } = true;
    public string SteamLanguage { get; set; } = "russian";
}

public sealed class PlayerSettings
{
    public bool AutoPlay { get; set; } = true;
    public bool MuteOnStart { get; set; } = false;
    public int DefaultVolume { get; set; } = 60;
    public bool PauseWhenOverlayOpens { get; set; } = true;
    public bool PauseWhenWindowInactive { get; set; } = true;
    public TrailerSourcePreference SourcePreference { get; set; } = TrailerSourcePreference.SteamMp4First;
    public int PlayWatchdogTimeoutSeconds { get; set; } = 8;
    public int MaxRetriesPerCandidate { get; set; } = 1;
    public bool DemoteFailingSourcesInSession { get; set; } = true;
    public bool DisableQuic { get; set; } = true;
    public bool ShowFallbackCoverOnError { get; set; } = true;
}

public sealed class DiscussionsSettings
{
    public DiscussionsMode Mode { get; set; } = DiscussionsMode.WebViewFast;
    public bool FastModeBlockHeavyAssets { get; set; } = true;
    public bool PrefetchOnGameSelect { get; set; } = true;
    public int PrefetchDebounceMs { get; set; } = 500;
    public int CacheTtlMinutes { get; set; } = 10;
    public bool OpenTopicLinksExternally { get; set; } = false;
    public string PreferredCommunityLanguage { get; set; } = "russian";
}

public sealed class NetworkSettings
{
    public ProxyMode ProxyMode { get; set; } = ProxyMode.System;
    public string CustomProxyAddress { get; set; } = string.Empty;
    public int RequestTimeoutSeconds { get; set; } = 10;
    public int MaxHttpRetries { get; set; } = 2;
}

public sealed class WebViewSettings
{
    public GpuMode HardwareAcceleration { get; set; } = GpuMode.Auto;
    public bool PrewarmOnStartup { get; set; } = true;
    public bool ReuseSingleDiscussionsInstance { get; set; } = true;
    public int MaxCacheSizeMb { get; set; } = 256;
}

public sealed class SamSettings
{
    public CommitMode CommitMode { get; set; } = CommitMode.ManualLikeSam;
    public bool ConfirmBulkOperations { get; set; } = true;
    public bool ProtectUnlockedFromAccidentalLock { get; set; } = true;
    public bool AutoBackupBeforeBulkChange { get; set; } = true;
    public bool BlurHiddenAchievementSpoilers { get; set; } = true;
    public bool ShowProtectedBadgeAndSkipBulk { get; set; } = true;
    public bool WarnIfGameIsRunning { get; set; } = true;
    public bool KeepWorkerAliveForCurrentGame { get; set; } = true;
    public int WorkerTimeoutSeconds { get; set; } = 15;
    public int BatchDelayMs { get; set; } = 50;
    public int SchemaCacheTtlHours { get; set; } = 24;
    public AchievementSort DefaultSort { get; set; } = AchievementSort.Default;
    public bool IncludeStatsTab { get; set; } = true;
}

public sealed class DiagnosticsSettings
{
    public LogLevel LogLevel { get; set; } = LogLevel.Info;
    public bool SavePlayerDiagnosticLog { get; set; } = true;
}

public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher",
            "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded != null)
                    return loaded;
            }
        }
        catch
        {
            // Fallback на дефолтные настройки при повреждённом JSON
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(SettingsPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsPath, json);
    }
}

#endregion

#region WebView2 оптимизация (плеер + обсуждения)

public static class WebView2Optimizer
{
    public static string BuildArguments(AppSettings s)
    {
        var args = new List<string>
        {
            "--autoplay-policy=no-user-gesture-required",
            "--disable-background-timer-throttling"
        };

        if (s.Player.DisableQuic)
            args.Add("--disable-quic");

        if (s.WebView.HardwareAcceleration == GpuMode.Software)
            args.Add("--disable-gpu");
        else if (s.WebView.HardwareAcceleration == GpuMode.NoCompositing)
            args.Add("--disable-gpu-compositing");

        switch (s.Network.ProxyMode)
        {
            case ProxyMode.Direct:
                args.Add("--no-proxy-server");
                break;
            case ProxyMode.Custom when !string.IsNullOrWhiteSpace(s.Network.CustomProxyAddress):
                args.Add($"--proxy-server={s.Network.CustomProxyAddress.Trim()}");
                break;
        }

        return string.Join(" ", args);
    }

    public static void AttachDiscussionsFastMode(CoreWebView2 webView, AppSettings s)
    {
        if (!s.Discussions.FastModeBlockHeavyAssets || s.Discussions.Mode == DiscussionsMode.WebViewFull)
            return;

        webView.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
        webView.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Font);
        webView.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media);

        webView.WebResourceRequested += (_, e) =>
        {
            var uri = e.Request.Uri;
            bool block =
                uri.Contains("avatars.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Contains("avatars.steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Contains("community.akamai.steamstatic.com/economy", StringComparison.OrdinalIgnoreCase) ||
                uri.Contains("google-analytics.com", StringComparison.OrdinalIgnoreCase) ||
                e.ResourceContext == CoreWebView2WebResourceContext.Media;

            if (block)
            {
                e.Response = webView.Environment.CreateWebResourceResponse(
                    null, 403, "BlockedByFastMode", string.Empty);
            }
        };
    }
}

#endregion

#region Скрытие боковой панели по клавише Tab

public static class SidebarTabController
{
    public static void ApplyState(
        FrameworkElement sidebar,
        ColumnDefinition? sidebarColumn,
        AppSettings settings,
        double expandedWidth = 280)
    {
        if (settings?.General == null) return;`r`n        bool collapsed = settings.General.IsSidebarCollapsed;

        if (sidebar != null) sidebar.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (sidebarColumn != null)
        {
            sidebarColumn.Width = collapsed ? new GridLength(0) : new GridLength(expandedWidth);
        }
    }

    /// <summary>
    /// Вызывать из MainWindow.PreviewKeyDown.
    /// Не перехватывает Tab, когда фокус находится в поле ввода текста.
    /// </summary>
    public static bool HandlePreviewKeyDown(
        KeyEventArgs e,
        FrameworkElement sidebar,
        ColumnDefinition? sidebarColumn,
        AppSettings settings,
        double expandedWidth = 280,
        bool saveImmediately = true)
    {
        if (!settings.General.ToggleSidebarWithTab)
            return false;

        if (e.Key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None)
            return false;

        // Не ломаем обычный ввод текста в поиске и полях настроек
        if (Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox)
            return false;

        settings.General.IsSidebarCollapsed = !settings.General.IsSidebarCollapsed;
        ApplyState(sidebar, sidebarColumn, settings, expandedWidth);

        if (saveImmediately)
            AppSettingsStore.Save(settings);

        e.Handled = true;
        return true;
    }
}

#endregion
