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

    var movie = Trailer.Parse("""{"10":{"data":{"movies":[{"name":"bad"},{"name":"OK","webm":{"480":"http://example.org/a.webm"},"hls_h264":"https://example.org/b.m3u8"}]}}}""", 10);
    Check(movie?.Title == "OK" && movie.Candidates.Length == 2 && movie.Candidates[0].StartsWith("https:"), "trailer metadata");
    var html = MainWindow.BuildReleaseVideoPlayerHtml(movie!, 7);
    Check(!html.Contains("__VIDEO_URL_JSON__") && !html.Contains("__VIDEO_META_JSON__") &&
        html.Contains("\"session\":7") && html.Length < 2000000, "WebView template");
    if (Environment.GetEnvironmentVariable("HlsDir") != null)
        Check(!html.Contains("__HLS_BASE64__") && html.Length > 300000, "bundled HLS engine");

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
