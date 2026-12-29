using System.IO;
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
        "it" => "italian", "tr" => "turkish", "bg" => "bulgarian", "cs" => "czech",
        "da" => "danish", "el" => "greek", "fi" => "finnish", "hu" => "hungarian",
        "id" => "indonesian", "ja" => "japanese", "ko" => "koreana", "ms" => "malay",
        "nl" => "dutch", "no" => "norwegian", "ro" => "romanian", "sv" => "swedish",
        "th" => "thai", "vi" => "vietnamese", "zh-CN" => "schinese", "zh-TW" or "zh-HK" => "tchinese",
        "pt-BR" => "brazilian", "pt-PT" => "portuguese", "es-419" => "latam", "ar" => "arabic",
        _ => InterfaceLocales.Find(code) != null ? "english" : null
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

    internal static bool Ready(string code, string? text) => code == "ru" &&
        !string.IsNullOrWhiteSpace(text) && Regex.IsMatch(text, @"[А-Яа-яЁё]{2}") &&
        !Regex.IsMatch(text, @"[іІїЇєЄґҐ]");

    private sealed record SavedText(DateTime Saved, string Text);
    internal static async Task<string?> Cached(HttpClient http, string root, uint id, string code,
        CancellationToken ct, string? existing = null)
    {
        if (id == 0 || StoreLocale(code) == null) return null;
        if (Ready(code, existing)) return existing;
        string path = Path.Combine(root, $"translation-{id}-{code}.dat");
        var cached = await Task.Run(() =>
        {
            try { return PrivacyStorageService.LoadProtectedJson<SavedText>(path); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
        }, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (cached != null && !string.IsNullOrWhiteSpace(cached.Text) && cached.Saved > DateTime.UtcNow.AddDays(-7))
            return cached.Text;
        string? value = await Fetch(http, id, code, ct, existing).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(value))
        {
            try { PrivacyStorageService.SaveProtectedJson(path, new SavedText(DateTime.UtcNow, value)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { }
        }
        return value;
    }

    internal static async Task<string?> Fetch(HttpClient http, uint id, string code, CancellationToken ct,
        string? existing = null)
    {
        if (id == 0 || StoreLocale(code) is not { } locale) return null;
        if (Ready(code, existing)) return existing;
        async Task<string> Store(string language)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                string url = $"https://store.steampowered.com/api/appdetails?appids={id}&l={language}&filters=basic";
                using var doc = JsonDocument.Parse(await http.GetStringAsync(url, timeout.Token).ConfigureAwait(false));
                if (doc.RootElement.TryGetProperty(id.ToString(), out var node) &&
                    node.TryGetProperty("data", out var data) && data.TryGetProperty("short_description", out var field))
                {
                    string value = Clean(field.GetString());
                    if (value.Length > 0) return value;
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException) { }
            var batch = await SteamCatalog.Browse(http, [id], language, ct).ConfigureAwait(false);
            return batch.TryGetValue(id, out var item) ? item.Description : "";
        }

        static bool Cyrillic(string value) => Regex.IsMatch(value, @"\p{IsCyrillic}");
        var target = Store(locale);
        var original = code == "ru" || locale == "english" ? null : Store("english");
        string local = await target.ConfigureAwait(false);
        if (local.Length > 0 && ((code == "ru" && Cyrillic(local)) || (code == "en" && !Cyrillic(local))))
            return local;
        string english = original != null ? await original.ConfigureAwait(false)
            : code == "en" || local.Length > 0 ? local
            : !string.IsNullOrWhiteSpace(existing) ? existing : await Store("english").ConfigureAwait(false);
        if (local.Length > 0 && !local.Equals(english, StringComparison.OrdinalIgnoreCase) &&
            (code != "ru" || Cyrillic(local))) return local;
        string source = english.Length > 0 ? english : local.Length > 0 ? local : Clean(existing);
        if (source.Length == 0 || source.Length > 2000) return null;
        string from = Cyrillic(source) ? "ru" : "en";
        if (from == code) return source;
        async Task<string?> TranslatePart(string part)
        {
            string targetCode = code switch { "es-419" => "es", "pt-PT" => "pt", _ => code };
            string url = "https://api.mymemory.translated.net/get?langpair=" + from + "%7C" + targetCode + "&q=" + Uri.EscapeDataString(part);
            using var json = JsonDocument.Parse(await http.GetStringAsync(url, ct).ConfigureAwait(false));
            var root = json.RootElement;
            if (!root.TryGetProperty("responseStatus", out var status) || status.ToString() != "200" ||
                !root.TryGetProperty("responseData", out var data) || !data.TryGetProperty("translatedText", out var field)) return null;
            var result = Clean(field.GetString());
            if (result.Length == 0 || result.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase)) return null;
            return result;
        }
        var pieces = Parts(source).ToArray();
        var translated = new string?[pieces.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, pieces.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct },
            async (index, _) => translated[index] = await TranslatePart(pieces[index]).ConfigureAwait(false)).ConfigureAwait(false);
        if (translated.Any(string.IsNullOrWhiteSpace)) return null;
        string final = string.Join(" ", translated);
        if (final.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            (code == "ru" && !Cyrillic(final))) return null;
        return final;
    }
}

