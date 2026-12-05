using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.UI.Xaml;

namespace VisaAtlas.Services;

public static class AppSettings
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VisaAtlas",
        "settings.json");

    private static Dictionary<string, string> _cache = Load();

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Dictionary<string,string> is a primitive type and is trim-safe.")]
    private static Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile);
                return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
            }
        }
        catch { }
        return new();
    }

    public static string? Get(string key) =>
        _cache.TryGetValue(key, out var v) ? v : null;

    public static void Set(string key, string value)
    {
        _cache[key] = value;
        Save();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Dictionary<string,string> is a primitive type and is trim-safe.")]
    private static void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsFile)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(_cache));
        }
        catch { }
    }

    public static void ApplyStoredTheme(FrameworkElement root)
    {
        var theme = Get("AppTheme");
        root.RequestedTheme = theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }
}
