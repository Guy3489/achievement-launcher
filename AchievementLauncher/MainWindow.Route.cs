using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AchievementLauncher;

internal sealed class PlanGoal
{
    public string Title { get; set; } = "";
    public string? AchievementId { get; set; }
    public bool Done { get; set; }
}

internal sealed class GamePlan
{
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "Steam";
    public uint AppId { get; set; }
    public List<PlanGoal> Goals { get; set; } = [];

    public bool Add(string title, string? id = null)
    {
        title = title.Trim();
        if (title.Length == 0 || Goals.Any(g => id != null ? g.AchievementId == id :
            g.Title.Equals(title, StringComparison.OrdinalIgnoreCase))) return false;
        Goals.Add(new PlanGoal { Title = title, AchievementId = id });
        return true;
    }

    public int Suggest(IEnumerable<AchievementItem> achievements)
    {
        var pool = achievements.Where(a => !a.IsUnlocked && !a.IsHidden && !a.IsDlcAchievement &&
                !string.IsNullOrWhiteSpace(a.Id) && !string.IsNullOrWhiteSpace(a.Name) &&
                !Goals.Any(g => g.AchievementId == a.Id))
            .DistinctBy(a => a.Id).OrderByDescending(a => a.RarityPercent).ToList();
        var picks = pool.Where(a => a.IsPinned).Take(3).ToList();
        pool.RemoveAll(a => a.IsPinned);
        if (pool.Any(a => a.RarityPercent.HasValue))
            pool = pool.OrderByDescending(a => a.RarityPercent ?? 50).ToList();
        while (picks.Count < 3 && pool.Count > 0)
        {
            int index = picks.Count switch { 0 => 0, 1 => (pool.Count - 1) / 2, _ => pool.Count - 1 };
            picks.Add(pool[index]);
            pool.RemoveAt(index);
        }
        foreach (var a in picks) Add(a.Name, a.Id);
        return picks.Count;
    }
}

public partial class MainWindow
{
    private static string PlansPath => Path.Combine(AppDataDir, "routes.dat");
    private List<GamePlan>? _plans;
    private GamePlan? ActivePlan => (RouteGames.SelectedItem as ComboBoxItem)?.Tag as GamePlan;

    private bool ReadPlans()
    {
        if (_plans != null) return true;
        try
        {
            _plans = File.Exists(PlansPath) ? PrivacyStorageService.LoadProtectedJson<List<GamePlan>>(PlansPath) : [];
            if (_plans != null) return true;
        }
        catch (Exception ex) { LogCrash(ex); }
        ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Routes could not be read. The original file is untouched.") : "Не удалось прочитать маршруты. Файл сохранён без изменений."), true);
        return false;
    }

    private GamePlan? SteamPlan()
    {
        if (_currentGame == null) return null;
        var plan = _plans!.FirstOrDefault(p => p.AppId == _currentGame.AppId);
        if (plan == null)
        {
            plan = new GamePlan { AppId = _currentGame.AppId };
            _plans!.Add(plan);
        }
        plan.Name = _currentGame.Name;
        return plan;
    }

    private bool SavePlans()
    {
        try
        {
            PrivacyStorageService.SaveProtectedJson(PlansPath, _plans!.Where(p => p.AppId == 0 || p.Goals.Count != 0).ToList());
            return true;
        }
        catch (Exception ex)
        {
            LogCrash(ex);
            ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Route updated in memory only. Could not save file.") : "Маршрут изменён только в памяти. Не удалось записать файл."), true);
            return false;
        }
    }

