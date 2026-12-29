using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace AchievementLauncher;

public partial class MainWindow
{
    private readonly Dictionary<uint, BitmapImage?> _libraryIcons = new();
    private readonly SemaphoreSlim _iconReads = new(3);

    private void LibraryIcon_Loaded(object sender, RoutedEventArgs e) => LoadLibraryIcon((Image)sender);
    private void LibraryIcon_Changed(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Image image && image.IsLoaded) LoadLibraryIcon(image);
    }

    private async void LoadLibraryIcon(Image image)
    {
        image.Source = null;
        if (image.DataContext is not SteamGame game) return;
        uint id = game.AppId;
        if (!_libraryIcons.TryGetValue(id, out var icon))
        {
            await _iconReads.WaitAsync();
            try
            {
                if (_closing || image.DataContext != game) return;
                icon = await Task.Run(() =>
                {
                    string? steam = SteamGameLoader.GetSteamPath();
                    if (string.IsNullOrWhiteSpace(steam)) return null;
                    string root = Path.Combine(steam, "appcache", "librarycache");
                    string folder = Path.Combine(root, id.ToString());
                    var files = new List<string> { Path.Combine(root, $"{id}_icon.jpg"), Path.Combine(folder, "icon.jpg") };
                    if (Directory.Exists(folder)) files.AddRange(Directory.EnumerateFiles(folder, "*.jpg").Take(24));
                    foreach (var file in files)
                    {
                        if (!File.Exists(file)) continue;
                        using var stream = File.OpenRead(file);
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.DecodePixelWidth = 48;
                        bitmap.StreamSource = stream;
                        bitmap.EndInit();
                        if (bitmap.PixelWidth != bitmap.PixelHeight) continue;
                        bitmap.Freeze();
                        return bitmap;
                    }
                    return null;
                });
                if (_libraryIcons.Count >= 512) _libraryIcons.Remove(_libraryIcons.Keys.First());
                _libraryIcons[id] = icon;
            }
            catch (Exception) { _libraryIcons[id] = null; } // Local Steam artwork is optional.
            finally { _iconReads.Release(); }
        }
        if (image.DataContext == game) image.Source = icon;
    }

    private void GameName_Click(object sender, MouseButtonEventArgs e) => TabAchievements.IsChecked = true;

    private void GameInfo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SteamGame game }) GamesList.SelectedItem = game;
        if (_currentGame == null) return;
        TabSpecs.IsChecked = true;
        TabGameInfo.IsChecked = true;
    }

    private void GameSection_Changed(object sender, RoutedEventArgs e)
    {
        if (TabGameInfo?.IsChecked == true && TabDiscussions?.IsChecked == true)
            _ = OpenDiscussionsInsideAreaAsync();
    }

    private void RefreshFacts(SteamGame game, bool loading = false)
    {
        if (_currentGame != game || GameFacts == null) return;
        var rows = new Dictionary<string, string> { ["Steam"] = $"AppID {game.AppId}  ·  {game.LibraryStatusText}" };
        if (!string.IsNullOrWhiteSpace(game.Developer)) rows["Разработчик"] = game.Developer;
        if (!string.IsNullOrWhiteSpace(game.ReleaseDate)) rows["Дата выхода"] = game.ReleaseDate;
        if (game.StoreFacts != null)
            foreach (var pair in game.StoreFacts) rows[pair.Key] = pair.Value;
        GameFacts.ItemsSource = UiLanguage.UseCatalog ? rows.Select(pair => new KeyValuePair<string,string>(
            UiLanguage.Text(pair.Key switch
            {
                "Разработчик" => "Developer", "Дата выхода" => "Release date", "Издатель" => "Publisher",
                "Жанры" => "Genres", "Возможности" => "Features", "Платформы" => "Platforms",
                "Дополнения" => "DLC", "Языки" => "Languages",
                _ => pair.Key.Replace(" · минимум", " · minimum").Replace(" · рекомендовано", " · recommended")
            }), pair.Value)).ToList() : rows;
        SpecsStatus.Text = !loading && game.DescriptionAppId != game.AppId && game.StoreFacts?.Count > 0
            ? (UiLanguage.UseCatalog ? UiLanguage.Text("Demo · Details from the full game’s Steam page.") : "Демо · Сведения со страницы полной игры в Steam.")
            : loading ? (UiLanguage.UseCatalog ? UiLanguage.Text("Loading store data…") : "Загрузка данных магазина…") : game.StoreFacts?.Count > 0
            ? (UiLanguage.UseCatalog ? UiLanguage.Text("Source: Steam. Only published details are shown.") : "Источник — Steam. Показаны сведения, опубликованные для этой игры.")
            : (UiLanguage.UseCatalog ? UiLanguage.Text("Details unavailable. Check the store page.") : "Дополнительные сведения недоступны. Проверьте страницу магазина.");
    }

    internal static Dictionary<string, string> ParseStoreFacts(JsonElement data)
    {
        static string Read(JsonElement value, string key) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field)
                && field.ValueKind == JsonValueKind.String ? field.GetString() ?? "" : "";
        static string Clean(string raw)
        {
            string s = Regex.Replace(raw, @"<(br\s*/?|li|/p)>", "\n", RegexOptions.IgnoreCase);
            s = WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]*>", "")).Replace('\u00a0', ' ');
            return Regex.Replace(s, @"(\s*\n\s*)+", "\n").Trim();
        }
        var rows = new Dictionary<string,string>();
        void Add(string name, string raw)
        {
            var value = Clean(raw);
            if (value.Length > 0) rows[name] = value;
        }
        foreach (var (key, title) in new[] { ("developers","Разработчик"), ("publishers","Издатель"),
            ("genres","Жанры"), ("categories","Возможности") })
        {
            if (data.TryGetProperty(key, out var items) && items.ValueKind == JsonValueKind.Array)
                Add(title, string.Join("  ·  ", items.EnumerateArray().Select(i =>
                    i.ValueKind == JsonValueKind.String ? i.GetString() : Read(i,"description"))
                    .Where(v => !string.IsNullOrWhiteSpace(v))));
        }
        if (data.TryGetProperty("platforms", out var platforms) && platforms.ValueKind == JsonValueKind.Object)
            Add("Платформы", string.Join("  ·  ", platforms.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.True)
                .Select(p => p.Name switch { "windows" => "Windows", "mac" => "macOS", "linux" => "Linux", _ => p.Name })));
        if (data.TryGetProperty("achievements", out var achievements) && achievements.ValueKind == JsonValueKind.Object &&
            achievements.TryGetProperty("total", out var count) && count.ValueKind == JsonValueKind.Number)
            Add((UiLanguage.UseCatalog ? UiLanguage.Text("Achievements") : "Достижения"), count.ToString());
        if (data.TryGetProperty("dlc", out var dlc) && dlc.ValueKind == JsonValueKind.Array)
            Add("Дополнения", dlc.GetArrayLength().ToString());
        Add("Языки", Read(data, "supported_languages"));
        foreach (var (key, os) in new[] { ("pc_requirements","Windows"), ("mac_requirements","macOS"), ("linux_requirements","Linux") })
        {
            if (!data.TryGetProperty(key, out var requirements)) continue;
            Add(os + " · минимум", Read(requirements, "minimum"));
            Add(os + " · рекомендовано", Read(requirements, "recommended"));
        }
        return rows;
    }
}
