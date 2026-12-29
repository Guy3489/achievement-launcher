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
        AchSearchPlaceholder.Text = GoogleGuides ? "Название достижения или вопрос" : "Найти достижение";
        GuideHelp.Text = _settings.GuideSource switch
        {
            "steam" => "Только руководства сообщества Steam. Поиск видео и Google отключён.",
            "google" => "Кнопка «Гайд» открывает Google в браузере. Можно ввести вопрос в поиске достижений и нажать Enter даже без запуска игры.",
            _ => "Руководство Steam и до трёх видео YouTube. Поиск в Google доступен по кнопке."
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
            ShowToast("Выберите игру или введите вопрос в поиск достижений.", true);
            AchSearchBox.Focus();
            return;
        }
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowToast("Не удалось открыть Google. Проверьте браузер по умолчанию.", true);
        }
    }
}
