namespace AchievementLauncher;

internal enum Shelf { All, Installed, Demos, Other }

internal static class LibrarySections
{
    internal static bool Includes(object item, Shelf section) => section switch
    {
        Shelf.Installed => item is SteamGame { IsInstalled: true, IsDemo: false },
        Shelf.Demos => item is SteamGame { IsDemo: true },
        Shelf.Other => item is SteamGame { IsFromOtherAccount: true, IsDemo: false } or GamePlan { AppId: 0 },
        _ => item is SteamGame or GamePlan { AppId: 0 }
    };

    private static string Title(object row) => row is SteamGame game ? game.Name : ((GamePlan)row).Name;

    internal static List<object> Build(IEnumerable<SteamGame> games, IEnumerable<GamePlan> plans,
        Shelf section, string search, bool descending)
    {
        string query = search.Trim();
        var rows = games.Cast<object>().Concat(plans.Where(p => p.AppId == 0))
            .Where(item => Includes(item, section) &&
                (query.Length == 0 || Title(item).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 item is SteamGame game && game.AppId.ToString().Contains(query) ||
                 item is GamePlan plan && plan.Platform.Contains(query, StringComparison.OrdinalIgnoreCase)));
        return (descending
            ? rows.OrderByDescending(Title, StringComparer.CurrentCultureIgnoreCase)
            : rows.OrderBy(Title, StringComparer.CurrentCultureIgnoreCase)).ToList();
    }
}
