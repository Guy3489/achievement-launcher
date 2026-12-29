using System.Net.Http;
using System.Diagnostics;
using LauncherDownload;
using AchievementLauncher;
using AchievementLauncher.Services;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

[System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
static extern int ReadWindowStyle(IntPtr hwnd, int index);

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("OK " + name);
}

if (args is ["--steam-session", var key, var fixtureApp] && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
{
    using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "AL-" + key, System.IO.Pipes.PipeDirection.InOut);
    pipe.Connect(5000);
    using var input = new StreamReader(pipe);
    using var output = new StreamWriter(pipe) { AutoFlush = true };
    var reply = new SteamReply(Items: [new SteamEntry("one", "Test", "Test", false, null)], Account: "test");
    output.WriteLine(JsonSerializer.Serialize(reply));
    if (fixtureApp == "103") { Thread.Sleep(30000); return; }
    while (input.ReadLine() != null)
    {
        if (fixtureApp == "102") return;
        output.WriteLine(JsonSerializer.Serialize(reply));
    }
    return;
}

if (args is ["--check-intro"] && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
{
    int result = 1;
    var display = new Thread(() =>
    {
        var app = new System.Windows.Application();
        var w = new MainWindow();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        var limit = Stopwatch.StartNew();
        var visible = new Stopwatch();
        byte[]? first = null;
        bool full = false, fading = false, preview = false;

        byte[] ReadFrame()
        {
            var frame = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)w.ActualWidth, (int)w.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            frame.Render(w.LaunchIntro);
            var center = w.IntroLogo.TranslatePoint(new System.Windows.Point(77, 77), w.LaunchIntro);
            var pixels = new byte[144 * 144 * 4];
            frame.CopyPixels(new System.Windows.Int32Rect((int)center.X - 72, (int)center.Y - 72, 144, 144),
                pixels, 144 * 4, 0);
            return pixels;
        }

        timer.Tick += async (_, _) =>
        {
            try
            {
                if (limit.Elapsed.TotalSeconds > 12) throw new Exception("Intro did not finish");
                if (w.LaunchIntro.IsVisible)
                {
                    if (first == null)
                    {
                        Check(w.IntroLogo.IsVisible && w.IntroLogo.Source != null && w.IntroLogo.ActualWidth > 100, "AL visible");
                        first = ReadFrame();
                        visible.Start();
                    }
                    if (!full && w.IntroLogo.Opacity >= 0.99 && w.IntroCaption.Opacity >= 0.99)
                    {
                        var next = ReadFrame();
                        int changed = first.Zip(next).Count(p => Math.Abs(p.First - p.Second) > 24);
                        Check(changed > 1500 && next.Distinct().Count() > 40, "AL pixels changed " + changed);
                        full = true;
                    }
                    if (full && w.LaunchIntro.Opacity < 0.98) fading = true;
                    return;
                }
                Check(full && fading && visible.ElapsedMilliseconds >= 1250, "AL fade and dismissal " + visible.ElapsedMilliseconds + "ms");
                if (!preview)
                {
                    preview = true;
                    first = null;
                    visible.Reset();
                    full = fading = false;
                    timer.Stop();
                    var originalDescription = w.GameDescriptionText.Text;
                    void SetDescription(string value)
                    {
                        w.GameDescriptionText.Text = value;
                        w.UpdateLayout();
                    }
                    SetDescription("Короткое описание.");
                    Check(w.DescriptionToggle.Visibility == System.Windows.Visibility.Collapsed, "description hides arrow for short text");
                    SetDescription(string.Join(" ", Enumerable.Repeat("Симулятор космической таможни.", 16)));
                    Check(w.DescriptionToggle.IsVisible && w.GameDescriptionText.ActualHeight <= 35, "description preview with down arrow");
                    w.DescriptionToggle.IsChecked = true;
                    w.UpdateLayout();
                    Check(w.GameDescriptionText.ActualHeight > 35 && w.GameDescriptionText.TextTrimming == System.Windows.TextTrimming.None,
                        "description expands");
                    SetDescription(string.Join("\n", Enumerable.Repeat("Длинное описание", 30)));
                    Check(w.DescriptionScroll.ScrollableHeight > 0 && w.DescriptionScroll.ActualHeight <= 137, "description scrolls inside header");
                    w.DescriptionToggle.IsChecked = false;
                    w.UpdateLayout();
                    Check(w.GameDescriptionText.ActualHeight <= 35 && w.GameDescriptionText.TextTrimming == System.Windows.TextTrimming.CharacterEllipsis,
                        "description collapses");
                    w.DescriptionToggle.IsChecked = true;
                    SetDescription("Одна строка\nВторая строка");
                    Check(w.DescriptionToggle.Visibility == System.Windows.Visibility.Collapsed && w.DescriptionToggle.IsChecked == false,
                        "description resets when new text fits");
                    SetDescription(originalDescription);
                    w.SettingsOverlay.Visibility = System.Windows.Visibility.Visible;
                    w.PrefTheme.IsChecked = true;
                    await Task.Delay(120);
                    w.UpdateLayout();
                    var menu = w.InterfaceLanguage;
                    menu.IsDropDownOpen = true;
                    await Task.Delay(200);
                    w.UpdateLayout();
                    var search = (System.Windows.Controls.TextBox)menu.Template.FindName("LanguageQuery",menu);
                    search.Text = "немецкий";
                    await Task.Delay(80);
                    var results = menu.Items.Cast<System.Windows.Controls.ComboBoxItem>()
                        .Where(item => item.Visibility == System.Windows.Visibility.Visible).ToArray();
                    Check(search.IsVisible && results.Length == 1 && results[0].Tag as string == "de", $"language popup filters to one result: menu {menu.IsVisible}, open {menu.IsDropDownOpen}, field {search.IsVisible}, focused {search.IsKeyboardFocused}, count {results.Length}");
                    menu.IsDropDownOpen = false;
                    search.Clear();
                    w.ChkReducedMotion.IsChecked = true;
                    w.PreviewIntro.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    timer.Start();
                    return;
                }
                w.ChkReducedMotion.IsChecked = false;
                result = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            timer.Stop();
            w.Close();
        };
        w.ContentRendered += (_, _) => timer.Start();
        app.Run(w);
    });
    display.SetApartmentState(ApartmentState.STA);
    display.Start();
    display.Join();
    Environment.ExitCode = result;
    return;
}

if (args is ["--settings"] && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
{
    var display = new Thread(() =>
    {
        var app = new System.Windows.Application();
        var w = new MainWindow();
        w.SettingsOverlay.Visibility = System.Windows.Visibility.Visible;
        var handle = new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        foreach (bool allow in new[] { false, true, false })
        {
            w.ChkAllowFullscreen.IsChecked = allow;
            int style = ReadWindowStyle(handle, -16);
            Check((style & 0x40000) == 0 && (style & 0x20000) != 0 && ((style & 0x10000) != 0) == allow,
                "fixed window frame, minimize allowed, maximize " + allow);
        }
        Check(w.BtnSave.Background == w.FindResource("BgSelected") && w.BtnLockAll.Background == w.FindResource("BgElevated") &&
            w.BtnUnlockAll.Background == w.FindResource("BgElevated"), "neutral achievement actions");
        w.SettingsOverlay.Visibility = System.Windows.Visibility.Collapsed;
        w.LaunchIntro.Visibility = System.Windows.Visibility.Collapsed;
        foreach (var (width, height) in new[] { (1366, 680), (1920, 1000), (2560, 1360), (1280, 640) })
        {
            var size = new System.Windows.Size(width, height);
            w.FitViewport(width, height, true);
            w.WindowViewport.Measure(size);
            w.WindowViewport.Arrange(new System.Windows.Rect(size));
            foreach (var button in new[] { w.BtnSave, w.BtnUnlockAll, w.BtnLockAll })
            {
                var bottom = button.TranslatePoint(new System.Windows.Point(0, button.ActualHeight), w.WindowViewport).Y;
                Check(button.ActualHeight > 0 && bottom > 0 && bottom <= height - 12,
                    $"bottom bar {button.Name} at {width}x{height}: {bottom}");
            }
        }
        w.FitViewport(1140, 680, false);
        Check(w.RootLayoutGrid.Margin.Bottom == 0 && w.RootScaleTransform.ScaleY == 1, "normal window spacing restored");
        w.BindLibrary([
            new SteamGame { Name = "Zeta", AppId = 401, IsInstalled = true },
            new SteamGame { Name = "Alpha", AppId = 402, IsInstalled = true },
            new SteamGame { Name = "Demo", AppId = 403, IsInstalled = true, StoreType = "demo" },
            new SteamGame { Name = "Shared", AppId = 404, IsFromOtherAccount = true },
            new SteamGame { Name = "Online", AppId = 405 } ]);
        static void Click(System.Windows.Controls.Button b) => b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        w.WindowViewport.Measure(new System.Windows.Size(1140, 680));
        w.WindowViewport.Arrange(new System.Windows.Rect(0, 0, 1140, 680));
        var top = w.BtnFilterAll.TranslatePoint(new System.Windows.Point(), w.WindowViewport);
        var tabs = new[] { w.FilterInstalled, w.FilterDemos, w.FilterOther };
        var y = tabs.Select(b => b.TranslatePoint(new System.Windows.Point(), w.WindowViewport).Y).ToArray();
        Check(y.All(v => v > top.Y && Math.Abs(v - y[0]) < 1) &&
            w.GamesList.TranslatePoint(new System.Windows.Point(), w.WindowViewport).Y > y[0], "three inline tabs under All and above games");
        Check(w.GamesList.Items.Count == 5 && w.AllLibraryCount.Text == "5", "all games including uninstalled");
        Check(w.AllSurface.IsAncestorOf(w.SortLibrary) && w.AllSurface.IsAncestorOf(w.BtnFilterAll) &&
            w.SortLibrary.ActualWidth >= 36 && w.BtnFilterAll.ActualWidth >= 190, "single library header with sort icon");
        foreach (var (b, count) in new[] { (w.FilterInstalled,w.CountInstalled), (w.FilterDemos,w.CountDemos), (w.FilterOther,w.CountOther) })
        {
            string actual = count.Text;
            foreach (var value in new[] { actual, "66", "99999" })
            {
                count.Text = value;
                w.WindowViewport.Measure(new System.Windows.Size(1140, 680));
                w.WindowViewport.Arrange(new System.Windows.Rect(0, 0, 1140, 680));
                var end = count.TranslatePoint(new System.Windows.Point(count.ActualWidth,0),b);
                Check(end.X > 10 && end.X <= b.ActualWidth + 0.5 && b.ActualHeight <= 36, "inline count " + b.Name + " " + value);
            }
            count.Text = actual;
        }
        Click(w.FilterInstalled);
        Check(w.GamesList.Items.Count == 2 && ((SteamGame)w.GamesList.Items[0]).AppId == 402, "installed and sorted");
        Click(w.SortLibrary);
        Check(((SteamGame)w.GamesList.Items[0]).AppId == 401, "descending inside selected tab");
        Check(w.SortFlip.ScaleY < 0 && w.FilterInstalled.Tag as string == "active", "sort arrow without resetting shelf");
        Click(w.FilterDemos);
        Check(w.GamesList.Items.Count == 1 && ((SteamGame)w.GamesList.Items[0]).AppId == 403, "demo tab");
        Click(w.FilterOther);
        Check(w.GamesList.Items.Count == 1 && ((SteamGame)w.GamesList.Items[0]).AppId == 404, "third-party tab");
        w.SearchBox.Text = "not in library";
        Check(w.GamesList.Items.Count == 0, "search within category");
        Click(w.BtnFilterAll);
        Check(w.GamesList.Items.Count == 5 && w.SearchBox.Text == "", "all resets category and search");
        Check(LibrarySections.Build([], [new GamePlan { Name = "Manual", Platform = "GOG" }, new GamePlan { AppId = 1 }],
            Shelf.Other, "gog", false).Count == 1, "manual routes without duplicate Steam games");
        Check(w.RefreshLibrary.IsEnabled && w.RefreshLibrary.ToolTip as string == "Сверить библиотеку со Steam" &&
            w.OpenSteam.Content as string == "Запустить Steam", "Steam scan and start controls");
        Check(w.PageUpdate.IsAncestorOf(w.RemoveApplication), "removal in System settings");
        w.SettingsOverlay.Visibility = System.Windows.Visibility.Visible;
        var pages = new[] { w.PageTheme, w.PageGames, w.PageSteam, w.PageUpdate, w.PageEffects };
        foreach (var (tab, expected) in new[] { (w.PrefTheme, 2), (w.PrefGames, 1), (w.PrefSteam, 1), (w.PrefUpdate, 1), (w.PrefAll, 5) })
        {
            tab.IsChecked = true;
            Check(pages.Count(p => p.Visibility == System.Windows.Visibility.Visible) == expected, "settings " + tab.Name);
        }
        foreach (var toggle in new[] { w.ChkShowAppIds, w.ChkCompactGames, w.ChkShowAchDescriptions, w.ChkReducedMotion,
            w.ChkConfirmBulkActions, w.ChkPinAchievementsToTop, w.ChkRestoreLastGame, w.ChkDisconnectOnGameChange,
            w.ChkOpenLinksInSteam, w.ChkAllowFullscreen, w.ChkAutoTrack, w.ChkStartLogo, w.ChkTabSidebar, w.ChkFastDiscussion, w.ChkAutomaticUpdates })
        {
            Check(toggle.IsEnabled && toggle.Visibility == System.Windows.Visibility.Visible &&
                pages.Any(p => p.IsAncestorOf(toggle)), "available setting " + toggle.Name);
        }
        w.PrefTheme.IsChecked = true;
        w.InterfaceLanguage.SelectedIndex = 1;
        Check(w.TabAchievements.Content as string == "Achievements" && w.BtnConnectGame.Content as string == "Connect", "English interface immediately");
        w.DescriptionLanguage.SelectedIndex = 2;
        Check(w.DescriptionLanguage.Items.Count == 12 && w.InterfaceLanguage.SelectedIndex == 1, "separate language preferences");
        var picker = w.InterfaceLanguage;
        picker.ApplyTemplate();
        var languages = picker.Items.Cast<System.Windows.Controls.ComboBoxItem>().ToList();
        var options = languages.Select(l => (string)l.Tag).ToList();
        Check(languages.Count == 135 && options.Distinct().Count() == languages.Count &&
            languages.Count == InterfaceLocales.Available.Length, "interface languages " + options.Count);
        foreach (var tag in new[] { "uk", "de", "fr", "it", "es", "es-419", "pt-BR", "pt-PT", "ja", "zh-CN", "zh-TW",
            "ar", "bg", "cs", "da", "nl", "fi", "el", "hu", "id", "ko", "ms", "no", "pl", "ro", "sv", "th", "tr", "vi" })
            Check(options.Contains(tag), "language option " + tag);
        var german = languages.Single(l => (string)l.Tag == "de");
        foreach (var query in new[] { "немецкий", "DEUTSCH", "de", "German" })
            Check(w.FilterLanguages(query) > 0 && german.Visibility == System.Windows.Visibility.Visible, "language search " + query);
        Check(w.FilterLanguages("123456789@") == 0 && w.FilterLanguages("") == languages.Count, "language search reset");
        picker.SelectedItem = german;
        Check(w.TabAchievements.Content as string == "Errungenschaften" && w.BtnConnectGame.Content as string == "Verbinden" &&
            w.PrefTheme.Content as string == "Darstellung", "language switch German");
        picker.SelectedItem = languages.Single(l => (string)l.Tag == "ar");
        Check(w.PageTheme.FlowDirection == System.Windows.FlowDirection.RightToLeft && w.TabAchievements.Content as string == "الإنجازات",
            "language switch Arabic settings");
        picker.SelectedItem = languages.Single(l => (string)l.Tag == "ja");
        Check(w.PageTheme.FlowDirection == System.Windows.FlowDirection.LeftToRight && w.TabAchievements.Content as string == "実績" &&
            w.DescriptionLanguage.SelectedIndex == 2, "language switch Japanese and independent descriptions");
        w.InterfaceLanguage.SelectedIndex = 0;
        Check(w.TabAchievements.Content as string == "Достижения" && w.DescriptionLanguage.SelectedIndex == 2, "Russian UI restored");
        w.DescriptionLanguage.SelectedIndex = 0;
        w.PrefSteam.IsChecked = true;
        w.GuideSourceBox.SelectedIndex = 1;
        Check(w.GoogleGuideSearch.Visibility == System.Windows.Visibility.Collapsed && w.GuideHelp.Text.Contains("Steam"), "Steam only");
        w.GuideSourceBox.SelectedIndex = 2;
        Check(w.GoogleGuideSearch.Visibility == System.Windows.Visibility.Visible && w.GuideHelp.Text.Contains("Enter"), "Google without game");
        if (Environment.GetEnvironmentVariable("CHECK_GUIDES") == "true") CaptureDocs(w);
        w.GuideSourceBox.SelectedIndex = 0;
        w.TrailerSourceBox.SelectedIndex = 0;
        if (Environment.GetEnvironmentVariable("CHECK_CATALOG") == "true")
        {
            // Exercise the real card with the startup scan and selection running together.
            var demo = new SteamGame { AppId = 5408260, Name = "Игра (AppID 5408260)", IsInstalled = true };
            Click(w.BtnFilterAll);
            w.SettingsOverlay.Visibility = System.Windows.Visibility.Collapsed;
            var library = new List<SteamGame> { demo };
            w.BindLibrary(library);
            var dispatcher = w.Dispatcher;
            _ = dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    var clock = Stopwatch.StartNew();
                    var scan = w.ClassifyLibraryGamesAsync(library, default);
                    w.GamesList.SelectedItem = demo;
                    w.DescriptionLanguage.SelectedIndex = 2;
                    while (clock.Elapsed.TotalSeconds < 16 && (w.GameBanner.Source == null ||
                        !w.GameDescriptionText.Text.Contains("метро", StringComparison.OrdinalIgnoreCase) ||
                        w.GameDescriptionText.Text.StartsWith("Переводим"))) await Task.Delay(150);
                    await scan.WaitAsync(TimeSpan.FromSeconds(6));
                    var ru = w.GameDescriptionText.Text;
                    w.DescriptionLanguage.SelectedIndex = 3;
                    while (clock.Elapsed.TotalSeconds < 28 && (w.GameDescriptionText.Text == ru ||
                        w.GameDescriptionText.Text.StartsWith("Переводим"))) await Task.Delay(150);
                    var en = w.GameDescriptionText.Text;
                    bool languages = ru.Contains("метро", StringComparison.OrdinalIgnoreCase) && en.Length > 30 && !en.Any(c => c >= 'А' && c <= 'я');
                    Console.WriteLine($"Live WPF card: {w.SelectedGameTitle.Text} · {demo.AppId} · {demo.StoreType}, shelf {w.CountDemos.Text}, banner {w.GameBanner.Source != null}, ru {ru.Length}, en {en.Length}, languages {languages}, scan {scan.IsCompleted}");
                }
                catch (Exception ex) { Console.WriteLine("Live WPF error " + ex.Message); }
                finally
                {
                    w.DescriptionLanguage.SelectedIndex = 0;
                    w.Close();
                    app.Shutdown();
                }
            });
            app.Run();
            return;
        }
        w.Close();
        app.Shutdown();
    });
    display.SetApartmentState(ApartmentState.STA);
    display.Start();
    display.Join();
    return;
}

