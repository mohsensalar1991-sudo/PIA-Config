using System.Windows;
using System.Windows.Media;

namespace PiaConfig;

public enum TrayMenuEntryKind { Separator, Action, Label, Favorite }

public enum TrayMenuAction { None, Connect, Disconnect, ChangeServer, Exit, ResumeSnooze }

public sealed record TrayMenuEntry(
    TrayMenuEntryKind Kind,
    string Text = "",
    bool Enabled = true,
    string Tag = "",
    TrayMenuAction Action = TrayMenuAction.None,
    string FavoriteKey = "",
    string FavoriteRegion = "",
    string FavoriteCn = "",
    string CountryCode = "",
    string FavoriteIp = "");

/// <summary>
/// Pure model for the WinForms tray context menu, kept separate from WinForms so tests can verify
/// its layout: no status line and no "باز کردن پنجره" item, a single connect/disconnect action with
/// "اتصال به ...", "تغییر سرور…", direct favorite rows with flags, and the danger-colored exit.
/// </summary>
public static class TrayMenuBuilder
{
    public const string ChangeServerText = "تغییر سرور…";
    public const string FavoritesLabel = "علاقه مندی ها";
    public const string NoFavoritesText = "بدون علاقه مندی";
    public const string ExitText = "خروج از برنامه";
    public const string DisconnectText = "قطع اتصال";
    public const string ResumeSnoozeText = "ادامه اتصال";
    public const string ChooseServerText = "انتخاب سرور و اتصال…";

    public static IReadOnlyList<TrayMenuEntry> Build(
        QuickStatus status,
        bool busy,
        bool canCancelConnect,
        UiSettings settings,
        Func<string, ServerNaming.ResolvedServerFavorite>? resolveFavorite = null,
        DateTimeOffset? snoozeUntilUtc = null,
        DateTimeOffset? nowUtc = null)
    {
        var entries = new List<TrayMenuEntry>();
        var safeStatus = status ?? new QuickStatus();
        settings ??= new UiSettings();
        resolveFavorite ??= ServerNaming.ResolveFavoriteInfo;
        var now = nowUtc ?? DateTimeOffset.UtcNow;
        bool snoozed = AutomationLogic.IsSnoozeActive(snoozeUntilUtc, now);

        if (snoozed)
        {
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Label,
                TrayLogic.SnoozeMenuLabel(snoozeUntilUtc!.Value, now), false, "muted"));
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action, ResumeSnoozeText, !busy,
                Action: TrayMenuAction.ResumeSnooze));
        }
        else if (safeStatus.Connected)
        {
            bool disconnectEnabled = (busy && canCancelConnect) || (!busy && TrayLogic.NeedsDisconnectPrompt(safeStatus));
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action, DisconnectText, disconnectEnabled,
                Action: TrayMenuAction.Disconnect));
        }
        else
        {
            string lastRegion = (settings.LastRegion ?? "").Trim();
            if (lastRegion.Length > 0)
            {
                string target = ResolveConnectTarget(settings, lastRegion);
                entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action,
                    TrayLogic.ConnectMenuLabel(settings, target), !busy, Action: TrayMenuAction.Connect));
            }
            else
            {
                entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action, ChooseServerText, !busy,
                    Action: TrayMenuAction.ChangeServer));
            }
        }

        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action, ChangeServerText, true,
            Action: TrayMenuAction.ChangeServer));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Separator));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Label, FavoritesLabel, false, "muted"));

        var slots = MainLogic.NormalizeHomeFavoriteSlots(settings.HomeFavoriteSlots, settings.Favorites);
        var favoriteEntries = new List<TrayMenuEntry>();
        var seenFavorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var slotKey in slots)
        {
            string favorite = (slotKey ?? "").Trim();
            if (favorite.Length == 0) continue;
            var info = resolveFavorite(favorite) ?? new ServerNaming.ResolvedServerFavorite(favorite, "", "", "", "", "");
            string identity = info.Key.Length > 0 ? info.Key : favorite;
            if (!seenFavorites.Add(identity)) continue;
            string label = info.DisplayName;
            if (string.IsNullOrWhiteSpace(label)) label = ServerNaming.ResolveRegionName(info.RegionId);
            if (string.IsNullOrWhiteSpace(label)) label = MainLogic.CleanRegionName(info.RegionId);
            string countryCode = info.CountryCode;
            if (string.IsNullOrWhiteSpace(countryCode)) countryCode = MainLogic.CountryCodeForRegionId(info.RegionId);
            favoriteEntries.Add(new TrayMenuEntry(
                TrayMenuEntryKind.Favorite,
                label,
                !busy,
                FavoriteKey: favorite,
                FavoriteRegion: info.RegionId,
                FavoriteCn: info.ServerCn,
                CountryCode: countryCode,
                FavoriteIp: info.ServerIp));
        }
        if (favoriteEntries.Count == 0)
        {
            entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Label, NoFavoritesText, false, "muted"));
        }
        else
        {
            entries.AddRange(favoriteEntries);
        }

        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Separator));
        entries.Add(new TrayMenuEntry(TrayMenuEntryKind.Action, ExitText, true, "danger",
            TrayMenuAction.Exit));
        return entries;
    }

    private static string ResolveConnectTarget(UiSettings settings, string lastRegion)
    {
        string resolved = ServerNaming.ResolveDisplayName(lastRegion, settings.LastServerIp ?? "", settings.LastServerCn ?? "");
        if (resolved.Length > 0) return resolved;
        string country = ServerNaming.ResolveCountryName(lastRegion);
        if (country.Length > 0) return country;
        return ServerNaming.ResolveRegionName(lastRegion);
    }
}

/// <summary>Theme colors for the WinForms tray menu, taken from the same design palette as WPF.</summary>
public sealed record TrayMenuPalette(
    Color Window,
    Color Card,
    Color Hover,
    Color Line,
    Color Text,
    Color Muted,
    Color Accent,
    Color Success,
    Color Warning,
    Color Error)
{
    public static TrayMenuPalette FromSettings()
    {
        return FromTheme(UiTheme.ResolveThemeMode(SettingsStore.Load().ThemeMode));
    }

    public static TrayMenuPalette FromTheme(UiThemeMode mode)
    {
        var theme = UiTheme.LoadThemeResources(mode);
        Color Get(string key)
        {
            var brush = FindBrush(theme, key);
            return brush is SolidColorBrush solid ? solid.Color : Colors.Transparent;
        }
        return new TrayMenuPalette(
            Get("UiWindowBrush"),
            Get("UiCardBrush"),
            Get("UiCardHoverBrush"),
            Get("UiLineBrush"),
            Get("UiTextBrush"),
            Get("UiMutedBrush"),
            Get("UiAccentBrush"),
            Get("UiSuccessBrush"),
            Get("UiWarningBrush"),
            Get("UiErrorBrush"));
    }

    private static Brush? FindBrush(ResourceDictionary dictionary, string key)
    {
        if (dictionary.Contains(key) && dictionary[key] is Brush direct) return direct;
        foreach (var merged in dictionary.MergedDictionaries)
        {
            var found = FindBrush(merged, key);
            if (found is not null) return found;
        }
        return null;
    }
}
