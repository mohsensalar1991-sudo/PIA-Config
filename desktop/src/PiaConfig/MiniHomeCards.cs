using System.Globalization;
using System.Windows.Data;

namespace PiaConfig;

public enum MiniPanelTab
{
    Servers = 0,
    Account = 1,
    Settings = 2,
    Events = 3,
}

public sealed record MiniWindowSpec(
    double Width,
    double Height,
    double MinWidth,
    double MinHeight,
    bool CanResize,
    bool MaximizeEnabled,
    bool CardsVisible,
    bool PanelVisible);

/// <summary>
/// Layout policy for the new XAML window: Mini Home (312x312), cards (380x744) and panel (1020x744),
/// clamped to the available screen so 125% and 150% Windows scaling never pushes the window off screen.
/// </summary>
public static class MiniHomeLayout
{
    public const double MiniWidth = 312;
    public const double MiniHeight = 312;
    public const double CardsWidth = 380;
    public const double CardsHeight = 744;
    public const double PanelWidth = 1020;
    public const double PanelHeight = 744;
    public const double CardsMinWidth = 340;
    public const double CardsMinHeight = 420;
    public const double PanelMinWidth = 760;
    public const double PanelMinHeight = 420;

    public static MiniWindowSpec Compute(bool cardsExpanded, bool panelOpen, double screenWidth, double screenHeight)
    {
        return Compute(cardsExpanded, panelOpen, screenWidth, screenHeight, CardsHeight);
    }

    public static MiniWindowSpec Compute(
        bool cardsExpanded,
        bool panelOpen,
        double screenWidth,
        double screenHeight,
        double cardsHeight)
    {
        return Compute(cardsExpanded, panelOpen, screenWidth, screenHeight, cardsHeight, "standard");
    }

    public static double SizeScale(string? windowSize)
    {
        return SettingsStore.NormalizeWindowSize(windowSize) switch
        {
            "small" => 0.88,
            "large" => 1.15,
            _ => 1.0,
        };
    }

    public static double CardsWidthFor(string? windowSize)
    {
        return Math.Round(CardsWidth * SizeScale(windowSize));
    }

    public static MiniWindowSpec Compute(
        bool cardsExpanded,
        bool panelOpen,
        double screenWidth,
        double screenHeight,
        double cardsHeight,
        string? windowSize)
    {
        if (!cardsExpanded && !panelOpen)
        {
            return new MiniWindowSpec(MiniWidth, MiniHeight, MiniWidth, MiniHeight, false, false, false, false);
        }
        double scale = SizeScale(windowSize);
        double availableWidth = double.IsFinite(screenWidth) && screenWidth > 0 ? screenWidth : PanelWidth;
        double availableHeight = double.IsFinite(screenHeight) && screenHeight > 0 ? screenHeight : PanelHeight;
        double desiredWidth = Math.Round((panelOpen ? PanelWidth : CardsWidth) * scale);
        double clampedCardsHeight = double.IsFinite(cardsHeight) && cardsHeight > 0
            ? Math.Clamp(cardsHeight, MiniCardLayout.MinCardsHeight, CardsHeight)
            : CardsHeight;
        double desiredHeight = Math.Round((panelOpen ? PanelHeight : clampedCardsHeight) * scale);
        double width = Math.Min(desiredWidth, Math.Max(200, availableWidth - 16));
        double height = Math.Min(desiredHeight, Math.Max(200, availableHeight - 16));
        double minWidth = Math.Min(Math.Round((panelOpen ? PanelMinWidth : CardsMinWidth) * scale), width);
        double minHeight = Math.Min(Math.Round(PanelMinHeight * scale), height);
        return new MiniWindowSpec(width, height, minWidth, minHeight, true, true, true, panelOpen);
    }
}

public sealed record MiniServerTile(
    string Name,
    string City,
    string CountryCode,
    string LatencyText,
    StatusTone LatencyTone,
    string RegionId,
    string ServerIp,
    string ServerCn,
    bool IsSelected,
    string ToolTip)
{
    public string LatencyShortText => LatencyText.Replace(" ms", "").Replace("\u200E", "").Replace("\u200F", "");
}

public sealed record MiniSelectedServer(
    bool Available,
    string Name,
    string CountryCode,
    string LatencyText,
    StatusTone LatencyTone,
    bool IsFavorite,
    bool IsStreamPlus,
    string ToolTip);

public sealed record MiniCardsUpdate(
    MiniSelectedServer Selected,
    IReadOnlyList<MiniServerTile> RecentServers,
    IReadOnlyList<MiniServerTile> FavoriteServers,
    string PublicIp,
    bool Connected,
    long RxBytes,
    long TxBytes,
    double DownloadSpeedMbps,
    double UploadSpeedMbps,
    IReadOnlyList<double> TrafficSamples,
    bool Ipv6Blocked,
    bool DnsFromTunnel,
    string ProtectionToolTip,
    string VpnIp = "");

/// <summary>
/// Pure presentation helpers for the Mini Home cards: latency badges, server tiles, recent servers
/// storage, live traffic speed and the small sparkline sample buffer.
/// </summary>
public static class MiniHomeCardsService
{
    public const int MaxRecentServers = 5;
    public const int MaxFavoriteTiles = 10;
    public const int TrafficSampleCount = 24;

