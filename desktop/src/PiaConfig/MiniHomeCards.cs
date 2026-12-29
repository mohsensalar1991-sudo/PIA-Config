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
    string ToolTip,
    string Title = "",
    StatusTone TitleTone = StatusTone.Muted,
    string RegionId = "",
    string ServerIp = "",
    string ServerCn = "");

public sealed record MiniFavoriteSlot(
    int Index,
    string Key,
    bool IsEmpty,
    bool IsAvailable,
    string CountryCode,
    string DisplayName,
    string LatencyShortText,
    StatusTone LatencyTone,
    string RegionId,
    string ServerIp,
    string ServerCn,
    string ToolTip,
    MiniServerTile? Tile = null)
{
    public bool IsFilled => !IsEmpty;
    public bool IsDimmed => !IsEmpty && !IsAvailable;
}

public sealed record MiniFavoriteChoice(
    string Key,
    string DisplayName,
    string CountryCode,
    string LatencyText,
    StatusTone LatencyTone,
    bool IsAvailable,
    string SearchText);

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
    string VpnIp = "",
    IReadOnlyList<MiniFavoriteSlot>? FavoriteSlots = null);

/// <summary>
/// Pure presentation helpers for the Mini Home cards: latency badges, server tiles, recent servers
/// storage, live traffic speed and the small sparkline sample buffer.
/// </summary>
public static class MiniHomeCardsService
{
    public const int MaxRecentServers = 5;
    public const int MaxFavoriteTiles = 10;
    public const int TrafficSampleCount = 24;
    // Realistic route latency boundaries for PIA servers: most healthy servers sit above 350 ms.
    public const long LatencyGoodMaxMs = 300;
    public const long LatencyFairMaxMs = 600;