if (args is ["--test-window"] && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
{
    var display = new Thread(() =>
    {
        var app = new System.Windows.Application();
        var window = new System.Windows.Window { Title = "Launcher test fixture", Width = 260, Height = 100 };
        var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timeout.Tick += (_, _) => window.Close();
        timeout.Start();
        app.Run(window);
    });
    display.SetApartmentState(ApartmentState.STA);
    display.Start();
    display.Join();
    return;
}

var root = Directory.CreateTempSubdirectory("launcher-tests-");
try
{
    var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "steamapps")).FullName;
    var second = Directory.CreateDirectory(Path.Combine(root.FullName, "Диск 2", "steamapps")).FullName;
    var lib = Path.GetDirectoryName(second)!.Replace(@"\", @"\\");
    File.WriteAllText(Path.Combine(apps, "libraryfolders.vdf"), $"\"path\" \"{lib}\"\n\"1\" \"{lib}\"");
    var paths = SteamGameLoader.GetSteamAppsDirectories(root.FullName);
    Check(paths.Count == 2 && paths.Contains(second), "secondary Steam library and deduplication");
    var game = Directory.CreateDirectory(Path.Combine(second, "common", "Example")).FullName;
    const string manifest = "\"installdir\" \"Example\" ";
    bool Installed(string state) => SteamGameLoader.ResolveManifestDirectory(second, manifest + state) != null;
    Check(!Installed("\"StateFlags\" \"4\""), "stale manifest");
    File.WriteAllText(Path.Combine(game, "example.dat"), "ok");
    Check(Installed("\"StateFlags\" \"6\"") && Installed("") && !Installed("\"StateFlags\" \"2\""), "installation flags");
    Check(SteamGameLoader.ReadAppIds("""{ "123" { "789" {} } "456" { "txt" "}" } }""")
        .SequenceEqual(new uint[] { 123, 456 }), "exclude nested numeric keys");

    Check(SteamGameLoader.MatchesSteamFolder(game, paths) && !SteamGameLoader.MatchesSteamFolder(root.FullName, paths),
        "library recovered installs must be inside Steam common");
    var requiredLabels = UiLanguage.Read("de").Keys.ToHashSet(StringComparer.Ordinal);
    foreach (var language in InterfaceLocales.Available.Skip(2))
    {
        var labels = UiLanguage.Read(language.Code);
        if (labels.Count != 413 || !requiredLabels.SetEquals(labels.Keys) || labels.Any(pair => string.IsNullOrWhiteSpace(pair.Value)))
            throw new Exception("Incomplete language " + language.Code + " " + labels.Count);
        foreach (var (labelKey,labelValue) in labels)
        {
            static string Markers(string text) => string.Join("/", System.Text.RegularExpressions.Regex.Matches(text, @"\{[0-9]+\}").Select(m=>m.Value).Order());
            if (Markers(labelKey) != Markers(labelValue)) throw new Exception("Format tokens differ in " + language.Code + " " + labelKey);
        }
    }
    Console.WriteLine("OK language dictionaries " + InterfaceLocales.Available.Length);
    const string fixtureAccount = "76561197960265851";
    Check(SteamGameLoader.ConfigPath(root.FullName, null) == null &&
        SteamGameLoader.ConfigPath(root.FullName, fixtureAccount) == Path.Combine(root.FullName, "userdata", "123", "config", "localconfig.vdf"),
        "account exact Steam ID, no fallback to another user's folder");
    const string conf = """
        "UserLocalConfigStore" {
          "apps" { "11" {} }
          "Software" { "Valve" { "Steam" { "apps" {
             "620" { "controllers" { "888" {} } } "222" { "LastPlayed" "0" }
          } } } }
        }
        """;
    Check(SteamGameLoader.ConfigGames(conf).SequenceEqual(new uint[] {620,222}), "library only direct app keys from Valve/Steam/apps");
    const string indexText = """
        "libraryfolders" { "0" { "path" "C:\\Games" "apps" { "620" "3124" "777" "0" } }
             "1" { "apps" { "220" "554534" "620" "255" } } }
        """;
    Check(SteamLibrary.InstalledIndex(indexText).SetEquals([620u,777u,220u]), "library Steam index from two disks without sizes or duplicates");
    using var api = new HttpClient(new ProfileFixture());
    var list = await SteamLibrary.OwnedGames(api, fixtureAccount, new string('A',32), default);
    Check(list?.Count == 2 && SteamLibrary.Parse("""{"response":{}}""") == null &&
        SteamLibrary.Parse("<html>Private</html>") == null && SteamLibrary.Parse("<bad") == null,
        "profile validation, private or malformed responses and Steam tools");
    using (var noKey = new HttpClient(new NoRequests()))
    {
        Check(await SteamLibrary.OwnedGames(noKey, fixtureAccount, null, default) == null &&
            await SteamLibrary.OwnedGames(noKey, null, new string('A',32), default) == null,
            "profile requires explicit key and valid active account");
    }
    var fixtures = new List<SteamGame> {
        new() { AppId=620, Name="AppID: 620", IsInstalled=true, IsFromOtherAccount=true },
        new() { AppId=888, Name="Shared game", IsInstalled=true, IsFromOtherAccount=true } };
    SteamLibrary.Merge(fixtures,list!);
    Check(fixtures.Count == 3 && fixtures[0].Name == "Portal 2" && fixtures[0].IsInstalled &&
        !fixtures[0].IsFromOtherAccount && fixtures[1].IsFromOtherAccount && fixtures.Any(g=>g.AppId==220 && !g.IsInstalled),
        "library merge identifies AppID, keeps shared game, adds uninstalled game");
    foreach (bool shard in new[] {false,true})
    {
        using var vdf = new MemoryStream();
        using var writer = new BinaryWriter(vdf);
        byte[] table = "appinfo\0common\0name\0type\0parent\0"u8.ToArray();
        using var data = new MemoryStream();
        using (var binary = new BinaryWriter(data,System.Text.Encoding.UTF8,true))
        {
            binary.Write((byte)0); binary.Write(0);
            binary.Write((byte)0); binary.Write(1);
            binary.Write((byte)1); binary.Write(2); binary.Write("Тестовая игра Demo\0"u8);
            binary.Write((byte)1); binary.Write(3); binary.Write("Demo\0"u8);
            binary.Write((byte)2); binary.Write(4); binary.Write(720830);
            binary.Write(new byte[] { 8,8,8 });
        }
        writer.Write(shard ? 0x0756442a : 0x07564429);
        writer.Write(1);
        if (shard)
        {
            writer.Write(1); writer.Write(256); writer.Write(1); writer.Write(16+72);
            writer.Write(5); writer.Write(table.Length); writer.Write((int)data.Length+20);
            writer.Write(0L); writer.Write(5408260); writer.Write(0); writer.Write((int)data.Length+20);
            writer.Write(72); writer.Write(new byte[72]); writer.Write(table); writer.Write(new byte[20]);
            writer.Write(data.ToArray());
        }
        else
        {
            writer.Write(16+8+60+data.Length+4); writer.Write(5408260); writer.Write((int)data.Length+60);
            writer.Write(new byte[60]); writer.Write(data.ToArray()); writer.Write(0); writer.Write(5); writer.Write(table);
        }
        vdf.Position = 0;
        var testApp = new SteamGame { AppId = 5408260, Name = "Игра (AppID 5408260)" };
        SteamAppIndex.Read(vdf, new() { [5408260] = testApp });
        Check(testApp.Name == "Тестовая игра Demo" && testApp.IsDemo && testApp.DescriptionAppId == 720830,
            "library offline AppID recovery, shard " + shard);
    }
    using (var speed = new HttpClient(new DescriptionFixture()))
    {
        var existing = await GameDescriptions.Fetch(speed, 620, "ru", default, "Мгновенный перевод");
        Check(existing == "Мгновенный перевод", "fast already-localized text skips web");
        var first = await GameDescriptions.Cached(speed,root.FullName,620,"fr",default);
        using var offline = new HttpClient(new NoRequests());
        Check(first == "Le jeu" && await GameDescriptions.Cached(offline,root.FullName,620,"fr",default) == first,
            "cached translation survives restart without any requests");
    }
    using (var catalogHttp = new HttpClient(new CatalogFixture()))
    {
        var batch = await SteamCatalog.Browse(catalogHttp, [620, 452280, 5408260, 98], "russian", default);
        Check(batch.Count == 2 && batch[620].Type == "game" && batch[452280].Type == "demo" &&
            batch[452280].Parent == 427520 && batch[620].Header.EndsWith("header.jpg"), "batch game and demo, skip DLC and hidden");
        var hidden = new SteamGame { AppId = 5408260, Name = "Игра (AppID 5408260)", IsInstalled = true };
        var other = new SteamGame { AppId = 620, Name = "Portal 2" };
        var entry = await SteamCatalog.Lookup(catalogHttp, hidden.AppId, default);
        Check(entry != null && entry.Parent == 720830, "hidden demo catalog parent");
        SteamCatalog.Apply(hidden, entry!);
        Check(hidden.Name == "Subtransit Drive Demo" && hidden.AppId == 5408260 && hidden.DescriptionAppId == 720830 &&
            LibrarySections.Build([hidden, other], [], Shelf.Demos, "", false).Single() == hidden &&
            LibrarySections.Build([hidden, other], [], Shelf.All, "", false).First() == other, "5408260 auto sort by name and demo, preserve launch ID");
        Check(await GameDescriptions.Fetch(catalogHttp, hidden.DescriptionAppId, "ru", default) == "Симулятор метро",
            "translate demo from parent after missing store data");
        Check(await GameDescriptions.Fetch(catalogHttp, 999, "ru", default, "The game") == "Перевод игры",
            "translation from existing public text after store errors");
        Check(SteamGameLoader.IsPlaceholderName("Welcome to Steam"), "reject Steam home page as title");
    }
    if (Environment.GetEnvironmentVariable("CHECK_CATALOG") == "true")
    {
        using var online = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        try
        {
            var demo = await SteamCatalog.Lookup(online, 5408260, default);
            var catalog = await SteamCatalog.Browse(online, [620, 452280, 720830], "russian", default);
            Console.WriteLine($"Live lookup: {demo?.Name}, {demo?.Type}, parent {demo?.Parent}, batch {catalog.Count}");
            if (demo != null && catalog.TryGetValue(demo.Parent, out var item))
            {
                string? ru = await GameDescriptions.Fetch(online, demo.Parent, "ru", default);
                string? en = await GameDescriptions.Fetch(online, demo.Parent, "en", default);
                Console.WriteLine($"Live descriptions: ru {ru?.Length}, en {en?.Length}, different {ru != en}");
                if (!string.IsNullOrEmpty(item.Header))
                {
                    byte[] jpeg = await online.GetByteArrayAsync(item.Header);
                    Console.WriteLine($"Live demo header: {jpeg.Length} bytes, JPEG {jpeg.Length > 1024 && jpeg[0] == 255 && jpeg[1] == 216}");
                }
            }
        }
        catch (Exception ex) { Console.WriteLine("Live catalog unavailable: " + ex.Message); }
    }

    var longText = string.Join(' ', Enumerable.Repeat("Головоломка 🎮", 70));
    var partsOfText = GameDescriptions.Parts(longText).ToArray();
    Check(GameDescriptions.StoreLocale("uk") == "ukrainian" && GameDescriptions.StoreLocale("off") == null &&
        partsOfText.All(v => System.Text.Encoding.UTF8.GetByteCount(v) <= 500) && string.Join(" ",partsOfText) == longText, "description language and Unicode segments");
    using (var languageHttp = new HttpClient(new DescriptionFixture()))
    {
        Check(await GameDescriptions.Fetch(languageHttp, 620, "ru", default) == "Игра", "Steam description preferred");
        Check(await GameDescriptions.Fetch(languageHttp, 620, "fr", default) == "Le jeu", "machine translation fallback");
        Check(await GameDescriptions.Fetch(languageHttp, 620, "off", default) == null, "automatic translation off");
    }
    var google = AchievementGuides.GoogleUrl("A&B + DLC", "Тайна #1")!;
    Check(google.StartsWith("https://www.google.com/search?q=") && !google.Contains('&') &&
        Uri.UnescapeDataString(google).Contains("\"A&B + DLC\" Тайна #1") && AchievementGuides.GoogleUrl(null,null) == null &&
        AchievementGuides.GoogleUrl("Portal 2", null) != null && AchievementGuides.GoogleUrl(null, "головоломка") != null,
        "offline game guide search without Steam or launch");
    foreach (var site in VideoSite.All)
    {
        string videoPath = site.Id switch { "rutube" => "/video/" + new string('a',32) + "/", "vk" => "/video-13_35", _ => "/video/x23abc" };
        string link = "https://" + site.Host + videoPath;
        string title = "Portal 2 официальный трейлер";
        var sample = JsonSerializer.Serialize(new[]{ new[]{ "https://example.org" + videoPath, title },
            new[]{ link + "?ref=test", title } });
        Check(site.Allows(site.Search("Portal 2 & friends")) && !site.Allows("https://" + site.Host + ".example.org") &&
            site.Match("Dota 2", sample) == null && site.Match("Portal 2", sample) == link &&
            site.Match("Portal 2", JsonSerializer.Serialize(new[]{ new[]{link, title + " реакция"} })) == null, "trailer search " + site.Name);
    }
    var goal = new GuideTarget(620, "Portal 2", ["Босс ямы", "Pit Boss"]);
    var guideVideos = AchievementGuides.RankClips(goal, [
        new("00000000001", "Portal 2 All achievements guide", "x"),
        new("00000000002", "Other Game Pit Boss Achievement Guide", "x"),
        new("00000000003", "Portal 2 Pit Boss II Trophy Guide", "x"),
        new("00000000004", "Portal 2 Pit Boss Trailer", "x"),
        new("00000000005", "Portal 2 Pit Boss Trophy Guide", "a"),
        new("00000000005", "Pit Boss Achievement Guide Portal 2", "a"),
        new("00000000006", "Portal 2 Как получить достижение «Босс ямы»", "b"),
        new("00000000007", "Portal 2 Pit Boss Achievement", "c"),
        new("00000000008", "Portal 2 Pit Boss Trophy", "d")]);
    Check(guideVideos.Select(c => c.Id).SequenceEqual(["00000000006", "00000000005", "00000000007"]),
        "three distinct matching guides, local title first");
    Check(AchievementGuides.RankClips(goal, [new("12345678901", "Portal 2 no guide here", "a")]).Count == 0,
        "no unrelated video fallback");
    const string stats = """{\"api_name\":\"ACH.WRONG\",\"name\":\"Other\",\"description\":\"x\"},{\"api_name\":\"ACH.COMPLIANT\",\"name\":\"Pit Boss\",\"description\":\"Desc\"}""";
    Check(AchievementGuides.Localized(stats, "ACH.COMPLIANT") == ("Pit Boss","Desc"), "localized guide title by Steam API key");
    const string guidesHtml = """
        <a class="workshopItemCollection ugc" data-appid="42" data-publishedfileid="51"><div class="workshopItemTitle">Pit Boss</div></a>
        <a class="workshopItemCollection ugc" data-appid="620" data-publishedfileid="52"><div class="workshopItemTitle">Achievement Guide</div><div class="workshopItemShortDesc">All</div></a>
        <a class="workshopItemCollection" data-appid="620" data-publishedfileid="53"><div class="workshopItemTitle">How to get &quot;Pit Boss&quot;</div></a>
        """;
    var pages = AchievementGuides.ReadList(guidesHtml, 620);
    Check(pages.Count == 2 && AchievementGuides.Direct(pages[0], goal) == null &&
        AchievementGuides.Direct(pages[1], goal)?.Url == "https://steamcommunity.com/sharedfiles/filedetails/?id=53",
        "Steam direct guide and app isolation");
    const string walkthrough = """
        <div class="subSection detailBox" id="12345"><div class="subSectionTitle">Chapter 9</div>
        <div class="subSectionDesc"><b>Achievement #27 – Pit Boss:</b><br>Specific instructions.</div></div>
        """;
    var hit = AchievementGuides.Section(walkthrough, pages[0], goal);
    Check(hit != null && hit.Url.Contains("#12345:~:text=") && hit.Excerpt.Contains("Specific instructions"), "target Steam section");
    Check(AchievementGuides.Section("<div class='comment'>Pit Boss</div>", pages[0], goal) == null, "exclude comment-only matches");

    if (Environment.GetEnvironmentVariable("CHECK_GUIDES") == "true")
    {
        using var http = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
        using var timeout = new CancellationTokenSource(25000);
        var lookup = new AchievementGuides(http);
        var portal = new GuideTarget(620, "Portal 2", ["Pit Boss"]);
        var english = await lookup.English(620, "ACH.COMPLIANT", timeout.Token);
        Console.WriteLine("Live Steam metadata " + (english.Name == "Pit Boss"));
        try
        {
            var steamHit = await lookup.Steam(portal, timeout.Token);
            Console.WriteLine("Live Steam guide " + (steamHit?.Url ?? "none"));
        }
        catch (Exception ex) { Console.WriteLine("Live Steam unavailable " + ex.Message); }
        try
        {
            var ytHits = await lookup.Videos(portal, timeout.Token);
            Console.WriteLine("Live YouTube guides " + ytHits.Count + " " + string.Join(" ", ytHits.Select(c => c.Id)));
        }
        catch (Exception ex) { Console.WriteLine("Live YouTube unavailable " + ex.Message); }
    }

    const string videoSearch = """
        {"videoRenderer":{"videoId":"12345678901","title":{"runs":[{"text":"Example Game Fan Trailer"}]}}}
        {"videoRenderer":{"videoId":"12345678902","title":{"runs":[{"text":"Another Game Official Trailer"}]}}}
        {"videoRenderer":{"videoId":"12345678903","title":{"runs":[{"text":"Example Game Official Trailer"}]},"ownerText":{"runs":[{"text":"Viewer"}]}}}
        {"videoRenderer":{"videoId":"12345678904","title":{"runs":[{"text":"Example Game Launch Trailer"}]},"ownerText":{"runs":[{"text":"Studio"}]}}}
        """;
    var clips = YouTubeClip.Find(videoSearch, "Example Game", "Studio");
    Check(clips.Count == 2 && clips[0].Id == "12345678904", "embedded trailer title, channel match and fallback");
    Check(YouTubeClip.ParseId("https://youtu.be/12345678901?t=2") == "12345678901" &&
        YouTubeClip.ParseId("https://www.youtube.com/watch?v=12345678901") == "12345678901" &&
        YouTubeClip.ParseId("https://invalid.example/watch?v=12345678901") == null, "YouTube link validation");
    var movies = Trailer.ParseAll("""{"10":{"data":{"movies":[{"mp4":{"max":"https://example.org/a"}},{"webm":"https://example.org/a"},{"name":"B","hls_h264":"https://example.org/b.m3u8"},{"mp4":"file:///bad"}]}}}""", 10);
    Check(movies.Length == 2 && movies[1].Title == "B", "distinct official movie fallback");
    using var store = JsonDocument.Parse("""{"pc_requirements":{"minimum":"<b>CPU</b><br>RAM &amp; GPU"},"platforms":{"windows":true,"mac":false},"genres":[{"description":"RPG"}]}""");
    var facts = MainWindow.ParseStoreFacts(store.RootElement);
    Check(facts["Windows · минимум"] == "CPU\nRAM & GPU" && facts["Платформы"] == "Windows" && facts["Жанры"] == "RPG", "game specifications");

    AchievementItem[] targets = [
        new() { Id = "a", Name = "Unlocked", RarityPercent = 99, IsUnlocked = true },
        new() { Id = "b", Name = "Secret", RarityPercent = 98, IsHidden = true },
        new() { Id = "c", Name = "DLC", RarityPercent = 97, IsDlcAchievement = true },
        new() { Id = "d", Name = "Common", RarityPercent = 80 },
        new() { Id = "e", Name = "Pinned", RarityPercent = 30, IsPinned = true },
        new() { Id = "f", Name = "Rare", RarityPercent = 1 }];
    Check(MainWindow.Recommend(targets)?.Id == "d" && MainWindow.Recommend(targets[..3]) == null, "eligible next goal");
    var unchanged = new AchievementItem { IsUnlocked = false, SteamState = false };
    Check(!unchanged.HasLocalEdit, "unchanged row must not overwrite remote unlock");
    unchanged.IsUnlocked = true;
    Check(unchanged.HasLocalEdit, "explicit change detected");
    var plan = new GamePlan { Name = "Game" };
    Check(plan.Suggest(targets) == 3 && plan.Goals[0].AchievementId == "e" && plan.Suggest(targets) == 0, "route recommendations and duplicates");
    Check(plan.Add(" Chapter 1 ") && !plan.Add("chapter 1"), "personal goal");
    var plansFile = Path.Combine(root.FullName, "routes.dat");
    plan.Goals[2].Done = true;
    PrivacyStorageService.SaveProtectedJson(plansFile, new[] { plan });
    Check(PrivacyStorageService.LoadProtectedJson<List<GamePlan>>(plansFile)![0].Goals[2].Done, "protected route round trip");

    var movie = Trailer.Parse("""{"10":{"data":{"movies":[{"name":"bad"},{"name":"OK","webm":{"480":"http://example.org/a.webm"},"hls_h264":"https://example.org/b.m3u8"}]}}}""", 10);
    Check(movie?.Title == "OK" && movie.Candidates.Length == 2 && movie.Candidates[0].StartsWith("https:"), "trailer metadata");
    var html = MainWindow.BuildReleaseVideoPlayerHtml(movie!, 7);
    Check(!html.Contains("__VIDEO_URL_JSON__") && !html.Contains("__VIDEO_META_JSON__") &&
        html.Contains("\"session\":7") && html.Length < 2000000, "WebView template");
    if (Environment.GetEnvironmentVariable("HlsDir") != null)
        Check(!html.Contains("__HLS_BASE64__") && html.Length > 300000, "bundled HLS engine");

    if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
    {
        if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "Launcher.Tests.exe");
            for (int launch = 1; launch <= 2; launch++)
            {
                using var intro = Process.Start(new ProcessStartInfo(exe, "--check-intro") { UseShellExecute = false })!;
                Check(intro.WaitForExit(45000) && intro.ExitCode == 0, "AL animation and preview on launch " + launch);
            }
            using var ui = Process.Start(new ProcessStartInfo(exe, "--settings") { UseShellExecute = false })!;
            Check(ui.WaitForExit(45000) && ui.ExitCode == 0, "settings window");
            await using (var normal = await SteamSession.StartAsync(101, default, exe))
            {
                Check((await normal.SendAsync(new())).Items?.Count == 1, "read Steam worker snapshot");
                await normal.DisposeAsync();
                Check(!normal.Alive, "worker closed on disconnect");
            }
            await using (var stopped = await SteamSession.StartAsync(102, default, exe))
            {
                var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                stopped.Exited += _ => ended.TrySetResult(true);
                try { await stopped.SendAsync(new()); throw new Exception("missing disconnect"); }
                catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
                Check(await ended.Task.WaitAsync(TimeSpan.FromSeconds(5)) && !stopped.Alive, "launcher survives external worker stop during request");
            }
            await using var stuck = await SteamSession.StartAsync(103, default, exe);
            await using var extra = await SteamSession.StartAsync(101, default, exe);
            await Task.WhenAll(SteamSession.CloseAllAsync(), extra.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(9));
            Check(!stuck.Alive && !extra.Alive, "shutdown waits for both normal and stuck workers");
            using var fixture = Process.Start(new ProcessStartInfo(exe, "--test-window") { UseShellExecute = false })!;
            var folders = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) {
                [Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)] = 101,
                [Path.Combine(root.FullName, "other")] = 202
            };
            try
            {
                Check(SpinWait.SpinUntil(() => { fixture.Refresh(); return fixture.MainWindowHandle != IntPtr.Zero; }, 12000),
                    "fixture window opened");
                Check(MainWindow.RunningApp(folders, 202) == 101, "detect running game in matching folder");
                fixture.CloseMainWindow();
                Check(fixture.WaitForExit(5000) && MainWindow.RunningApp(folders, 101) == 0, "detect game exit");
            }
            finally { if (!fixture.HasExited) fixture.Kill(); }
        }
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new System.Windows.Application();
                var window = new MainWindow();
                var panel = (System.Windows.FrameworkElement)window.Content;
                var size = new System.Windows.Size(880, 515);
                void Layout()
                {
                    panel.Measure(size);
                    panel.Arrange(new System.Windows.Rect(size));
                    panel.UpdateLayout();
                }
                Layout();
                Check(window.AchievementsList.ActualHeight > 90 && window.BtnSettings.ActualWidth > 65, "compact WPF layout");
                void Click(System.Windows.Controls.Button btn) =>
                    btn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                window.ShowHint(targets[3], "app:d");
                Layout();
                Check(window.NextPanel.ActualHeight > 50 && window.NextPanel.ActualHeight <= window.AchievementsList.ActualHeight &&
                    System.Windows.Controls.Grid.GetRow(window.NextPanel) == System.Windows.Controls.Grid.GetRow(window.AchievementsList) &&
                    window.NextPanel.DataContext == targets[3], "achievement popup inside list");
                window.HideHint();
                window.ShowHint(targets[3], "app:d");
                Check(window.NextPanel.Visibility == System.Windows.Visibility.Collapsed, "dismissed hint stays hidden");
                Click(window.BtnSettings);
                Check(window.TrailerSourceBox.Items.Count == 6 && window.TrailerSourceBox.SelectedIndex == 0, "trailer source options");
                foreach (var page in new[] {window.PrefTheme,window.PrefGames,window.PrefSteam,window.PrefUpdate})
                {
                    page.IsChecked = true;
                    Layout();
                    Check(window.SettingsOverlay.ActualHeight > 300 && page.ActualWidth > 60, "settings " + page.Name);
                }
                window.SettingsOverlay.Visibility = System.Windows.Visibility.Collapsed;
                Click(window.RouteButton);
                Layout();
                Check(window.NewGame.ActualWidth > 100, "route with no Steam account");
                window.RouteOverlay.Visibility = System.Windows.Visibility.Collapsed;
                window.TabGameInfo.IsChecked = true;
                Layout();
                Check(window.TabDiscussions.ActualWidth > 40 && window.AchievementsTabContent.Visibility == System.Windows.Visibility.Collapsed, "nested discussions");
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new Exception("WPF smoke test failed", error);
    }

    byte[] bytes = [77, 90, 1, 2, 3];
    string filename = GitHubUpdateService.Installer;
    string url = $"https://github.com/Guy3489/achievement-launcher/releases/download/v1.0.9/{filename}";
    string json = JsonSerializer.Serialize(new { tag_name = "v1.0.9", assets = new[] {
        new { name = filename, size = bytes.Length, browser_download_url = url, digest = "sha256:" + Convert.ToHexString(SHA256.HashData(bytes)) }
    }});
    using var metadata = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
    var installer = Downloads.SelectInstaller(Downloads.ReadRelease(metadata));
    string part = Path.Combine(root.FullName, "test.part");
    await Downloads.CopyAsync(new MemoryStream(bytes), installer, part, new Progress<long>(), default);
    Check(File.ReadAllBytes(part).SequenceEqual(bytes), "standalone downloader and JSON");
    try { Downloads.Verify(new MemoryStream(new byte[5]), installer); throw new Exception("corruption accepted"); }
    catch (InvalidDataException) { Check(true, "standalone downloader rejects corruption"); }

    var installedRoot = Directory.CreateDirectory(Path.Combine(root.FullName, "installed")).FullName;
    var uninstaller = Path.Combine(installedRoot, "unins000.exe");
    Check(LegacyInstall.Match(installedRoot, installedRoot, "Guy3489", "\"" + uninstaller + "\"") == uninstaller &&
        LegacyInstall.Match(installedRoot, installedRoot, "Other", uninstaller) == null &&
        LegacyInstall.Match(installedRoot, installedRoot, "Guy3489", uninstaller + " /arg") == null &&
        LegacyInstall.Match(installedRoot, installedRoot, "Guy3489", Path.Combine(root.FullName, "unins000.exe")) == null,
        "only registered legacy uninstaller in expected directory");
    Check(GitHubUpdateService.IsPortable(installedRoot), "portable mode");
    File.WriteAllText(Path.Combine(installedRoot, "unins000.exe"), "");
    File.WriteAllText(Path.Combine(installedRoot, "unins000.dat"), "");
    Check(!GitHubUpdateService.IsPortable(installedRoot), "Inno installation detected");
    string archive = "AchievementLauncher-v1.0.9-win-x64.zip";
    string zipJson = json.Replace(filename, archive);
    var zipUpdate = GitHubUpdateService.ParseRelease(zipJson, "1.0.8", portable: true);
    Check(zipUpdate.Portable && zipUpdate.DownloadUrl!.EndsWith(archive), "portable archive for matching tag");
    try { GitHubUpdateService.ParseRelease(json, "1.0.8", portable: true); throw new Exception("wrong package"); }
    catch (InvalidDataException) { Check(true, "no installer fallback in portable mode"); }
    var release = GitHubUpdateService.ParseRelease(json, "1.0.8");
    Check(release.HasUpdate && !GitHubUpdateService.ParseRelease(json, "1.0.9.0").HasUpdate, "release versions");
    try { GitHubUpdateService.ParseRelease(json.Replace("github.com", "example.org"), "1.0.8"); throw new Exception("URL accepted"); }
    catch (InvalidDataException) { Check(true, "reject unexpected source"); }

    async Task<string> Save(byte[] data, CancellationToken ct = default)
    {
        using var stream = new MemoryStream(data);
        return await GitHubUpdateService.SaveVerifiedAsync(stream, release, null, ct);
    }
    string path = await Save(bytes);
    Check(File.ReadAllBytes(path).SequenceEqual(bytes), "verified file");
    File.Delete(path);
    Directory.Delete(Path.GetDirectoryName(path)!);
    foreach (var bad in new[] { bytes[..3], new byte[bytes.Length], new byte[9] })
    {
        try { await Save(bad); throw new Exception("invalid file accepted"); }
        catch (InvalidDataException) { Check(true, $"reject invalid input ({bad.Length} bytes)"); }
    }
    try { await Save(bytes, new CancellationToken(true)); throw new Exception("ignored cancellation"); }
    catch (OperationCanceledException) { Check(true, "cancel download"); }
}
finally { root.Delete(recursive: true); }

