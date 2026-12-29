using AchievementLauncher.Services;
using System.Diagnostics;
using System.IO;

namespace AchievementLauncher;

internal static class ApplicationRemoval
{
    internal static async Task PrepareAsync(CancellationToken ct)
    {
        string root = AppContext.BaseDirectory;
        string tool = Path.Combine(root, GitHubUpdateService.Helper);
        if (!File.Exists(tool) || !string.Equals(Environment.ProcessPath, Path.Combine(root, "AchievementLauncher.exe"),
            StringComparison.OrdinalIgnoreCase)) throw new IOException("Запустите установленную версию или полную сборку из ZIP.");
        string ticket = Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\AL-Remove-" + ticket);
        using var proceed = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\AL-Confirm-" + ticket);
        if (GitHubUpdateService.IsPortable(root))
        {
            // Run outside the ZIP directory so the original helper can also be removed.
            string temp = Path.Combine(Path.GetTempPath(), "AL-" + ticket + ".tmp.exe");
            File.Copy(tool, temp, false);
            tool = temp;
        }
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add("remove");
        start.ArgumentList.Add(ticket);
        using var worker = Process.Start(start) ?? throw new IOException("Не удалось запустить помощник.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!ready.WaitOne(0))
        {
            if (worker.HasExited) throw new IOException("Проверьте файлы лаунчера.");
            await Task.Delay(100, limit.Token);
        }
        ct.ThrowIfCancellationRequested();
        proceed.Set();
    }
}
