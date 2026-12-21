using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AchievementLauncher;

public static class PrivacyStorageService
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AchievementLauncher.DPAPI.v1");

    public static void SaveProtectedJson<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.SerializeToUtf8Bytes(data, new JsonSerializerOptions { WriteIndented = false });
        var protectedBytes = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);

        var tempPath = path + ".tmp";
        File.WriteAllBytes(tempPath, protectedBytes);
        File.Move(tempPath, path, overwrite: true);
    }

    public static T? LoadProtectedJson<T>(string path) where T : class
    {
        if (!File.Exists(path))
            return null;

        var raw = File.ReadAllBytes(path);
        try
        {
            var decrypted = ProtectedData.Unprotect(raw, Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<T>(decrypted);
        }
        catch (CryptographicException)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(raw);
            }
            catch
            {
                return null;
            }
        }
    }
}