using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace AchievementLauncher.Services;

public sealed record UpdateCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? AssetName,
    string? ReleaseNotes);

public sealed class GitHubUpdateService
{
    private const string Owner = "Guy3489";
    private const string Repo = "achievement-launcher";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("AchievementLauncher", GetCurrentVersion()));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        return ver is null ? "1.0.0" : $"{ver.Major}.{ver.Minor}.{ver.Build}";
    }
    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var current = GetCurrentVersion();
        var url = $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";

        using var resp = await Http.GetAsync(url, ct);
        var rawText = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            var snippet = rawText.Length > 200 ? rawText[..200] : rawText;
            throw new HttpRequestException($"GitHub API вернул {(int)resp.StatusCode} ({resp.ReasonPhrase}): {snippet}");
        }

        var trimmed = rawText.TrimStart();
        if (trimmed.StartsWith('<'))
        {
            var snippet = trimmed.Length > 200 ? trimmed[..200] : trimmed;
            throw new HttpRequestException($"GitHub API вернул HTML вместо JSON: {snippet}");
        }

        using var doc = JsonDocument.Parse(rawText);
        var root = doc.RootElement;

        var rawTag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
        var latestClean = rawTag.TrimStart('v', 'V');
        var notes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() : null;

        string? downloadUrl = null;
        string? assetName = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (string.IsNullOrWhiteSpace(name)) continue;

                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    assetName = name;
                    downloadUrl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    break;
                }
            }
        }

        var hasUpdate = Version.TryParse(NormalizeVersion(current), out var curVer) &&
                        Version.TryParse(NormalizeVersion(latestClean), out var latVer) &&
                        latVer > curVer &&
                        !string.IsNullOrWhiteSpace(downloadUrl);

        return new UpdateCheckResult(hasUpdate, current, latestClean, downloadUrl, assetName, notes);
    }

    public async Task<string> DownloadInstallerAsync(
        string downloadUrl,
        string assetName,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var targetPath = Path.Combine(Path.GetTempPath(), "AchievementLauncherUpdates", assetName);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

        using var resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
        await using var input = await resp.Content.ReadAsStreamAsync(ct);
        await using var output = File.Create(targetPath);

        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            readTotal += read;
            if (totalBytes > 0)
                progress?.Report((int)(readTotal * 100 / totalBytes));
        }

        return targetPath;
    }

    public static void LaunchInstallerAndExit(string installerPath)
    {
        string logPath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementLauncher",
            "installer-launch.log");

        try
        {
            System.IO.Directory.CreateDirectory(
                System.IO.Path.GetDirectoryName(logPath)!);

            System.IO.File.AppendAllText(
                logPath,
                $"ВЫЗОВ: {DateTime.Now:O}\n" +
                $"Путь установщика: {installerPath}\n" +
                $"Стек вызовов:\n" +
                new System.Diagnostics.StackTrace(1, true) +
                "\n-------------------------\n");
        }
        catch
        {
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            UseShellExecute = true
        });

        System.Windows.Application.Current.Shutdown();
    }

    private static string NormalizeVersion(string v)
    {
        var parts = v.Split('-', 2)[0].Split('.');
        return parts.Length switch
        {
            1 => $"{parts[0]}.0.0.0",
            2 => $"{parts[0]}.{parts[1]}.0.0",
            3 => $"{parts[0]}.{parts[1]}.{parts[2]}.0",
            _ => v
        };
    }
}