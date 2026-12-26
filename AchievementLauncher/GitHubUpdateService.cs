using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace AchievementLauncher.Services;

public sealed record UpdateCheckResult(
    bool HasUpdate, string CurrentVersion, string LatestVersion, string? ReleaseNotes,
    string? DownloadUrl = null, long Size = 0, string? Sha256 = null);

public sealed class GitHubUpdateService
{
    internal const string Installer = "AchievementLauncher-Setup-win-x64.exe";
    private const string Repo = "Guy3489/achievement-launcher";
    private const long MaxBytes = 512L * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("AchievementLauncher", GetCurrentVersion()));
        return client;
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        return ver?.ToString(3) ?? "1.0.0";
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        resp.EnsureSuccessStatusCode();
        return ParseRelease(await resp.Content.ReadAsStringAsync(ct), GetCurrentVersion());
    }

    private static Version ParseVersion(string value)
    {
        if (!Version.TryParse(value, out var version))
            throw new InvalidDataException("Некорректная версия релиза GitHub.");
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }

    internal static UpdateCheckResult ParseRelease(string json, string current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        string latest = tag.TrimStart('v', 'V');
        if (tag != latest && tag.Length != latest.Length + 1)
            throw new InvalidDataException("Некорректный тег GitHub.");
        if (ParseVersion(latest) <= ParseVersion(current))
            return new(false, current, latest, null);

        string? notes = root.TryGetProperty("body", out var body) ? body.GetString() : null;
        string url = $"https://github.com/{Repo}/releases/download/{tag}/{Installer}";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != Installer ||
                    asset.GetProperty("browser_download_url").GetString() != url) continue;

                long size = asset.GetProperty("size").GetInt64();
                string? digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (size is < 2 or > MaxBytes || digest is not { Length: 71 } ||
                    !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                    !digest[7..].All(Uri.IsHexDigit))
                    throw new InvalidDataException("GitHub не вернул размер или SHA-256 установщика.");
                return new(true, current, latest, notes, url, size, digest[7..]);
            }
        }
        throw new InvalidDataException($"Для версии {latest} пока нет установщика Windows x64.");
    }

    public async Task<string> DownloadInstallerAsync(UpdateCheckResult release,
        IProgress<int>? progress, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(15));
        using var resp = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        resp.EnsureSuccessStatusCode();
        if (resp.Content.Headers.ContentLength is long length && length != release.Size)
            throw new InvalidDataException("Размер установщика отличается от указанного в релизе.");
        await using var input = await resp.Content.ReadAsStreamAsync(limit.Token);
        return await SaveVerifiedAsync(input, release, progress, limit.Token).ConfigureAwait(false);
    }

    internal static async Task<string> SaveVerifiedAsync(Stream input, UpdateCheckResult release,
        IProgress<int>? progress, CancellationToken ct)
    {
        var dir = Directory.CreateTempSubdirectory("AchievementLauncher-");
        string target = Path.Combine(dir.FullName, Installer);
        string partial = target + ".part";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                byte[] buffer = new byte[81920];
                long total = 0;
                int previous = -1;
                int count;
                while ((count = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += count;
                    if (total > release.Size) throw new InvalidDataException("Превышен размер файла.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                    int percent = (int)(total * 99 / release.Size);
                    if (percent != previous) progress?.Report(previous = percent);
                }
                if (total != release.Size ||
                    !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), release.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Файл повреждён или загружен не полностью. Повторите загрузку.");
            }
            ct.ThrowIfCancellationRequested();
            File.Move(partial, target);
            progress?.Report(100);
            return target;
        }
        catch
        {
            try { File.Delete(partial); dir.Delete(); } catch (IOException) { }
            throw;
        }
    }

    public static void LaunchInstallerAndExit(string path)
    {
        using var process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true })
            ?? throw new InvalidOperationException("Не удалось запустить установщик.");
        System.Windows.Application.Current.Shutdown();
    }
}
