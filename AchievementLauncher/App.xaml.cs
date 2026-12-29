using System.Windows;

namespace AchievementLauncher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--steam-session", var pipe, var game])
        {
            int code = 1;
            if (Guid.TryParseExact(pipe, "N", out _) && uint.TryParse(game, out uint id) && id != 0)
                code = Task.Run(() => SteamSession.Serve(pipe, id)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }
        if (e.Args is ["--after-update", var ticket, var pid] && int.TryParse(pid, out int workerId))
            _ = Services.GitHubUpdateService.CleanAfterRestartAsync(ticket, workerId);
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