static void CaptureDocs(MainWindow w)
{
    // Render only the test window with synthetic library data, never the desktop.
    void Export(string key, System.Windows.Media.Imaging.BitmapSource bmp)
    {
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var buffer = new MemoryStream();
        png.Save(buffer);
        string data = Convert.ToBase64String(buffer.ToArray());
        for (int i = 0; i < data.Length; i += 2500)
            Console.WriteLine("DOC-" + key + " " + data.Substring(i, Math.Min(2500, data.Length-i)));
    }
    void Layout()
    {
        w.WindowViewport.Measure(new System.Windows.Size(1140,680));
        w.WindowViewport.Arrange(new System.Windows.Rect(0,0,1140,680));
        w.WindowViewport.UpdateLayout();
    }
    void Crop(string key, System.Windows.FrameworkElement element, int height)
    {
        Layout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1140,680,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(w.WindowViewport);
        var p = element.TranslatePoint(new System.Windows.Point(), w.WindowViewport);
        var bounds = new System.Windows.Int32Rect((int)p.X,(int)p.Y,(int)element.ActualWidth,Math.Min(height,(int)element.ActualHeight));
        Export(key,new System.Windows.Media.Imaging.CroppedBitmap(bitmap,bounds));
    }
    using var icon = File.OpenRead("Assets/AchievementLauncher.ico");
    var ico = new System.Windows.Media.Imaging.IconBitmapDecoder(icon, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
    Export("icon",ico.Frames.MaxBy(f=>f.PixelWidth)!);
    w.TrailerSourceBox.SelectedIndex = 0;
    w.SettingsList.ScrollToTop();
    Layout();
    Crop("settings",(System.Windows.FrameworkElement)w.SettingsOverlay.Children[0],409);
    w.PrefTheme.IsChecked = true;
    w.DescriptionLanguage.SelectedIndex = 2;
    Crop("language",(System.Windows.FrameworkElement)w.SettingsOverlay.Children[0],320);
    w.DescriptionLanguage.SelectedIndex = 0;
    w.SettingsOverlay.Visibility = System.Windows.Visibility.Collapsed;
    w.BindLibrary([new SteamGame { Name="Portal 2",AppId=620,IsInstalled=true },
        new SteamGame { Name="Content Warning",AppId=2881650,IsInstalled=true },
        new SteamGame { Name="Half-Life 2",AppId=220,IsInstalled=true },
        new SteamGame { Name="Left 4 Dead 2",AppId=550,IsInstalled=true }]);
    w.FilterInstalled.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    w.SortLibrary.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    w.AllLibraryCount.Text="323"; w.CountInstalled.Text="66"; w.CountDemos.Text="11"; w.CountOther.Text="0";
    Crop("library",w.SidebarPanel,294);
    w.AllLibraryCount.Text="4"; w.CountInstalled.Text="4"; w.CountDemos.Text="0";
    w.LibraryStatusText.Text="В библиотеке Steam · 4";
    w.SelectedGameTitle.Text="Portal 2";
    w.GameMetaText.Text="Valve  ·  2011";
    w.GameDescriptionText.Text="Решайте пространственные головоломки с помощью порталов в лабораториях Aperture Science.";
    w.LaunchRequiredOverlayText.Visibility=System.Windows.Visibility.Collapsed;
    w.BtnLaunchManual.IsEnabled=w.BtnConnectGame.IsEnabled=true;
    w.StatusText.Text="Предпросмотр достижений. Подключитесь к игре, чтобы загрузить прогресс.";
    w.AchievementsList.ItemsSource = new AchievementItem[] {
        new() { Id="portal",Name="Портальный мастер",Description="Пройдите испытание с двумя порталами." },
        new() { Id="cube",Name="Верный спутник",Description="Найдите куб-компаньон." },
        new() { Id="speed",Name="На скорости",Description="Завершите испытание за одну минуту." },
        new() { Id="pit",Name="Босс ямы",Description="Загляните в яму в начале девятой главы." }
    };
    w.ShowHint(new AchievementItem { Id="pit",Name="Босс ямы",RarityPercent=24.6,Description="Загляните в яму в начале девятой главы." }, "guide-demo");
    w.NextPanel.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
    w.NextPanel.Opacity=1;
    Crop("hint",w.NextPanel,200);
    Crop("overview",w.WindowViewport,680);
    w.HideHint();
}

sealed class DescriptionFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var url = request.RequestUri!;
        string json = url.Host switch
        {
            "store.steampowered.com" => JsonSerializer.Serialize(new Dictionary<string,object> {
                ["620"] = new { data = new { short_description = url.Query.Contains("l=russian") ? "Игра" : "The game" } } }),
            "api.mymemory.translated.net" when url.Query.Contains("en%7Cfr") => JsonSerializer.Serialize(
                new { responseStatus = 200, responseData = new { translatedText = "Le jeu" } }),
            _ => throw new Exception("Unexpected translation request")
        };
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}

