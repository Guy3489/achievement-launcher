using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AchievementLauncher;

public partial class MainWindow
{
    private bool GoogleGuides => _settings.GuideSource == "google";

    private void GuideSource_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || GuideSourceBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        _settings.GuideSource = value;
        SyncGuideSource();
        SaveSettings();
    }

    private void SyncGuideSource()
    {
        GoogleGuideSearch.Visibility = GoogleGuides ? Visibility.Visible : Visibility.Collapsed;
        AchSearchPlaceholder.Text = GoogleGuides ? (UiLanguage.UseCatalog ? UiLanguage.Text("Achievement or question") : "Название достижения или вопрос") : (UiLanguage.UseCatalog ? UiLanguage.Text("Find an achievement") : "Найти достижение");
        GuideHelp.Text = _settings.GuideSource switch
        {
            "steam" => (UiLanguage.UseCatalog ? UiLanguage.Text("Steam Community guides only. Google and video searches are off.") : "Только руководства сообщества Steam. Поиск видео и Google отключён."),
            "google" => (UiLanguage.UseCatalog ? UiLanguage.Text("Guide opens Google in your browser. Type a question in the achievement search and press Enter, even without starting the game.") : "Кнопка «Гайд» открывает Google в браузере. Можно ввести вопрос в поиске достижений и нажать Enter даже без запуска игры."),
            _ => (UiLanguage.UseCatalog ? UiLanguage.Text("Steam guides and up to three YouTube videos. Google is available on request.") : "Руководство Steam и до трёх видео YouTube. Поиск в Google доступен по кнопке.")
        };
        if (AchievementDetailOverlay.Visibility == Visibility.Visible && _selectedDetailAchievement is { } item)
            OpenAchievementDetails(item);
    }

    private void OpenGuide(AchievementItem item)
    {
        if (!GoogleGuides) { OpenAchievementDetails(item); return; }
        SearchGoogle(_currentGame?.Name, string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name);
    }

    private void GoogleGuideSearch_Click(object sender, RoutedEventArgs e) =>
        SearchGoogle(_currentGame?.Name, AchSearchBox.Text);

    private void GoogleGuideSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (!GoogleGuides || e.Key != Key.Enter) return;
        e.Handled = true;
        if (!e.IsRepeat) SearchGoogle(_currentGame?.Name, AchSearchBox.Text);
    }

    private void RouteGuide_Click(object sender, RoutedEventArgs e)
    {
        if (GoogleGuides && ActivePlan is { } plan && sender is Button { DataContext: PlanGoal goal })
            SearchGoogle(plan.Name, goal.Title);
    }

    private void SearchGoogle(string? game, string? goal)
    {
        var url = AchievementGuides.GoogleUrl(game, goal);
        if (url == null)
        {
            ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Choose a game or enter a question in the achievement search.") : "Выберите игру или введите вопрос в поиск достижений."), true);
            AchSearchBox.Focus();
            return;
        }
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Could not open Google. Check your default browser.") : "Не удалось открыть Google. Проверьте браузер по умолчанию."), true);
        }
    }
}
