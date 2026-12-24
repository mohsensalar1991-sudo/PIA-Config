using System.IO;

using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class UiSettings
{
    public string LastRegion { get; set; } = "";
    public List<string> Favorites { get; set; } = new();
}

public static class SettingsStore
{
    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "settings.json");

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static UiSettings Load(string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (!File.Exists(p)) return new UiSettings();
            var loaded = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(p), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (loaded is null) return new UiSettings();
            loaded.Favorites ??= new List<string>();
            loaded.LastRegion ??= "";
            return loaded;
        }
        catch
        {
            return new UiSettings();
        }
    }

    public static void Save(UiSettings settings, string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (path is null) AppPaths.EnsureDataDir();
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, WriteOpts), new UTF8Encoding(false));
            File.Move(tmp, p, true);
        }
        catch
        {
            // settings are best effort; failures never break the app
        }
    }
}