    private void LibraryPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: GamePlan plan } || !ReadPlans()) return;
        NewGame.Clear();
        SelectPlan(plan);
        RouteOverlay.Visibility = Visibility.Visible;
        NewGoal.Focus();
    }

    private void OpenRoute_Click(object sender, RoutedEventArgs e)
    {
        if (!ReadPlans()) return;
        var selected = SteamPlan() ?? ActivePlan ?? _plans!.FirstOrDefault();
        NewGame.Clear();
        SelectPlan(selected);
        RouteOverlay.Visibility = Visibility.Visible;
        if (selected == null) NewGame.Focus(); else NewGoal.Focus();
    }

    private void SelectPlan(GamePlan? plan)
    {
        RouteGames.Items.Clear();
        foreach (var p in _plans!.Where(p => p == plan || p.AppId == 0 || p.Goals.Count > 0))
        {
            var item = new ComboBoxItem { Content = $"{p.Name}   ·   {p.Platform}", Tag = p };
            RouteGames.Items.Add(item);
            if (plan == p) RouteGames.SelectedItem = item;
        }
        RenderPlan();
    }

    private void RenderPlan()
    {
        var p = ActivePlan;
        GoalTools.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
        RouteGoals.ItemsSource = p?.Goals.ToArray();
        RouteHint.Text = p == null ? (UiLanguage.UseCatalog ? UiLanguage.Text("Choose a Steam game or add one by name.") : "Выберите игру в Steam или добавьте её по названию.") :
            (UiLanguage.UseCatalog ? UiLanguage.Text("Enter a goal or click + beside an achievement.") : "Укажите свою цель или нажмите «+» у достижения в списке.");
        if (p == null) return;
        bool current = p.AppId == _currentGame?.AppId;
        SuggestGoals.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
        int n = p.Goals.Count(g => g.Done);
        GoalProgress.Maximum = Math.Max(1, p.Goals.Count);
        GoalProgress.Value = n;
        RouteProgress.Text = (UiLanguage.UseCatalog ? UiLanguage.Format($"Completed   {n} / {p.Goals.Count}") : $"Выполнено   {n} / {p.Goals.Count}");
        if (p.Goals.Count > 0) RouteHint.Text = p.Goals.FirstOrDefault(g => !g.Done) is { } next ?
            (UiLanguage.UseCatalog ? UiLanguage.Format($"Next: {next.Title}") : $"Дальше — {next.Title}") : (UiLanguage.UseCatalog ? UiLanguage.Text("All goals complete!") : "Все цели выполнены!");
    }

    private void CloseRoute_Click(object sender, RoutedEventArgs e) => RouteOverlay.Visibility = Visibility.Collapsed;
    private void RouteGames_Changed(object sender, SelectionChangedEventArgs e)
    {
        NewGoal.Clear();
        RenderPlan();
    }

    private void AddGame_Click(object sender, RoutedEventArgs e)
    {
        string name = NewGame.Text.Trim();
        if (name.Length == 0) { NewGame.Focus(); RouteHint.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Enter a game name.") : "Введите название игры."); return; }
        string platform = (string)((ComboBoxItem)PlatformBox.SelectedItem).Content;
        var plan = _plans!.FirstOrDefault(p => p.Platform == platform && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (plan == null)
        {
            plan = new GamePlan { Name = name, Platform = platform };
            _plans!.Add(plan);
            SavePlans();
            ApplyGamesFilter();
        }
        SelectPlan(plan);
        NewGame.Clear();
        NewGoal.Focus();
    }

    private void RouteInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (sender == NewGoal) AddGoal_Click(sender, e);
        else AddGame_Click(sender, e);
    }

    private void AddGoal_Click(object sender, RoutedEventArgs e)
    {
        if (ActivePlan == null) return;
        if (!ActivePlan.Add(NewGoal.Text)) { RouteHint.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Enter a new, unique goal.") : "Введите новую цель без повторов."); return; }
        NewGoal.Clear();
        SavePlans();
        RenderPlan();
        NewGoal.Focus();
    }

    private void AddAchievementGoal_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { DataContext: AchievementItem item } || !ReadPlans() || SteamPlan() is not { } p) return;
        if (!p.Add(item.Name, item.Id)) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("This goal is already on your route.") : "Цель уже есть в маршруте."));
        else if (SavePlans()) ShowToast((UiLanguage.UseCatalog ? UiLanguage.Text("Goal added to My route.") : "Цель добавлена в «Мой маршрут»."));
    }

    private void SuggestGoals_Click(object sender, RoutedEventArgs e)
    {
        if (ActivePlan is not { } p || p.AppId != _currentGame?.AppId) return;
        if (!IsSteamConnectedToCurrentGame()) { RouteHint.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("Connect to suggest locked achievements.") : "Для подбора закрытых достижений подключитесь к игре."); return; }
        if (p.Suggest(_achievements) == 0) { RouteHint.Text = (UiLanguage.UseCatalog ? UiLanguage.Text("No new visible non-DLC goals.") : "Нет новых открытых для просмотра целей без DLC."); return; }
        SavePlans();
        RenderPlan();
    }

    private void ToggleGoal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: PlanGoal goal } check) return;
        goal.Done = check.IsChecked == true;
        SavePlans();
        RenderPlan();
    }

    private void RemoveGoal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlanGoal goal }) return;
        ActivePlan?.Goals.Remove(goal);
        SavePlans();
        RenderPlan();
    }

}
