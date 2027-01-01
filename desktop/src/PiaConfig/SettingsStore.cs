using System.IO;

using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class FeatureFlags
{
    public bool KillSwitch { get; set; }
    public bool AutoConnectOnLaunch { get; set; }
    public bool ReconnectPolicy { get; set; }
    public bool LiveLatency { get; set; }
    public bool Snooze { get; set; }
    public bool CustomDns { get; set; }
    public bool LatencyDetails { get; set; }
    public bool TrustedNetworks { get; set; }
    public bool WindowsNotifications { get; set; }
    public bool SplitTunnelApps { get; set; }
    public bool BypassRoutes { get; set; }
    public bool UploadTest { get; set; }
    public bool PortForwardFilter { get; set; }
    public bool AwgExport { get; set; }
    public bool ScheduledRefresh { get; set; }
    public bool ProtocolSelect { get; set; }
    public bool Mace { get; set; }
    public bool PortForwarding { get; set; }
    public bool DedicatedIp { get; set; }
    public bool MultiHop { get; set; }
    public bool PiaProxy { get; set; }
    public bool PlanInfo { get; set; }
}

public sealed class UiSettings
{
    public string LastRegion { get; set; } = "";
    public string LastServerRegion { get; set; } = "";
    public string LastServerIp { get; set; } = "";
    public string LastServerCn { get; set; } = "";
    public List<string> Favorites { get; set; } = new();
    public List<string>? HomeFavoriteSlots { get; set; }
    public List<string> RecentServers { get; set; } = new();

    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public double? HomeWindowWidth { get; set; }
    public double? HomeWindowHeight { get; set; }
    public double? MiniWindowLeft { get; set; }
    public double? MiniWindowTop { get; set; }
    public bool NewUiCardsExpanded { get; set; }
    public List<string> CardOrder { get; set; } = new();
    public List<string> HiddenCards { get; set; } = new();
    public bool AlwaysOnTop { get; set; }
    public bool TaskbarProgress { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool CloseToTray { get; set; }
    public bool StartInTray { get; set; }
    public string TrayClickAction { get; set; } = "window";
    public string ExitChoice { get; set; } = TrayLogic.ExitChoiceAsk;
    public bool NotificationsEnabled { get; set; } = true;
    public bool NotificationSound { get; set; }
    public string WindowSize { get; set; } = "standard";
    public bool ShowSnooze { get; set; } = true;
    public string Hotkey { get; set; } = HotkeyLogic.DefaultText;
    public bool WindowMaximized { get; set; }
    public List<double> ColumnWidths { get; set; } = new();
    public List<int> ColumnOrder { get; set; } = new();
    public string SortMode { get; set; } = "Default";
    public bool SortDescending { get; set; }
    public string SearchText { get; set; } = "";
    public bool FavoritesOnly { get; set; }
    public string SelectedCountryCode { get; set; } = "";
    public bool ShowLogTab { get; set; }
    public long SpeedTestSizeBytes { get; set; } = SpeedTester.DefaultDownloadBytes;
    public string ThemeMode { get; set; } = "auto";
    public int ScheduledListRefreshHours { get; set; } = AutomationLogic.DefaultScheduledListRefreshHours;
    public int ScheduledHealthTestHours { get; set; } = AutomationLogic.DefaultScheduledHealthHours;
    public FeatureFlags FeatureFlags { get; set; } = new();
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
            if (!File.Exists(p)) return Sanitize(new UiSettings());
            var loaded = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(p), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (loaded is null) return Sanitize(new UiSettings());
            return Sanitize(loaded);
        }
        catch
        {
            return Sanitize(new UiSettings());
        }
    }

    public static void Save(UiSettings settings, string? path = null)
    {
        try
        {
            if (settings is null) return;
            Sanitize(settings);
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

    public static bool MigrateFavorites(UiSettings settings, IEnumerable<ServerTarget> targets, string? path = null)
    {
        if (settings is null) return false;
        bool changed = MainLogic.MigrateFavorites(settings, targets);
        if (!changed) return false;
        var p = path ?? DefaultPath;
        try
        {
            var backup = p + ".bak";
            if (File.Exists(p) && !File.Exists(backup))
            {
                File.Copy(p, backup, overwrite: false);
            }
        }
        catch
        {
            // backup is best effort; migration still saves
        }
        Save(settings, path);
        return true;
    }

    public static bool MigrateFavoritesFromCache(string? path = null, string? cachePath = null)
    {
        try
        {
            var cached = ServerListCache.TryRead(cachePath);
            if (cached is null) return false;
            var targets = ServerHealthLogic.Flatten(PiaApi.ParseServerList(cached.Value.Raw ?? ""));
            if (targets.Count == 0) return false;
            var settings = Load(path);
            return MigrateFavorites(settings, targets, path);
        }
        catch
        {
            return false;
        }
    }

    public static UiSettings Sanitize(UiSettings settings)
    {
        settings.Favorites ??= new List<string>();
        settings.Favorites = settings.Favorites
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        settings.HomeFavoriteSlots = MainLogic.NormalizeHomeFavoriteSlots(settings.HomeFavoriteSlots, settings.Favorites);
        settings.RecentServers ??= new List<string>();
        settings.RecentServers = settings.RecentServers
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MiniHomeCardsService.MaxRecentServers)
            .ToList();
        settings.LastRegion = (settings.LastRegion ?? "").Trim();
        settings.LastServerRegion = (settings.LastServerRegion ?? "").Trim();
        settings.LastServerIp = (settings.LastServerIp ?? "").Trim();
        settings.LastServerCn = (settings.LastServerCn ?? "").Trim();
        settings.SearchText ??= "";
        settings.SelectedCountryCode = (settings.SelectedCountryCode ?? "").Trim().ToUpperInvariant();
        settings.FeatureFlags ??= new FeatureFlags();

        settings.WindowWidth = SanitizeDimension(settings.WindowWidth);
        settings.WindowHeight = SanitizeDimension(settings.WindowHeight);
        settings.HomeWindowWidth = SanitizeDimension(settings.HomeWindowWidth);
        settings.HomeWindowHeight = SanitizeDimension(settings.HomeWindowHeight);
        settings.WindowLeft = SanitizeCoordinate(settings.WindowLeft);
        settings.WindowTop = SanitizeCoordinate(settings.WindowTop);
        settings.MiniWindowLeft = SanitizeCoordinate(settings.MiniWindowLeft);
        settings.MiniWindowTop = SanitizeCoordinate(settings.MiniWindowTop);

        settings.ColumnWidths = SanitizeColumnWidths(settings.ColumnWidths);
        settings.ColumnOrder = SanitizeColumnOrder(settings.ColumnOrder);

        if (!Enum.TryParse<ServerSortMode>(settings.SortMode ?? "", true, out var sortMode) || !Enum.IsDefined(sortMode))
        {
            settings.SortMode = ServerSortMode.Default.ToString();
            settings.SortDescending = false;
        }
        else
        {
            settings.SortMode = sortMode.ToString();
        }

        settings.SpeedTestSizeBytes = SpeedTester.NormalizePresetBytes(settings.SpeedTestSizeBytes);
        settings.ScheduledListRefreshHours = AutomationLogic.NormalizeScheduledListRefreshHours(settings.ScheduledListRefreshHours);
        settings.ScheduledHealthTestHours = AutomationLogic.NormalizeScheduledHealthHours(settings.ScheduledHealthTestHours);
        settings.ThemeMode = UiTheme.NormalizeThemeMode(settings.ThemeMode);
        settings.TrayClickAction = NormalizeTrayClickAction(settings.TrayClickAction);
        settings.ExitChoice = TrayLogic.NormalizeExitChoice(settings.ExitChoice);
        settings.WindowSize = NormalizeWindowSize(settings.WindowSize);
        settings.CardOrder = MiniCardLayout.NormalizeOrder(settings.CardOrder);
        settings.HiddenCards = MiniCardLayout.NormalizeHidden(settings.HiddenCards);
        if (string.IsNullOrWhiteSpace(settings.Hotkey))
        {
            settings.Hotkey = "";
        }
        else if (HotkeyLogic.TryParse(settings.Hotkey, out var hotkeySpec))
        {
            settings.Hotkey = hotkeySpec.NormalizedText;
        }
        else
        {
            settings.Hotkey = HotkeyLogic.DefaultText;
        }
        return settings;
    }

    public static string NormalizeTrayClickAction(string? value)
    {
        return string.Equals((value ?? "").Trim(), "toggle", StringComparison.OrdinalIgnoreCase)
            ? "toggle"
            : "window";
    }

    public static string NormalizeWindowSize(string? value)
    {
        string normalized = (value ?? "").Trim().ToLowerInvariant();
        return normalized is "small" or "large" ? normalized : "standard";
    }

    private static double? SanitizeDimension(double? value)
    {
        if (!value.HasValue) return null;
        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0) return null;
        return value.Value;
    }

    private static double? SanitizeCoordinate(double? value)
    {
        if (!value.HasValue) return null;
        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return null;
        return value.Value;
    }

    private static List<double> SanitizeColumnWidths(List<double>? widths)
    {
        var defaults = MainLogic.DefaultColumnWidths;
        if (widths is null || widths.Count != defaults.Length)
        {
            return defaults.ToList();
        }
        var result = new List<double>(defaults.Length);
        for (int i = 0; i < defaults.Length; i++)
        {
            var w = widths[i];
            if (double.IsNaN(w) || double.IsInfinity(w) || w <= 0)
            {
                result.Add(defaults[i]);
            }
            else
            {
                result.Add(Math.Clamp(w, MainLogic.MinColumnWidths[i], 4000));
            }
        }
        return result;
    }

    private static List<int> SanitizeColumnOrder(List<int>? order)
    {
        var expected = MainLogic.DefaultColumnWidths.Length;
        if (order is null || order.Count != expected)
        {
            return Enumerable.Range(0, expected).ToList();
        }
        var seen = new HashSet<int>();
        foreach (var index in order)
        {
            if (index < 0 || index >= expected || !seen.Add(index))
            {
                return Enumerable.Range(0, expected).ToList();
            }
        }
        return order.ToList();
    }
}