    public static (string Text, StatusTone Tone) DescribeLatency(ServerHealthRecord? record, DateTimeOffset nowUtc)
    {
        if (record is null) return ("—", StatusTone.Muted);
        var status = ServerHealthLogic.GetStatus(record, nowUtc, ServerHealthLogic.FailureCooldown);
        if (status == HealthStatus.Healthy && record.LatencyMs > 0)
        {
            var tone = record.LatencyMs < LatencyGoodMaxMs ? StatusTone.Success
                : record.LatencyMs < LatencyFairMaxMs ? StatusTone.Accent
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
        string country = ServerNaming.CountryCode(target.Region);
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

    public static (string Title, StatusTone Tone) ServerCardHeader(MiniConnectionState state, bool hasServer)
    {
        if (!hasServer) return ("سروری انتخاب نشده", StatusTone.Muted);
        return state switch
        {
            MiniConnectionState.Connected => ("متصل به", StatusTone.Success),
            MiniConnectionState.Connecting => ("در حال اتصال به", StatusTone.Accent),
            MiniConnectionState.Reconnecting => ("اتصال مجدد به", StatusTone.Accent),
            MiniConnectionState.Error => ("اتصال ناموفق به", StatusTone.Error),
            MiniConnectionState.Disconnecting => ("متصل به", StatusTone.Success),
            _ => ("آخرین سرور", StatusTone.Muted),
        };
    }

    public static MiniSelectedServer BuildSelected(
        ServerTarget? target,
        string displayName,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset nowUtc,
        UiSettings settings,
        string? title = null,
        StatusTone titleTone = StatusTone.Muted)
    {
        if (target is null || string.IsNullOrWhiteSpace(displayName))
        {
            return new MiniSelectedServer(false, "", "", "—", StatusTone.Muted, false, false,
                "سروری برای اتصال موجود نیست.", title ?? "سروری انتخاب نشده", titleTone);
        }
        ServerHealthRecord? record = null;
        if (records is not null && !string.IsNullOrEmpty(target.Key))
        {
            records.TryGetValue(target.Key, out record);
        }
        var (latencyText, tone) = DescribeLatency(record, nowUtc);
        string country = ServerNaming.CountryCode(target.Region);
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
            toolTip,
            title ?? "",
            titleTone,
            target.RegionId ?? "",
            target.Server.Ip ?? "",
            target.Server.Cn ?? "");
    }

    public static MiniFavoriteSlot EmptyFavoriteSlot(int index)
    {
        return new MiniFavoriteSlot(
            index, "", true, true, "", "", "+", StatusTone.Muted, "", "", "",
            "جایگاه خالی — برای افزودن سرور کلیک کنید");
    }

    public static List<MiniFavoriteSlot> BuildEmptyFavoriteSlots()
    {
        var result = new List<MiniFavoriteSlot>(MainLogic.HomeFavoriteSlotCount);
        for (int i = 0; i < MainLogic.HomeFavoriteSlotCount; i++) result.Add(EmptyFavoriteSlot(i));
        return result;
    }

    public static List<MiniFavoriteSlot> NormalizeFavoriteSlots(IReadOnlyList<MiniFavoriteSlot>? slots)
    {
        var result = new List<MiniFavoriteSlot>(MainLogic.HomeFavoriteSlotCount);
        for (int i = 0; i < MainLogic.HomeFavoriteSlotCount; i++)
        {
            if (slots is not null && i < slots.Count && slots[i] is not null)
            {
                result.Add(slots[i] with { Index = i });
            }
            else
            {
                result.Add(EmptyFavoriteSlot(i));
            }
        }
        return result;
    }

    public static List<MiniFavoriteSlot> FavoriteSlotsFromTiles(IReadOnlyList<MiniServerTile>? tiles)
    {
        var result = new List<MiniFavoriteSlot>(MainLogic.HomeFavoriteSlotCount);
        for (int i = 0; i < MainLogic.HomeFavoriteSlotCount; i++)
        {
            if (tiles is not null && i < tiles.Count && tiles[i] is not null)
            {
                var tile = tiles[i];
                result.Add(new MiniFavoriteSlot(
                    i,
                    MainLogic.FavoriteKey(tile.RegionId, tile.ServerCn),
                    false,
                    true,
                    tile.CountryCode,
                    tile.Name,
                    tile.LatencyShortText,
                    tile.LatencyTone,
                    tile.RegionId,
                    tile.ServerIp,
                    tile.ServerCn,
                    tile.ToolTip,
                    tile));
            }
            else
            {
                result.Add(EmptyFavoriteSlot(i));
            }
        }
        return result;
    }

    public static List<MiniFavoriteSlot> BuildFavoriteSlots(
        IEnumerable<ServerTarget> targets,
        IEnumerable<string>? slotKeys,
        Func<ServerTarget, string> displayNameFor,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset nowUtc,
        string? selectedKey)
    {
        var all = targets?.ToList() ?? new List<ServerTarget>();
        var keys = MainLogic.NormalizeHomeFavoriteSlots(slotKeys, null);
        var result = new List<MiniFavoriteSlot>(MainLogic.HomeFavoriteSlotCount);
        for (int i = 0; i < MainLogic.HomeFavoriteSlotCount; i++)
        {
            string key = i < keys.Count ? keys[i] : "";
            if (key.Length == 0)
            {
                result.Add(EmptyFavoriteSlot(i));
                continue;
            }
            var target = MainLogic.ResolveFavoriteTarget(all, key);
            if (target is not null)
            {
                string name = displayNameFor is null ? "" : (displayNameFor(target) ?? "");
                if (name.Length == 0) name = ServerNaming.SingleName(target);
                string canonicalKey = MainLogic.FavoriteKey(target);
                if (canonicalKey.Length == 0) canonicalKey = key;
                var tile = BuildTile(target, name, records, nowUtc, selectedKey);
                result.Add(new MiniFavoriteSlot(
                    i, canonicalKey, false, true, tile.CountryCode, tile.Name, tile.LatencyShortText,
                    tile.LatencyTone, tile.RegionId, tile.ServerIp, tile.ServerCn, tile.ToolTip, tile));
                continue;
            }
            DescribeMissingFavorite(key, out var regionId, out var cn, out var displayName, out var countryCode, out var toolTip);
            result.Add(new MiniFavoriteSlot(
                i, key, false, false, countryCode, MainLogic.Ltr(displayName), "—",
                StatusTone.Muted, regionId, "", cn, toolTip));
        }
        return result;
    }

    public static List<MiniFavoriteChoice> BuildFavoriteChoices(
        IEnumerable<ServerTarget> targets,
        IEnumerable<string>? favorites,
        Func<ServerTarget, string> displayNameFor,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset nowUtc)
    {
        var all = targets?.ToList() ?? new List<ServerTarget>();
        var result = new List<MiniFavoriteChoice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in favorites ?? Array.Empty<string>())
        {
            var key = (raw ?? "").Trim();
            if (key.Length == 0 || !seen.Add(key)) continue;
            var target = MainLogic.ResolveFavoriteTarget(all, key);
            if (target is not null)
            {
                string name = displayNameFor is null ? "" : (displayNameFor(target) ?? "");
                if (name.Length == 0) name = ServerNaming.SingleName(target);
                var tile = BuildTile(target, name, records, nowUtc, null);
                string persian = MainLogic.CountryDisplayName(tile.CountryCode);
                string search = string.Join(" ", new[] { tile.Name, persian, tile.CountryCode, key });
                result.Add(new MiniFavoriteChoice(
                    key, tile.Name, tile.CountryCode, tile.LatencyText, tile.LatencyTone, true, search));
                continue;
            }
            DescribeMissingFavorite(key, out _, out var cn, out var displayName, out var countryCode, out var toolTip);
            string missingPersian = MainLogic.CountryDisplayName(countryCode);
            string missingSearch = string.Join(" ", new[]
            {
                MainLogic.Ltr(displayName), missingPersian, countryCode, key, cn, toolTip,
            });
            result.Add(new MiniFavoriteChoice(
                key, MainLogic.Ltr(displayName), countryCode, "—", StatusTone.Muted, false, missingSearch));
        }
        return result;
    }

