using System.Windows;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;

namespace AchievementLauncher;

internal static class UiLanguage
{
    internal static string Code { get; private set; } = "ru";
    internal static bool UseCatalog => Code != "ru";
    private static IReadOnlyDictionary<string,string> _labels = new Dictionary<string,string>();

    private static readonly (string Key, string Russian, string English)[] Strings =
    [
        ("UiAchievementLauncherOnGitHubGuy3489", "Achievement Launcher на GitHub • Guy3489", "Achievement Launcher on GitHub • Guy3489"),
        ("UiCheckLibrary", "Сверить библиотеку со Steam", "Check library with Steam"),
        ("UiStartSteam", "Запустить Steam", "Start Steam"),
        ("UiSearchLanguages", "Найти язык", "Search languages"),
        ("UiNoLanguages", "Такого языка нет в списке", "No matching languages"),
        ("UiSearchGames", "Поиск игр", "Search games"),
        ("UiGameOrAppID", "Игра или AppID", "Game or AppID"),
        ("UiClearSearch", "Очистить поиск", "Clear search"),
        ("UiShowAllGamesAndClearSearch", "Показать все игры и очистить поиск", "Show all games and clear search"),
        ("UiAllGames", "Все игры", "All games"),
        ("UiAll", "Все", "All"),
        ("UiSortedAToZClickToReverse", "Сортировка от А до Я. Нажмите для обратного порядка.", "Sorted A to Z. Click to reverse."),
        ("UiSortAToZ", "Сортировка от А до Я", "Sort A to Z"),
        ("UiInstalled", "Установленные", "Installed"),
        ("UiInstalledSteamGamesExcludingDemos", "Установленные игры Steam без демоверсий", "Installed Steam games, excluding demos"),
        ("UiDemos", "Демо", "Demos"),
        ("UiGameDemos", "Демоверсии игр", "Game demos"),
        ("UiOther", "Сторонние", "Other"),
        ("UiOtherSteamAccountsAndGamesAddedToMyRout", "Другие аккаунты Steam и игры, добавленные в «Мой маршрут»", "Other Steam accounts and games added to My route"),
        ("UiGoToRunningGame", "Перейти к запущенной игре", "Go to running game"),
        ("UiFindingSteamGames", "Поиск игр Steam…", "Finding Steam games…"),
        ("UiGoalsForSteamAndOtherGames", "Цели для Steam и других игр", "Goals for Steam and other games"),
        ("UiMyRoute", "Мой маршрут", "My route"),
        ("UiSettingsCtrl", "Настройки (Ctrl+,)", "Settings (Ctrl+,)"),
        ("UiSettings", "Настройки", "Settings"),
        ("UiOpenGoalsInMyRoute", "Открыть цели в «Мой маршрут»", "Open goals in My route"),
        ("UiDetailsAndDiscussions", "Характеристики и обсуждения", "Details and discussions"),
        ("UiNoGamesHereYet", "Здесь пока нет игр", "No games here yet"),
        ("UiShowAllGames", "Показать все игры", "Show all games"),
        ("UiOpenGameDetails", "Открыть карточку игры", "Open game details"),
        ("UiGames", "← Игры", "← Games"),
        ("UiSelectAGame", "Выберите игру", "Select a game"),
        ("UiOpenMyRouteForGamesOutsideSteam", "Для игр вне Steam откройте «Мой маршрут»", "Open My route for games outside Steam"),
        ("UiSelectAGameFromYourLibraryToSeeAchievem", "Выберите игру в библиотеке, чтобы посмотреть достижения.", "Select a game from your library to see achievements."),
        ("UiConnect", "Подключиться", "Connect"),
        ("UiLoadProgressAndManageSteamAchievements", "Загрузить прогресс и открыть управление достижениями Steam", "Load progress and manage Steam achievements"),
        ("UiLaunchGame", "Запустить игру", "Launch game"),
        ("UiLaunchTheSelectedGameInSteam", "Запустить выбранную игру в Steam", "Launch the selected game in Steam"),
        ("UiMore", "Ещё ▾", "More ▾"),
        ("UiOpenInSteamLibrary", "Открыть в библиотеке Steam", "Open in Steam library"),
        ("UiGoToTheGameInYourSteamLibrary", "Перейти к карточке игры в вашей библиотеке клиента Steam", "Go to the game in your Steam library"),
        ("UiStorePage", "Страница в магазине", "Store page"),
        ("UiOpenTheGameInTheSteamStore", "Открыть страницу игры в магазине Steam", "Open the game in the Steam store"),
        ("UiGuide", "Гайд", "Guide"),
        ("UiUnpin", "Открепить", "Unpin"),
        ("UiAchievements", "Достижения", "Achievements"),
        ("UiGameInfo", "Об игре", "Game info"),
        ("UiTrailer", "Трейлер", "Trailer"),
        ("UiOfficialTrailer", "Официальный трейлер", "Official trailer"),
        ("UiRarity", "Редкость", "Rarity"),
        ("UiShowGlobalSteamStatistics", "Показать глобальную статистику Steam", "Show global Steam statistics"),
        ("UiRetry", "Повторить", "Retry"),
        ("UiReloadTrailer", "Заново загрузить трейлер", "Reload trailer"),
        ("UiTrailerSourceForThisGame", "Источник трейлера для этой игры", "Trailer source for this game"),
        ("UiAuto", "Авто", "Auto"),
        ("UiVKVideo", "VK Видео", "VK Video"),
        ("UiSelect", "Выбор ▾", "Select ▾"),
        ("UiSelectVisible", "Выбрать видимые", "Select visible"),
        ("UiSelectAllAchievementsCurrentlyDisplayed", "Выделить все достижения, которые сейчас отображаются в списке", "Select all achievements currently displayed"),
        ("UiDeselectAll", "Снять выбор", "Deselect all"),
        ("UiClearTheAchievementSelection", "Снять выделение со всех строк достижений", "Clear the achievement selection"),
        ("UiUnlockSelected", "Открыть выбранные", "Unlock selected"),
        ("UiMarkOnlySelectedAchievementsAsUnlocked", "Отметить как открытые только выделенные достижения", "Mark only selected achievements as unlocked"),
        ("UiFilterAndSort", "Фильтр и порядок", "Filter and sort"),
        ("UiAllAchievements", "Все достижения", "All achievements"),
        ("UiUnlocked", "Открытые", "Unlocked"),
        ("UiLocked", "Закрытые", "Locked"),
        ("UiAlphabetical", "По алфавиту", "Alphabetical"),
        ("UiRarestFirst", "Сначала редкие", "Rarest first"),
        ("UiMostCommonFirst", "Сначала частые", "Most common first"),
        ("UiNewestFirst", "Сначала новые", "Newest first"),
        ("UiGoogle", "В Google", "Google"),
        ("UiSearchGoogleForAGuideUsingTheGameAndYou", "Найти гайд по игре и введённому запросу в Google (Enter)", "Search Google for a guide using the game and your query (Enter)"),
        ("UiSearchAchievements", "Поиск достижений", "Search achievements"),
        ("UiFindAnAchievement", "Найти достижение", "Find an achievement"),
        ("UiConnectToLoadYourProgress", "Подключитесь к игре, чтобы загрузить прогресс.", "Connect to load your progress."),
        ("UiAccessIsCheckedAfterConnectingToSteam", "Статус доступа уточняется после подключения к Steam.", "Access is checked after connecting to Steam."),
        ("UiShowDetailsGuidesAndVideos", "Открыть подробности, гайды и видео", "Show details, guides and videos"),
        ("UiHowToUnlockThisAchievement", "Как получить это достижение", "How to unlock this achievement"),
        ("UiAddToMyRoute", "Добавить в мой маршрут", "Add to my route"),
        ("UiPinOrUnpinAtTheTop", "Закрепить / открепить сверху", "Pin or unpin at the top"),
        ("UiSelectAGameInTheLibrary", "Выберите игру в библиотеке", "Select a game in the library"),
        ("UiNextGoal", "Следующая цель", "Next goal"),
        ("UiDismissTip", "Скрыть подсказку", "Dismiss tip"),
        ("UiStore", "Магазин ↗", "Store ↗"),
        ("UiSpecs", "Характеристики", "Specs"),
        ("UiDiscussions", "Обсуждения", "Discussions"),
        ("UiGoalGuide", "Гайд по цели", "Goal guide"),
        ("UiPasteAYouTubeTrailerLink", "Вставьте ссылку на трейлер YouTube", "Paste a YouTube trailer link"),
        ("UiWatch", "Смотреть", "Watch"),
        ("UiYouTubeVideoLink", "Ссылка на ролик YouTube", "YouTube video link"),
        ("UiResetAll", "Сбросить все", "Reset all"),
        ("UiSaveToSteam", "Сохранить в Steam", "Save to Steam"),
        ("UiUnlockAll", "Открыть все", "Unlock all"),
        ("UiToggleGameList", "Свернуть / развернуть список игр", "Toggle game list"),
        ("UiClose", "Закрыть", "Close"),
        ("UiCheckOffGoalsManuallyOnThisPCSteamProgr", "Цели отмечаются вручную и сохраняются на этом ПК. Прогресс Steam не меняется.", "Check off goals manually on this PC. Steam progress is unaffected."),
        ("UiWatchAYouTubeVideoHere", "Смотреть ролик YouTube здесь", "Watch a YouTube video here"),
        ("UiGameForThisRoute", "Игра для маршрута", "Game for this route"),
        ("UiAddAGameFromAnotherLibrary", "Добавить игру из другой библиотеки", "Add a game from another library"),
        ("UiAddGame", "Добавить игру", "Add game"),
        ("UiPlatform", "Платформа", "Platform"),
        ("UiOtherAlt", "Другая", "Other"),
        ("UiGameName", "Название игры", "Game name"),
        ("UiSuggest3", "Подобрать 3", "Suggest 3"),
        ("UiLockedAchievementsAtDifferentRarityLeve", "Закрытые достижения разной редкости. Закреплённые в приоритете.", "Locked achievements at different rarity levels. Pinned goals come first."),
        ("UiAddGoal", "Добавить цель", "Add goal"),
        ("UiForExampleFinishAChapterWithoutTakingDa", "Например, пройти главу без урона", "For example, finish a chapter without taking damage"),
        ("UiNewGoal", "Новая цель", "New goal"),
        ("UiRemoveGoal", "Убрать цель", "Remove goal"),
        ("UiSearchGoogleForThisGoal", "Найти в Google инструкцию по этой цели", "Search Google for this goal"),
        ("UiBackToRoute", "Вернуться к маршруту", "Back to route"),
        ("UiChangesAreSavedAutomaticallyChooseASect", "Все изменения сохраняются сразу. Для быстрого перехода выберите раздел.", "Changes are saved automatically. Choose a section to jump to it."),
        ("UiCloseSettings", "Закрыть настройки", "Close settings"),
        ("UiAppearance", "Оформление", "Appearance"),
        ("UiLibrary", "Библиотека", "Library"),
        ("UiSystem", "Система", "System"),
        ("UiAppearanceAndEffects", "Оформление и эффекты", "Appearance and effects"),
        ("UiTheme", "Тема оформления", "Theme"),
        ("UiSeasonalThemeSelectedAutomatically", "По сезону: автоопределение", "Seasonal theme selected automatically"),
        ("UiDark", "Тёмная", "Dark"),
        ("UiLight", "Светлая", "Light"),
        ("UiSeasonalAuto", "По сезону (авто)", "Seasonal (auto)"),
        ("UiSpring", "Весна", "Spring"),
        ("UiSummer", "Лето", "Summer"),
        ("UiAutumn", "Осень", "Autumn"),
        ("UiWinter", "Зима", "Winter"),
        ("UiReduceMotion", "Меньше движения", "Reduce motion"),
        ("UiSimplifyTheIntroAndDisableSidebarAnimat", "Упростить заставку, отключить движение панели и сезонные эффекты", "Simplify the intro and disable sidebar animations and seasonal effects"),
        ("UiAnimateTheALLogo", "Анимация логотипа AL", "Animate the AL logo"),
        ("UiPreview", "Показать", "Preview"),
        ("UiShowTheALLogoWhenTheLauncherStarts", "Показывать AL при каждом запуске лаунчера.", "Show the AL logo when the launcher starts."),
        ("UiAllowMaximize", "Разрешить полный экран", "Allow maximize"),
        ("UiDoubleClickTheTitleBarToMaximize", "Открывать окно на весь экран двойным щелчком по заголовку", "Double-click the title bar to maximize"),
        ("UiLibraryAndAchievements", "Библиотека и достижения", "Library and achievements"),
        ("UiResumeLastGame", "Продолжить с последней игры", "Resume last game"),
        ("UiReopenTheLastGameOnStartup", "При запуске лаунчера открыть карточку последней игры", "Reopen the last game on startup"),
        ("UiToggleSidebarWithTab", "Боковая панель по Tab", "Toggle sidebar with Tab"),
        ("UiPressTabToShowOrHideYourGameList", "Открывать и скрывать список игр клавишей Tab", "Press Tab to show or hide your game list"),
        ("UiCompactList", "Компактный список", "Compact list"),
        ("UiReduceSpacingBetweenGames", "Уменьшить отступы между играми", "Reduce spacing between games"),
        ("UiShowSteamAppID", "Показывать номер игры в Steam", "Show Steam AppID"),
        ("UiShowTheGameIDBelowTheTitle", "Номер появится под названием игры в библиотеке", "Show the game ID below the title"),
        ("UiAchievementDescriptions", "Описания достижений", "Achievement descriptions"),
        ("UiShowRequirementsInTheList", "Показывать условия получения прямо в списке", "Show requirements in the list"),
        ("UiPinnedAchievementsFirst", "Закреплённые достижения сверху", "Pinned achievements first"),
        ("UiMovePinnedAchievementsToTheTop", "Поднимать отмеченные достижения наверх", "Move pinned achievements to the top"),
        ("UiSteamGuidesAndTrailers", "Steam, гайды и трейлеры", "Steam, guides and trailers"),
        ("UiGuideSource", "Где искать гайды", "Guide source"),
        ("UiSteamVideos", "Steam + видео", "Steam + videos"),
        ("UiSteamOnly", "Только Steam", "Steam only"),
        ("UiTrailerSource", "Источник трейлера", "Trailer source"),
        ("UiAutoTriesSteamYouTubeRUTUBEVKVideoAndDa", "«Авто» проверяет по очереди Steam, YouTube, RUTUBE, VK Видео и Dailymotion.", "Auto tries Steam, YouTube, RUTUBE, VK Video and Dailymotion in order."),
        ("UiTrackRunningGames", "Следить за запущенной игрой", "Track running games"),
        ("UiShowYourNextGoalInTheAchievementsListWh", "Когда вы играете, показывать следующую цель в списке достижений", "Show your next goal in the achievements list while playing"),
        ("UiConfirmBeforeResetting", "Спрашивать перед сбросом достижений", "Confirm before resetting"),
        ("UiPreventAccidentalResetsOfAllAchievement", "Защищает от случайного сброса всех достижений игры", "Prevent accidental resets of all achievements"),
        ("UiDisconnectOnGameSwitch", "Отключаться при смене игры", "Disconnect on game switch"),
        ("UiEndThePreviousConnectionWhenSelectingAD", "Закрывать подключение к предыдущей игре при выборе другой. Сама игра продолжит работать.", "End the previous connection when selecting a different game. The game keeps running."),
        ("UiLoadDiscussionsFaster", "Быстрая загрузка обсуждений", "Load discussions faster"),
        ("UiSkipAvatarsAndVideosAfterTheNextRestart", "Не загружать аватары и видео. Вступит в силу после перезапуска.", "Skip avatars and videos after the next restart."),
        ("UiOpenLinksInSteam", "Ссылки через Steam", "Open links in Steam"),
        ("UiOpenExternalSteamPagesInTheDesktopClien", "Открывать внешние страницы Steam в клиенте", "Open external Steam pages in the desktop client"),
        ("UiMotionAndImageQuality", "Плавность и качество изображения", "Motion and image quality"),
        ("UiEffectsFrameRate", "Плавность эффектов", "Effects frame rate"),
        ("Ui30FPSReducesTheLoadOnYourComputer", "30 кадров в секунду снизят нагрузку на компьютер", "30 FPS reduces the load on your computer"),
        ("Ui30FPSPowerSaver", "30 FPS (эконом)", "30 FPS (power saver)"),
        ("UiParticleCount", "Количество частиц", "Particle count"),
        ("UiFewerParticlesReduceSystemLoad", "Чем меньше частиц, тем ниже нагрузка", "Fewer particles reduce system load"),
        ("UiLow", "Низкая", "Low"),
        ("UiMedium", "Средняя", "Medium"),
        ("UiHigh", "Высокая", "High"),
        ("UiImageQuality", "Качество картинок", "Image quality"),
        ("UiBannersAndAchievementIcons", "Баннеры и иконки достижений", "Banners and achievement icons"),
        ("UiFasterLoading", "Быстрая загрузка", "Faster loading"),
        ("UiHighAlt", "Высокое", "High"),
        ("UiAutomaticUpdates", "Обновляться автоматически", "Automatic updates"),
        ("UiCheckAtStartupReplaceFilesAndRestartUpd", "При запуске проверять новую версию, заменять файлы и перезапускать лаунчер. Во время игры обновление отложится.", "Check at startup, replace files and restart. Updates wait until you finish playing."),
        ("UiUpdates", "Обновления", "Updates"),
        ("UiCheckGitHubReleases", "Проверка через GitHub Releases", "Check GitHub Releases"),
        ("UiCheckNow", "Проверить", "Check now"),
        ("UiCheckForLauncherUpdates", "Проверить наличие обновлений приложения", "Check for launcher updates"),
        ("UiClear", "Очистить", "Clear"),
        ("UiRefreshAchievementIcons", "Обновить значки достижений", "Refresh achievement icons"),
        ("UiClearTheCacheIfIconsAreMissing", "Очистить кэш, если значки не отображаются", "Clear the cache if icons are missing"),
        ("UiReset", "Сбросить", "Reset"),
        ("UiResetLauncherSettings", "Сбросить настройки лаунчера", "Reset launcher settings"),
        ("UiRestoreDefaultsAchievementsAndRoutesAre", "Вернуть исходные значения. Достижения и маршруты сохранятся.", "Restore defaults. Achievements and routes are preserved."),
        ("UiRemoveAppAndData", "Удалить приложение и данные", "Remove app and data"),
        ("UiFullUninstall", "Полное удаление", "Full uninstall"),
        ("UiDeleteTheLauncherSettingsRoutesHistoryA", "Удалить лаунчер, настройки, маршруты, историю и кэш. Игры и достижения Steam сохранятся.", "Delete the launcher, settings, routes, history and cache. Steam games and achievements are preserved."),
        ("UiDone", "Готово", "Done"),
        ("UiUpdateAvailable", "Доступно обновление", "Update available"),
        ("UiANewVersionOfAchievementLauncherIsReady", "Новая версия Achievement Launcher готова к установке", "A new version of Achievement Launcher is ready"),
        ("UiCurrent", "Текущая", "Current"),
        ("UiNewVersion", "Новая версия", "New version"),
        ("UiReleaseNotes", "Что нового", "Release notes"),
        ("UiStabilityImprovementsAndBugFixes", "Улучшения стабильности и исправления ошибок.", "Stability improvements and bug fixes."),
        ("UiDownloadingInstaller", "Скачивание установщика...", "Downloading installer…"),
        ("UiLater", "Позже", "Later"),
        ("UiUpdateNow", "Обновить сейчас", "Update now"),
        ("UiAchievementTitle", "Название достижения", "Achievement title"),
        ("UiLockedAlt", "Закрыто", "Locked"),
        ("UiDescription", "Описание", "Description"),
        ("UiNoDescriptionAvailable", "Описание отсутствует.", "No description available."),
        ("UiSearchAgain", "Повторить поиск", "Search again"),
        ("UiSteamGuide", "Руководство Steam", "Steam guide"),
        ("UiOpenSteamGuide", "Открыть гайд Steam", "Open Steam guide"),
        ("UiOpenTheMatchingGuide", "Открыть найденную инструкцию", "Open the matching guide"),
        ("UiSearchGoogle", "Найти в Google", "Search Google"),
        ("UiFindAGuideInYourBrowser", "Найти гайд в браузере", "Find a guide in your browser"),
        ("UiIconCacheCleared", "Кеш иконок очищен", "Icon cache cleared"),
        ("UiInterfaceLanguage", "Язык интерфейса", "Interface language"),
        ("UiGameDescriptionLanguage", "Язык описаний игр", "Game description language"),
        ("UiNoTranslation", "Без перевода", "No translation"),
        ("UiMatchInterface", "Как в приложении", "Match interface"),
        ("UiSteamTranslationsArePreferredIfUnavaila", "Сначала запрашиваем перевод Steam. Если его нет, отправляем публичное описание в MyMemory. Выберите «Без перевода», чтобы отключить.", "Steam translations are preferred. If unavailable, the public description is sent to MyMemory. Choose No translation to disable this."),
    ];

