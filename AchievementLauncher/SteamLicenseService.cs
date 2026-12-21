using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AchievementLauncher
{
    public sealed record LicenseCheckResult(bool HasLicense, string Reason);

    public static class SteamLicenseService
    {
        // Опциональный хук, если в лаунчере уже поднят Steamworks / SteamClient
        public static Func<uint, bool?>? ExternalOwnershipCheck { get; set; }

        public static LicenseCheckResult CheckLicense(string appIdRaw)
        {
            if (!uint.TryParse(appIdRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) || appId == 0)
                return new LicenseCheckResult(false, "Некорректный AppID");

            // 1. Если есть прямой API-метод проверки подписки на AppID — доверяем ему
            if (ExternalOwnershipCheck != null)
            {
                bool? owned = ExternalOwnershipCheck(appId);
                if (owned == false)
                    return new LicenseCheckResult(false, "Нет лицензии на текущем аккаунте");
                if (owned == true)
                    return new LicenseCheckResult(true, "Лицензия подтверждена");
            }

            string? steamPath = GetSteamPath();
            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            {
                // A missing local Steam path says nothing about account ownership.
                // Do not label a game unlicensed unless Steam itself confirms that.
                return new LicenseCheckResult(true, "Лицензию можно проверить после подключения к Steam");
            }

            // A local appmanifest proves only that files exist on this computer; it does
            // not prove who owns the license. An absent manifest also does not prove a
            // missing license. Definitive ownership is checked through Steamworks when
            // the selected app is initialized (including Family Sharing).
            string? manifestPath = FindAppManifest(steamPath, appId);
            return manifestPath == null
                ? new LicenseCheckResult(true, "Игра не установлена локально; лицензия не проверялась")
                : new LicenseCheckResult(true, "Локальная установка найдена; лицензия уточняется через Steam");
        }

        private static string? GetSteamPath()
        {
            if (!OperatingSystem.IsWindows())
                return null;

            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath") as string;
        }

        private static string? FindAppManifest(string steamPath, uint appId)
        {
            var libraries = new List<string> { steamPath };
            string libraryFoldersPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");

            if (File.Exists(libraryFoldersPath))
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(libraryFoldersPath), @"""path""\s+""([^""]+)"""))
                {
                    string path = match.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(path))
                        libraries.Add(path);
                }
            }

            string fileName = $"appmanifest_{appId}.acf";
            return libraries
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(lib => Path.Combine(lib, "steamapps", fileName))
                .FirstOrDefault(File.Exists);
        }
    }
}