public partial class MainWindow
{
    private CancellationTokenSource? _translationCts;
    private readonly Dictionary<(uint Id,string Code),string> _translations = new();
    private (uint Id,string Code)? _translationKey;
    private bool _missingTranslation;
    private string? _translationInput;
    private SteamGame? _translationGame;

    private void InterfaceLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || InterfaceLanguage.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _settings.Language = value;
        UiLanguage.Apply(this, value);
        SyncGuideSource();
        ApplyTheme();
        UpdateConnectionButtonsState();
        UpdateEmptyAchievementsOverlay();
        RefreshSortLabel();
        if (_isGamesLoaded)
        {
            LibraryStatusText.Text = BuildLibrarySummaryText();
            if (!_readingLibrary) SetSyncNote();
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

    private void DescriptionMeasureChanged(object sender, SizeChangedEventArgs e)
    {
        bool overflows = e.NewSize.Height > 2 * GameDescriptionText.LineHeight + 1;
        DescriptionToggle.Visibility = overflows ? Visibility.Visible : Visibility.Collapsed;
        if (!overflows) DescriptionToggle.IsChecked = false;
    }

    private void DescriptionToggled(object sender, RoutedEventArgs e)
    {
        bool expanded = DescriptionToggle.IsChecked == true;
        GameDescriptionText.MaxHeight = expanded ? double.PositiveInfinity : 2 * GameDescriptionText.LineHeight;
        GameDescriptionText.TextTrimming = expanded ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        DescriptionScroll.VerticalScrollBarVisibility = expanded ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        DescriptionScroll.ScrollToTop();
    }

    private void RefreshDescription(SteamGame game, bool loading)
    {
        if (_translationGame != game) DescriptionToggle.IsChecked = false;
        string code = _settings.DescriptionLocale == "ui" ? _settings.Language : _settings.DescriptionLocale;
        var key = (Id: game.DescriptionAppId, Code: code);
        bool changed = key != _translationKey || _translationGame != game || _translationInput != game.ShortDescription;
        if (changed)
        {
            _translationCts?.Cancel();
            _translationCts?.Dispose();
            _translationCts = null;
            _translationKey = key;
            _translationGame = game;
            _translationInput = game.ShortDescription;
            _missingTranslation = false;
        }
        if (GameDescriptions.Ready(code, game.ShortDescription))
        {
            if (_translations.Count >= 128 && !_translations.ContainsKey(key)) _translations.Remove(_translations.Keys.First());
            _translations[key] = game.ShortDescription!;
        }
        bool cached = _translations.TryGetValue(key, out string? text);
        string original = !string.IsNullOrWhiteSpace(game.ShortDescription) ? game.ShortDescription :
            loading ? (UiLanguage.UseCatalog ? UiLanguage.Text("Loading description…") : "Загрузка описания…") :
            (UiLanguage.UseCatalog ? UiLanguage.Text("No description available.") : "Описание недоступно.");
        bool enabled = GameDescriptions.StoreLocale(code) != null;
        bool pending = enabled && !cached && !_missingTranslation;
        GameDescriptionText.Text = cached ? text! : pending
            ? (UiLanguage.UseCatalog ? UiLanguage.Text("Translating… ") : "Переводим… ") + (game.ShortDescription ?? "") : original;
        GameDescriptionText.ToolTip = cached && text != original
            ? text + "\n\n" + (UiLanguage.UseCatalog ? UiLanguage.Text("Original: ") : "Оригинал: ") + original
            : _missingTranslation ? (UiLanguage.UseCatalog ? UiLanguage.Text("Click to retry translation. ") : "Нажмите, чтобы повторить перевод. ") + original : original;
        GameDescriptionText.Cursor = _missingTranslation ? System.Windows.Input.Cursors.Hand : null;
        if (!changed || cached || !enabled) return;
        _translationCts = new CancellationTokenSource();
        _ = TranslateDescriptionAsync(game, key, _translationCts.Token);
    }

    private void RetryTranslation(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_missingTranslation || _currentGame == null) return;
        _translationKey = null;
        RefreshDescription(_currentGame, false);
    }

    private async Task TranslateDescriptionAsync(SteamGame game, (uint Id,string Code) key, CancellationToken ct)
    {
        string? text = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                await Task.Delay(attempt == 0 ? 60 : 650, ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(21));
                text = await GameDescriptions.Cached(_iconHttpClient, DetailsCacheDir, key.Id, key.Code, timeout.Token, game.ShortDescription);
                if (!string.IsNullOrWhiteSpace(text)) break;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException) { }
        }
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