sealed class CatalogFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        string json = request.RequestUri!.Host switch
        {
            "api.steampowered.com" => """
                {"response":{"store_items":[
                  {"id":620,"appid":620,"name":"Portal 2","success":1,"type":0,"assets":{"header":"header.jpg"}},
                  {"id":452280,"appid":452280,"name":"Factorio Demo","success":1,"type":1,"related_items":{"parent_appid":427520}},
                  {"id":5408260,"appid":0,"success":15,"visible":false},
                  {"id":98,"appid":98,"success":1,"type":4,"name":"DLC"},
                  {"id":720830,"appid":720830,"name":"Subtransit Drive","success":1,"type":0,"basic_info":{"short_description":"Симулятор метро"}}
                ]}}
                """,
            "api.steamcmd.net" => """{"data":{"5408260":{"common":{"name":"Subtransit Drive Demo","parent":"720830","type":"Demo"}}}}""",
            "store.steampowered.com" => throw new HttpRequestException("Temporary store outage"),
            "api.mymemory.translated.net" => """{"responseStatus":200,"responseData":{"translatedText":"Перевод игры"}}""",
            _ => throw new Exception("Unexpected host")
        };
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}

sealed class NoRequests : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        throw new Exception("Unexpected network call on a cache hit");
}

sealed class ProfileFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri?.Host != "api.steampowered.com" || !request.RequestUri.Query.Contains("steamid=76561197960265851") ||
            request.RequestUri.Query.Contains("key=") || !request.Headers.Contains("x-webapi-key"))
            throw new Exception("Invalid Steam endpoint or authorization");
        const string data = """
            {"response":{"games":[{"appid":620,"name":"Portal 2"},{"appid":620,"name":"Portal 2"},
                {"appid":220,"name":"Half-Life 2"},{"appid":228980,"name":"Redistributables"}]}}
            """;
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(data) });
    }
}
