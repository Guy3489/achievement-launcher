using System.Diagnostics;
using LauncherDownload;
using AchievementLauncher;
using AchievementLauncher.Services;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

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

        timer.Tick += (_, _) =>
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
                    w.SettingsOverlay.Visibility = System.Windows.Visibility.Visible;
                    w.ChkReducedMotion.IsChecked = true;
                    w.PreviewIntro.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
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
        var pages = new[] { w.PageTheme, w.PageGames, w.PageSteam, w.PageUpdate, w.PageEffects };
        foreach (var (tab, expected) in new[] { (w.PrefTheme, 2), (w.PrefGames, 1), (w.PrefSteam, 1), (w.PrefUpdate, 1), (w.PrefAll, 5) })
        {
            tab.IsChecked = true;
            Check(pages.Count(p => p.Visibility == System.Windows.Visibility.Visible) == expected, "settings " + tab.Name);
        }
        foreach (var toggle in new[] { w.ChkShowAppIds, w.ChkCompactGames, w.ChkShowAchDescriptions, w.ChkReducedMotion,
            w.ChkConfirmBulkActions, w.ChkPinAchievementsToTop, w.ChkRestoreLastGame, w.ChkDisconnectOnGameChange,
            w.ChkOpenLinksInSteam, w.ChkAllowFullscreen, w.ChkAutoTrack, w.ChkStartLogo, w.ChkTabSidebar, w.ChkFastDiscussion })
        {
            Check(toggle.IsEnabled && toggle.Visibility == System.Windows.Visibility.Visible &&
                pages.Any(p => p.IsAncestorOf(toggle)), "available setting " + toggle.Name);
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
                Check(intro.WaitForExit(20000) && intro.ExitCode == 0, "AL animation and preview on launch " + launch);
            }
            using var ui = Process.Start(new ProcessStartInfo(exe, "--settings") { UseShellExecute = false })!;
            Check(ui.WaitForExit(20000) && ui.ExitCode == 0, "settings window");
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
                Check(window.TrailerSourceBox.Items.Count == 3 && window.TrailerSourceBox.SelectedIndex == 0, "trailer source options");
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
