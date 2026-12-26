using System;
using System.Globalization;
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
            // Local files determine installation only, never ownership.
            return SteamGameLoader.GetInstallDirectory(appId) == null
                ? new LicenseCheckResult(true, "Игра не установлена локально. Лицензия не проверялась.")
                : new LicenseCheckResult(true, "Локальная установка найдена. Лицензия уточняется через Steam.");
        }
    }
}