    public static List<MiniFavoriteChoice> FilterFavoriteChoices(IEnumerable<MiniFavoriteChoice>? choices, string? query)
    {
        var list = choices?.ToList() ?? new List<MiniFavoriteChoice>();
        var term = (query ?? "").Trim();
        if (term.Length == 0) return list;
        return list.Where(c =>
                c.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.Key.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static void DescribeMissingFavorite(
        string key,
        out string regionId,
        out string cn,
        out string displayName,
        out string countryCode,
        out string toolTip)
    {
        var info = ServerNaming.ResolveFavoriteInfo(key);
        regionId = info.RegionId;
        cn = info.ServerCn;
        displayName = info.DisplayName;
        countryCode = info.CountryCode;
        if (regionId.Length == 0)
        {
            if (MainLogic.TryParseStableFavoriteKey(key, out var stableRegion, out _, out _))
            {
                regionId = stableRegion;
            }
            else if (MainLogic.TryParseFavoriteKey(key, out var parsedRegion, out var parsedCn))
            {
                regionId = parsedRegion;
                cn = parsedCn;
            }
            else
            {
                regionId = key.Trim();
            }
        }
        if (displayName.Length == 0)
        {
            displayName = cn.Length > 0 ? cn : MainLogic.CleanRegionName(regionId);
        }
        if (countryCode.Length == 0)
        {
            countryCode = MainLogic.CountryCodeForRegionId(regionId);
        }
        string persian = countryCode.Length > 0 ? MainLogic.CountryDisplayName(countryCode) : "";
        string label = persian.Length > 0 && !string.Equals(persian, countryCode, StringComparison.OrdinalIgnoreCase)
            ? persian + " · " + MainLogic.Ltr(displayName)
            : MainLogic.Ltr(displayName);
        toolTip = label + " — در فهرست فعلی سرورها موجود نیست؛ ممکن است سرور در PIA جابه جا یا حذف شده باشد. برای انتخاب جایگزین راست کلیک کنید";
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

    public static (string PublicIp, string VpnIp) SelectIpAddresses(PiaState? state, bool connected, string? currentPublicIp)
    {
        if (!connected)
        {
            return ((currentPublicIp ?? "").Trim(), "");
        }
        string baseline = (state?.BaselinePublicIp ?? "").Trim();
        string exit = (state?.ExitPublicIp ?? "").Trim();
        if (baseline.Length > 0 && exit.Length > 0 &&
            string.Equals(baseline, exit, StringComparison.OrdinalIgnoreCase))
        {
            exit = "";
        }
        return (baseline, exit);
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

/// <summary>Shows the embedded high-resolution country flag PNG for a country code binding.</summary>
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
