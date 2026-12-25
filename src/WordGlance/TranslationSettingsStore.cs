using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WordGlance;

internal static class TranslationSettingsStore
{
    private sealed record StoredSettings(bool Enabled, string BaseUrl, string Model, string ProtectedKey, string Prompt);
    private static string FilePath => AppPaths.DataFile("translation.json");

    public static TranslationSettings Load()
    {
        if (!File.Exists(FilePath)) return TranslationSettings.Default;
        var stored = JsonSerializer.Deserialize<StoredSettings>(File.ReadAllText(FilePath)) ?? throw new InvalidDataException("翻译配置无效。");
        string key = string.IsNullOrEmpty(stored.ProtectedKey) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.ProtectedKey), null, DataProtectionScope.CurrentUser));
        return new(stored.Enabled, stored.BaseUrl ?? "", stored.Model ?? "", key, stored.Prompt ?? TranslationSettings.DefaultPrompt);
    }

    public static void Save(TranslationSettings settings)
    {
        string encrypted = string.IsNullOrEmpty(settings.ApiKey) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(settings.ApiKey), null, DataProtectionScope.CurrentUser));
        var stored = new StoredSettings(settings.Enabled, settings.BaseUrl, settings.Model, encrypted, settings.Prompt);
        string file = FilePath, temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(stored, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, file, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
