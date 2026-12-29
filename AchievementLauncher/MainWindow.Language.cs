using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace AchievementLauncher;

internal static class GameDescriptions
{
    internal static string? StoreLocale(string code) => code switch
    {
        "ru" => "russian", "en" => "english", "uk" => "ukrainian", "de" => "german",
        "fr" => "french", "es" => "spanish", "pl" => "polish", "pt" => "portuguese",
        "it" => "italian", "tr" => "turkish", _ => null
    };

    private static string Clean(string? text) =>
        WebUtility.HtmlDecode(Regex.Replace(text ?? "", "<[^>]*>", "")).Trim();

    internal static IEnumerable<string> Parts(string text)
    {
        // The translation endpoint accepts at most 500 UTF-8 bytes per segment.
        while (Encoding.UTF8.GetByteCount(text) > 500)
        {
            int length = 0, bytes = 0, boundary = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                if (bytes + rune.Utf8SequenceLength > 500) break;
                bytes += rune.Utf8SequenceLength;
                length += rune.Utf16SequenceLength;
                if (Rune.IsWhiteSpace(rune)) boundary = length;
            }
            int split = boundary > 0 ? boundary : length;
            yield return text[..split].Trim();
            text = text[split..].TrimStart();
        }
        if (text.Length != 0) yield return text;
    }

    internal static async Task<string?> Fetch(HttpClient http, uint id, string code, CancellationToken ct)
    {
        if (id == 0 || StoreLocale(code) is not { } locale) return null;
        async Task<string> Store(string language)
        {
            string url = $"https://store.steampowered.com/api/appdetails?appids={id}&l={language}&filters=basic";
            using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct).ConfigureAwait(false));
            return doc.RootElement.TryGetProperty(id.ToString(), out var node) &&
                node.TryGetProperty("data", out var data) && data.TryGetProperty("short_description", out var field)
                ? Clean(field.GetString()) : "";
        }

        string local = await Store(locale).ConfigureAwait(false);
        if (code == "en") return local;
        // The store often returns the English original even for a localized request.
        string english;
        try { english = await Store("english").ConfigureAwait(false); }
        catch (Exception ex) when (local.Length > 0 && ex is HttpRequestException or JsonException) { return local; }
        if (local.Length > 0 && !local.Equals(english, StringComparison.OrdinalIgnoreCase)) return local;
        if (english.Length == 0 || english.Length > 2000) return null;
        var translated = new List<string>();
        foreach (var part in Parts(english))
        {
            string url = "https://api.mymemory.translated.net/get?langpair=en%7C" + code + "&q=" + Uri.EscapeDataString(part);
            using var json = JsonDocument.Parse(await http.GetStringAsync(url, ct).ConfigureAwait(false));
            var root = json.RootElement;
            if (!root.TryGetProperty("responseStatus", out var status) || status.ToString() != "200" ||
                !root.TryGetProperty("responseData", out var data) || !data.TryGetProperty("translatedText", out var field)) return null;
            var result = Clean(field.GetString());
            if (result.Length == 0 || result.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase)) return null;
            translated.Add(result);
        }
        return string.Join(" ", translated);
    }
}

public partial class MainWindow
{
    private CancellationTokenSource? _translationCts;
    private readonly Dictionary<(uint Id,string Code),string> _translations = new();
    private (uint Id,string Code)? _translationKey;
    private bool _missingTranslation;

    private void InterfaceLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || InterfaceLanguage.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _settings.Language = value;
        UiLanguage.Apply(this, value == "en");
        SyncGuideSource();
        ApplyTheme();
        UpdateConnectionButtonsState();
        UpdateEmptyAchievementsOverlay();
        RefreshSortLabel();
        if (_isGamesLoaded)
        {
            LibraryStatusText.Text = BuildLibrarySummaryText();
            GamesList.Items.Refresh();
            ApplyGamesFilter();
        }
        if (_currentGame is { } game) UpdateMetaAndDescription(game);
        SaveSettings();
    }

    private void DescriptionLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || DescriptionLanguage.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _settings.DescriptionLocale = value;
        if (_currentGame is { } game) RefreshDescription(game, false);
        SaveSettings();
    }

    private void RefreshDescription(SteamGame game, bool loading)
    {
        string code = _settings.DescriptionLocale == "ui" ? _settings.Language : _settings.DescriptionLocale;
        var key = (Id: game.AppId, Code: code);
        bool changed = key != _translationKey;
        if (changed)
        {
            _translationCts?.Cancel();
            _translationCts?.Dispose();
            _translationCts = null;
            _translationKey = key;
            _missingTranslation = false;
        }
        bool cached = _translations.TryGetValue(key, out string? text);
        string original = !string.IsNullOrWhiteSpace(game.ShortDescription) ? game.ShortDescription :
            loading ? (UiLanguage.English ? "Loading description…" : "Загрузка описания…") :
            (UiLanguage.English ? "No description available." : "Описание недоступно.");
        GameDescriptionText.Text = cached ? text! : original;
        GameDescriptionText.ToolTip = cached && text != original
            ? text + "\n\n" + (UiLanguage.English ? "Original: " : "Оригинал: ") + original
            : _missingTranslation ? (UiLanguage.English ? "Translation unavailable. " : "Перевод недоступен. ") + original : original;
        if (!changed || cached || GameDescriptions.StoreLocale(code) == null) return;
        _translationCts = new CancellationTokenSource();
        _ = TranslateDescriptionAsync(game, key, _translationCts.Token);
    }

    private async Task TranslateDescriptionAsync(SteamGame game, (uint Id,string Code) key, CancellationToken ct)
    {
        string? text = null;
        try
        {
            await Task.Delay(350, ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            text = await GameDescriptions.Fetch(_iconHttpClient, key.Id, key.Code, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException) { }
        if (_closing || ct.IsCancellationRequested || game != _currentGame || key != _translationKey) return;
        _missingTranslation = string.IsNullOrWhiteSpace(text);
        if (!_missingTranslation)
        {
            if (_translations.Count >= 128) _translations.Remove(_translations.Keys.First());
            _translations[key] = text!;
        }
        RefreshDescription(game, false);
    }
}
