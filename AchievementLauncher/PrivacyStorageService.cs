using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AchievementLauncher;

public static class PrivacyStorageService
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AchievementLauncher.DPAPI.v1");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static void SaveProtectedJson<T>(string path, T data)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Путь к файлу не задан.", nameof(path));

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
        byte[] protectedBytes = ProtectedData.Protect(
            json,
            Entropy,
            DataProtectionScope.CurrentUser);

        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tempPath, protectedBytes);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
            }
        }
    }

    public static T? LoadProtectedJson<T>(string path) where T : class
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(path);
        }
        catch
        {
            return null;
        }

        try
        {
            byte[] decrypted = ProtectedData.Unprotect(
                raw,
                Entropy,
                DataProtectionScope.CurrentUser);

            return JsonSerializer.Deserialize<T>(decrypted, JsonOptions);
        }
        catch (CryptographicException)
        {
            // Backward compatibility: older app versions stored plain JSON.
            // Once it is read successfully, migrate it immediately to DPAPI.
            try
            {
                T? legacy = JsonSerializer.Deserialize<T>(raw, JsonOptions);
                if (legacy != null)
                    SaveProtectedJson(path, legacy);
                return legacy;
            }
            catch
            {
                return null;
            }
        }
        catch
        {
            return null;
        }
    }
}