    public static (string Text, StatusTone Tone) DescribeLatency(ServerHealthRecord? record, DateTimeOffset nowUtc)
    {
        if (record is null) return ("—", StatusTone.Muted);
        var status = ServerHealthLogic.GetStatus(record, nowUtc, ServerHealthLogic.FailureCooldown);
        if (status == HealthStatus.Healthy && record.LatencyMs > 0)
        {
            var tone = record.LatencyMs < 220 ? StatusTone.Success
                : record.LatencyMs < 350 ? StatusTone.Accent
                : StatusTone.Error;
            return (MainLogic.Ltr(record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"), tone);
        }
        if (status == HealthStatus.Failed) return ("ناموفق", StatusTone.Error);
        return ("—", StatusTone.Muted);
    }

    public static MiniServerTile BuildTile(
        ServerTarget target,
        string displayName,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset nowUtc,
        string? selectedKey)
    {
        ServerHealthRecord? record = null;
        if (records is not null && !string.IsNullOrEmpty(target.Key))
        {
            records.TryGetValue(target.Key, out record);
        }
        var (latencyText, tone) = DescribeLatency(record, nowUtc);
        string city = ServerNaming.CityName(target.Region).Trim();
        string country = (target.Country ?? "").Trim().ToUpperInvariant();
        string persianCountry = MainLogic.CountryDisplayName(country);
        string toolTip = persianCountry.Length > 0
            ? persianCountry + " · " + MainLogic.Ltr(displayName)
            : MainLogic.Ltr(displayName);
        bool selected = !string.IsNullOrEmpty(selectedKey) &&
                        string.Equals(target.Key, selectedKey, StringComparison.OrdinalIgnoreCase);
        return new MiniServerTile(
            MainLogic.Ltr(displayName),
            city.Length > 0 ? MainLogic.Ltr(city) : "",
            country,
            latencyText,
            tone,
            target.RegionId ?? "",
            target.Server.Ip ?? "",
            target.Server.Cn ?? "",
            selected,
            toolTip);
    }

    public static MiniSelectedServer BuildSelected(
        ServerTarget? target,
        string displayName,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset nowUtc,
        UiSettings settings)
    {
        if (target is null || string.IsNullOrWhiteSpace(displayName))
        {
            return new MiniSelectedServer(false, "", "", "—", StatusTone.Muted, false, false, "سروری برای اتصال موجود نیست.");
        }
        ServerHealthRecord? record = null;
        if (records is not null && !string.IsNullOrEmpty(target.Key))
        {
            records.TryGetValue(target.Key, out record);
        }
        var (latencyText, tone) = DescribeLatency(record, nowUtc);
        string country = (target.Country ?? "").Trim().ToUpperInvariant();
        bool favorite = MainLogic.IsFavoriteTarget(settings.Favorites, target);
        bool streaming = ServerNaming.IsStreaming(target.Region);
        string toolTip = MainLogic.Ltr(displayName) + " — آخرین تست: " + MainLogic.FormatTestTime(record?.TestedAtUtc);
        return new MiniSelectedServer(
            true,
            MainLogic.Ltr(displayName),
            country,
            latencyText,
            tone,
            favorite,
            streaming,
            toolTip);
    }

    public static string BuildProtectionToolTip()
    {
        return MainLogic.Ltr("Kill-switch") + " خاموش است؛ " + MainLogic.Ltr("IPv6") + " و " + MainLogic.Ltr("DNS") +
               " هنگام اتصال از تونل محافظت می شوند.";
    }

    public static bool RecordRecentServer(UiSettings settings, string? key, int max = MaxRecentServers)
    {
        string value = (key ?? "").Trim();
        if (value.Length == 0) return false;
        settings.RecentServers ??= new List<string>();
        int limit = Math.Max(1, max);
        int existing = settings.RecentServers.FindIndex(x => string.Equals((x ?? "").Trim(), value, StringComparison.OrdinalIgnoreCase));
        if (existing == 0) return false;
        if (existing > 0) settings.RecentServers.RemoveAt(existing);
        settings.RecentServers.Insert(0, value);
        if (settings.RecentServers.Count > limit)
        {
            settings.RecentServers.RemoveRange(limit, settings.RecentServers.Count - limit);
        }
        return true;
    }

    public static bool RecordRecentServer(UiSettings settings, ServerTarget target, int max = MaxRecentServers)
    {
        return RecordRecentServer(settings, MainLogic.FavoriteKey(target), max);
    }

    public static double ComputeTrafficSpeedMbps(long previousBytes, long currentBytes, TimeSpan elapsed)
    {
        if (previousBytes < 0 || currentBytes < previousBytes || elapsed <= TimeSpan.Zero) return 0;
        double megabytes = (currentBytes - previousBytes) / (1024.0 * 1024.0);
        return Math.Max(0, megabytes / elapsed.TotalSeconds);
    }

    public static IReadOnlyList<double> AppendTrafficSample(IReadOnlyList<double>? samples, double value, int max = TrafficSampleCount)
    {
        int count = Math.Max(1, max);
        var list = samples is null ? new List<double>(count) : samples.ToList();
        if (list.Count > count) list.RemoveRange(0, list.Count - count);
        list.Add(double.IsFinite(value) && value > 0 ? value : 0);
        if (list.Count > count) list.RemoveRange(0, list.Count - count);
        while (list.Count < count) list.Insert(0, 0);
        return list;
    }
}

/// <summary>Shows the embedded 48x36 country flag PNG for a country code binding.</summary>
public sealed class FlagCodeToImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return FlagIconProvider.GetFlag(value as string);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
