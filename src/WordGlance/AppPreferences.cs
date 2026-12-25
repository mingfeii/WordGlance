using System;
using System.IO;
using System.Text.Json;

namespace WordGlance;

internal static class AppPaths
{
    public static bool IsPortable => File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"));
    public static string DataDirectory => IsPortable ? Path.Combine(AppContext.BaseDirectory, "UserData") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WordGlance");
    public static string DataFile(string name) => Path.Combine(DataDirectory, name);

    public static void SaveJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed record AppPreferences(string TextShortcut = "Alt + Q", string OcrShortcut = "Alt + W",
    bool HotkeysEnabled = true, bool StartInTray = false, string? PreferredOcr = null, int PopupSeconds = 6)
{
    public static AppPreferences Load(string path) => File.Exists(path) ?
        (JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(path)) ?? new()).Validated() : new();
    public AppPreferences Validated() => this with { PopupSeconds = Math.Clamp(PopupSeconds, 3, 60) };
    public void Save(string path) => AppPaths.SaveJson(path, Validated());
}