    internal static Dictionary<string,string> Read(string code)
    {
        if (code is "ru" or "en") return new();
        using var stream = typeof(UiLanguage).Assembly.GetManifestResourceStream("LauncherLanguages." + code + ".json");
        if (stream == null) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string,string>>(stream) ?? new(); }
        catch (JsonException) { return new(); }
    }

    internal static void Apply(Window owner, string? language)
    {
        Code = InterfaceLocales.Find(language)?.Code ?? "ru";
        _labels = Read(Code);
        var resources = Application.Current?.Resources ?? owner.Resources;
        foreach (var row in Strings)
            resources[row.Key] = UseCatalog ? Text(row.English) : row.Russian;
        // Mirror the settings pages without reversing player controls or progress bars.
        bool rtl = Code is "ar" or "he" or "fa" or "ur" or "ps" or "sd" or "yi" or "ug" or "ckb" or "dv";
        resources["UiDirection"] = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    internal static string Text(string value)
    {
        if (_labels.Count == 0) return value;
        if (_labels.TryGetValue(value, out var direct)) return direct;
        var trimmed = value.Trim();
        if (trimmed.Length == 0 || !_labels.TryGetValue(trimmed, out var translated)) return value;
        int offset = value.IndexOf(trimmed, StringComparison.Ordinal);
        return value[..offset] + translated + value[(offset + trimmed.Length)..];
    }

    // Only the static English template is translated. Account names, values and user text stay local.
    private static readonly Regex Placeholder = new(@"\{(\d+)(?::([^{}]+))?\}", RegexOptions.CultureInvariant);
    internal static string Format(FormattableString message)
    {
        string key = Placeholder.Replace(message.Format, "{$1}");
        var translated = Text(key);
        if (translated == key) return message.ToString(CultureInfo.CurrentCulture);
        var values = new string[message.ArgumentCount];
        foreach (Match field in Placeholder.Matches(message.Format))
        {
            int index = int.Parse(field.Groups[1].Value, CultureInfo.InvariantCulture);
            object? value = message.GetArgument(index);
            values[index] = value is IFormattable formattable
                ? formattable.ToString(field.Groups[2].Success ? field.Groups[2].Value : null, CultureInfo.CurrentCulture)
                : value?.ToString() ?? "";
        }
        return Placeholder.Replace(translated, field =>
            int.TryParse(field.Groups[1].Value, out var i) && i >= 0 && i < values.Length ? values[i] : field.Value);
    }

    internal static string Translate(string value)
    {
        if (UseCatalog)
            foreach (var row in Strings)
                if (value == row.Russian) return Text(row.English);
        return value;
    }
}
