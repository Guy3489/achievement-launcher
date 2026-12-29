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
    string? DownloadUrl = null, long Size = 0, string? Sha256 = null, bool Portable = false);

public sealed class GitHubUpdateService
{
    internal const string Installer = "AchievementLauncher-Setup-win-x64.exe";
    internal const string Helper = "AchievementLauncher-Update.exe";
    private static readonly string UpdateRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AchievementLauncher", "updates");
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
        return ParseRelease(await resp.Content.ReadAsStringAsync(ct), GetCurrentVersion(), IsPortable(AppContext.BaseDirectory));
    }

    internal static bool IsPortable(string root) =>
        !Directory.EnumerateFiles(root, "unins???.exe").Any(file => File.Exists(Path.ChangeExtension(file, ".dat")));

    private static Version ParseVersion(string value)
    {
        if (!Version.TryParse(value, out var version))
            throw new InvalidDataException("Некорректная версия релиза GitHub.");
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }

    internal static UpdateCheckResult ParseRelease(string json, string current, bool portable = false)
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
        string filename = portable ? $"AchievementLauncher-v{latest}-win-x64.zip" : Installer;
        string url = $"https://github.com/{Repo}/releases/download/{tag}/{filename}";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != filename ||
                    asset.GetProperty("browser_download_url").GetString() != url) continue;

                long size = asset.GetProperty("size").GetInt64();
                string? digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (size is < 2 or > MaxBytes || digest is not { Length: 71 } ||
                    !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                    !digest[7..].All(Uri.IsHexDigit))
                    throw new InvalidDataException("GitHub не вернул размер или SHA-256 пакета.");
                return new(true, current, latest, notes, url, size, digest[7..], portable);
            }
        }
        throw new InvalidDataException($"Для версии {latest} не найден файл {filename}.");
    }

    public async Task<string> DownloadPackageAsync(UpdateCheckResult release,
        IProgress<int>? progress, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(15));
        using var resp = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        resp.EnsureSuccessStatusCode();
        if (resp.Content.Headers.ContentLength is long length && length != release.Size)
            throw new InvalidDataException("Размер пакета отличается от указанного в релизе.");
        await using var input = await resp.Content.ReadAsStreamAsync(limit.Token);
        return await SaveVerifiedAsync(input, release, progress, limit.Token).ConfigureAwait(false);
    }

    internal static async Task<string> SaveVerifiedAsync(Stream input, UpdateCheckResult release,
        IProgress<int>? progress, CancellationToken ct)
    {
        var dir = Directory.CreateDirectory(Path.Combine(UpdateRoot, Guid.NewGuid().ToString("N")));
        string target = Path.Combine(dir.FullName, release.Portable ? "update.zip" : Installer);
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

    public static async Task StartUpdateAsync(string package, UpdateCheckResult release, CancellationToken ct)
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(package)!);
        string ticket = dir.Name;
        if (!Guid.TryParseExact(ticket, "N", out _) || dir.Parent?.FullName != UpdateRoot ||
            !string.Equals(Environment.ProcessPath, Path.Combine(AppContext.BaseDirectory, "AchievementLauncher.exe"),
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Обновление доступно в готовой версии лаунчера для Windows.");
        string copy = Path.Combine(dir.FullName, Helper);
        File.Copy(Path.Combine(AppContext.BaseDirectory, Helper), copy, false);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\AL-Update-" + ticket);
        using var proceed = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\AL-Apply-" + ticket);
        var start = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = dir.FullName };
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add(release.Portable ? "portable" : "setup");
        start.ArgumentList.Add(release.Sha256!);
        using var worker = Process.Start(start) ?? throw new IOException("Не удалось запустить обновление.");
        var elapsed = Stopwatch.StartNew();
        while (!ready.WaitOne(0))
        {
            if (worker.HasExited)
            {
                string error = Path.Combine(dir.FullName, "error.txt");
                throw new IOException(File.Exists(error) ? File.ReadAllText(error) : "Не удалось подготовить файлы обновления.");
            }
            if (elapsed.Elapsed > TimeSpan.FromSeconds(60))
            {
                if (!worker.HasExited) worker.Kill();
                await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3));
                throw new TimeoutException("Подготовка обновления заняла слишком много времени. Повторите попытку.");
            }
            await Task.Delay(100, ct);
        }
        // Only approve replacement on the UI thread, immediately before intentional restart.
        ct.ThrowIfCancellationRequested();
        proceed.Set();
    }

    internal static void CleanPackage(string ticket)
    {
        if (!Guid.TryParseExact(ticket, "N", out _)) return;
        try
        {
            string folder = Path.Combine(UpdateRoot, ticket);
            if (!UpgradeCleanup.Folder(Path.GetDirectoryName(UpdateRoot)!) ||
                !UpgradeCleanup.Folder(UpdateRoot) || !UpgradeCleanup.Folder(folder)) return;
            foreach (string file in new[] { Helper, Installer, Installer + ".part", "update.zip", "update.zip.part", "error.txt" })
                File.Delete(Path.Combine(folder, file));
            Directory.Delete(folder, false);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static async Task CleanAfterRestartAsync(string ticket, int pid)
    {
        try
        {
            using var worker = Process.GetProcessById(pid);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await worker.WaitForExitAsync(timeout.Token);
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (OperationCanceledException) { return; }
        catch (System.ComponentModel.Win32Exception) { return; }
        CleanPackage(ticket);
    }
}
