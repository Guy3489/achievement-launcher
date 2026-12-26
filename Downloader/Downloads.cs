#nullable disable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LauncherDownload;

[DataContract]
internal sealed class Release
{
    [DataMember(Name = "tag_name")] public string Tag { get; set; }
    [DataMember(Name = "assets")] public Asset[] Assets { get; set; }
}

[DataContract]
internal sealed class Asset
{
    [DataMember(Name = "name")] public string Name { get; set; }
    [DataMember(Name = "size")] public long Size { get; set; }
    [DataMember(Name = "digest")] public string Digest { get; set; }
    [DataMember(Name = "browser_download_url")] public string Url { get; set; }
}

internal static class Downloads
{
    private const string Repo = "Guy3489/achievement-launcher";
    internal const string FileName = "AchievementLauncher-Setup-win-x64.exe";
    private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

    static Downloads() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("AchievementLauncher-Download/1.0");

    internal static async Task<Release> LatestAsync(CancellationToken ct)
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync();
        return ReadRelease(stream);
    }

    internal static Release ReadRelease(Stream stream) =>
        (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);

    internal static Asset SelectInstaller(Release release)
    {
        if (!Version.TryParse(release?.Tag?.TrimStart('v','V'), out _))
            throw new InvalidDataException("Неверная версия релиза.");
        string url = $"https://github.com/{Repo}/releases/download/{release.Tag}/{FileName}";
        var asset = release.Assets?.FirstOrDefault(a => a.Name == FileName && a.Url == url);
        if (asset == null || asset.Size <= 0 || asset.Size > 512L * 1024 * 1024 ||
            asset.Digest?.Length != 71 || !asset.Digest.StartsWith("sha256:") || !asset.Digest.Skip(7).All(Uri.IsHexDigit))
            throw new InvalidDataException("В релизе нет установщика Windows x64 с контрольной суммой.");
        return asset;
    }

    internal static void Verify(Stream file, Asset asset)
    {
        using var sha = SHA256.Create();
        if (file.Length != asset.Size || !string.Equals(
            BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""), asset.Digest.Substring(7),
            StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Файл повреждён или загружен не полностью. Повторите загрузку.");
    }

    internal static async Task DownloadAsync(Asset asset, string path, IProgress<long> progress, CancellationToken ct)
    {
        using var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await CopyAsync(input, asset, path, progress, ct).ConfigureAwait(false);
    }

    internal static async Task CopyAsync(Stream input, Asset asset, string path, IProgress<long> progress, CancellationToken ct)
    {
        using var stop = ct.Register(() => input.Dispose());
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true);
        byte[] buffer = new byte[81920];
        long total = 0;
        var clock = Stopwatch.StartNew();
        int n;
        while ((n = await input.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
        {
            total += n;
            if (total > asset.Size) throw new InvalidDataException("Размер файла превышает ожидаемый.");
            await output.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
            if (clock.ElapsedMilliseconds >= 100 || total == asset.Size)
            {
                progress.Report(total);
                clock.Restart();
            }
        }
        ct.ThrowIfCancellationRequested();
        output.Position = 0;
        Verify(output, asset);
    }
}
