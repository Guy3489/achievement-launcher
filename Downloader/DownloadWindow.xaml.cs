using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace LauncherDownload;

public partial class DownloadWindow : Window
{
    private Asset asset;
    private CancellationTokenSource operation;
    private bool closing;
    private string verifiedFile;
    private string folder;
    private string version;

    public DownloadWindow() => InitializeComponent();

    private async void StartCheck(object sender, RoutedEventArgs e) => await RunAsync();
    private async void PrimaryClick(object sender, RoutedEventArgs e) => await RunAsync();

    private static string Size(long bytes) => $"{bytes / 1048576d:0.0} МБ";

    private async Task RunAsync()
    {
        if (operation != null) return;
        operation = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var ct = operation.Token;
        Primary.IsEnabled = false;
        Secondary.Content = "Отмена";
        Bar.IsIndeterminate = true;
        Percent.Text = "";
        try
        {
            if (asset == null)
            {
                Heading.Text = "Проверяем версию…";
                Detail.Text = "Получаем сведения о релизе с GitHub.";
                var release = await Downloads.LatestAsync(ct);
                ct.ThrowIfCancellationRequested();
                asset = Downloads.SelectInstaller(release);
                version = release.Tag;
                Heading.Text = "Доступна версия " + version;
                Percent.Text = Size(asset.Size);
                Detail.Text = "После проверки SHA-256 лаунчер установится для текущего пользователя и запустится автоматически.";
                Primary.Content = "Скачать и установить";
                Bar.Value = 0;
                return;
            }

            if (verifiedFile == null)
            {
                Bar.Value = 0;
                Bar.IsIndeterminate = false;
                Heading.Text = "Загружаем " + version;
                Detail.Text = "Подключаемся к GitHub…";
                folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "AL-" + Guid.NewGuid().ToString("N"))).FullName;
                string target = Path.Combine(folder, Downloads.FileName);
                var timer = Stopwatch.StartNew();
                var progress = new Progress<long>(bytes =>
                {
                    if (ct.IsCancellationRequested || operation?.Token != ct || verifiedFile != null) return;
                    Bar.Value = 100d * bytes / asset.Size;
                    Percent.Text = $"{(int)Bar.Value}%";
                    Detail.Text = $"{Size(bytes)} из {Size(asset.Size)}    •    {Size((long)(bytes / Math.Max(0.1, timer.Elapsed.TotalSeconds)))}/с";
                    if (bytes == asset.Size) Heading.Text = "Проверяем SHA-256…";
                });
                await Downloads.DownloadAsync(asset, target + ".part", progress, ct);
                ct.ThrowIfCancellationRequested();
                File.Move(target + ".part", target);
                verifiedFile = target;
                Bar.Value = 100;
                Percent.Text = "100%";
                Detail.Text = $"Версия {version}   •   {Size(asset.Size)}   •   SHA-256 совпадает";
            }

            Heading.Text = "Запускаем установщик…";
            using (var file = File.Open(verifiedFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await Task.Run(() => Downloads.Verify(file, asset), ct);
                ct.ThrowIfCancellationRequested();
                using var process = Process.Start(new ProcessStartInfo(verifiedFile)
                {
                    UseShellExecute = true, WorkingDirectory = folder,
                    Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /NORESTARTAPPLICATIONS /ALSTART=1"
                })
                    ?? throw new InvalidOperationException("Не удалось запустить установщик.");
                Heading.Text = "Установка";
                Detail.Text = "Файлы обновляются автоматически. Лаунчер откроется сам.";
                Secondary.IsEnabled = false;
                await Task.Run(() => process.WaitForExit());
                if (process.ExitCode != 0) throw new InvalidOperationException("Установка не завершена. Закройте лаунчер и повторите попытку.");
            }
            closing = true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Heading.Text = "Установка отменена";
            Detail.Text = "Установщик проверен. Можно повторить запуск.";
        }
        catch (Exception ex)
        {
            Cleanup();
            asset = null;
            Bar.Value = 0;
            Percent.Text = "";
            Heading.Text = ct.IsCancellationRequested ? "Загрузка прервана" : "Не удалось продолжить";
            Detail.Text = ex is InvalidDataException || ex is InvalidOperationException ? ex.Message :
                ex is IOException || ex is UnauthorizedAccessException ? "Проверьте свободное место и доступ к временной папке." :
                "Проверьте подключение к GitHub и повторите попытку.";
            Primary.Content = "Повторить";
        }
        finally
        {
            operation.Dispose();
            operation = null;
            Bar.IsIndeterminate = false;
            Primary.IsEnabled = Secondary.IsEnabled = true;
            Secondary.Content = "Закрыть";
            if (closing) Close();
        }
    }

    private void Cleanup()
    {
        if (folder == null) return;
        try
        {
            string target = Path.Combine(folder, Downloads.FileName);
            File.Delete(target + ".part");
            File.Delete(target);
            Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        verifiedFile = folder = null;
    }

    private void SecondaryClick(object sender, RoutedEventArgs e)
    {
        if (operation == null) Close();
        else operation.Cancel();
    }

    private void WindowClosing(object sender, CancelEventArgs e)
    {
        if (operation == null) { Cleanup(); return; }
        e.Cancel = true;
        closing = true;
        operation.Cancel();
    }
}
