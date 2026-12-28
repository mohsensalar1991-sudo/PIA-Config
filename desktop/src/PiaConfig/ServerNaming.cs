using System.Globalization;
using System.Text.RegularExpressions;

namespace PiaConfig;

/// <summary>
/// Display names for PIA AWG servers: "Country - City N - Stream+".
/// City is only taken from reliable sources: the PIA server list name/id, documented mappings in
/// this repository, or official PIA location labels listed in <see cref="RegionCityById"/>.
/// Regions without a known city use "Country N" (no guessed city). Numbering is assigned per
/// country/city group in a deterministic order (region id, server CN, IP) so it stays stable
/// across list refreshes and server IP changes.
/// </summary>
public static class ServerNaming
{
    /// <summary>
    /// Documented city/location overrides. Sources:
    /// - tr: PIA Turkey VPN page: virtual VPN server in Istanbul.
    /// - us_california (Los Angeles), us_south_west (Dallas), greenland (Tasiilaq):
    ///   documented PIA server location names.
    /// - us3 (Phoenix), us-newjersey (New Jersey): PIA support server locations guide
    ///   ("US West (Phoenix)", "US East (New Jersey)").
    /// - City-named PIA region ids (nl_amsterdam, yerevan, sofia, santiago, bogota, sanjose,
    ///   zagreb, jakarta, kualalumpur): the PIA server list id itself names the city.
    /// </summary>
    private static readonly Dictionary<string, string> RegionCityById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr"] = "Istanbul",
        ["us_california"] = "Los Angeles",
        ["us_south_west"] = "Dallas",
        ["greenland"] = "Tasiilaq",
        ["us3"] = "Phoenix",
        ["us-newjersey"] = "New Jersey",
        ["nl_amsterdam"] = "Amsterdam",
        ["yerevan"] = "Yerevan",
        ["sofia"] = "Sofia",
        ["santiago"] = "Santiago",
        ["bogota"] = "Bogota",
        ["sanjose"] = "San Jose",
        ["zagreb"] = "Zagreb",
        ["jakarta"] = "Jakarta",
        ["kualalumpur"] = "Kuala Lumpur",
    };

    // Labels that PIA uses in server names but which are not cities (states, provinces, directions).
    private static readonly HashSet<string> NonCityLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "East", "West",
        "Alabama", "Alaska", "Arizona", "Arkansas", "California", "Colorado", "Connecticut", "Delaware",
        "Florida", "Georgia", "Hawaii", "Idaho", "Illinois", "Indiana", "Iowa", "Kansas", "Kentucky",
        "Louisiana", "Maine", "Maryland", "Massachusetts", "Michigan", "Minnesota", "Mississippi",
        "Missouri", "Montana", "Nebraska", "Nevada", "New Hampshire", "New Jersey", "New Mexico",
        "North Carolina", "North Dakota", "Ohio", "Oklahoma", "Oregon", "Pennsylvania", "Rhode Island",
        "South Carolina", "South Dakota", "Tennessee", "Texas", "Utah", "Vermont", "Virginia",
        "Washington", "West Virginia", "Wisconsin", "Wyoming",
        "Ontario", "Quebec", "British Columbia", "Alberta", "Manitoba", "Saskatchewan", "Nova Scotia",
        "New Brunswick", "Newfoundland", "Prince Edward Island",
    };

    private const string StreamingSuffix = " - Stream+";
    private static readonly Regex StreamingNameRegex = new(@"\s*streaming optimized\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public sealed record NameInfo(string Country, string City, int Number, bool Streaming, string DisplayName, string GroupKey);

    public static bool IsStreaming(RegionInfo region)
    {
        var name = region.Name ?? "";
        if (name.Contains("Streaming Optimized", StringComparison.OrdinalIgnoreCase)) return true;
        var id = (region.Id ?? "").Trim();
        return id.EndsWith("-so", StringComparison.OrdinalIgnoreCase) ||
               id.EndsWith("_so", StringComparison.OrdinalIgnoreCase) ||
               id.Contains("streaming", StringComparison.OrdinalIgnoreCase);
    }

    public static string StripStreamingSuffix(string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return "";
        text = StreamingNameRegex.Replace(text, " ");
        if (text.EndsWith(StreamingSuffix, StringComparison.OrdinalIgnoreCase))
        {
            text = text.Substring(0, text.Length - StreamingSuffix.Length);
        }
        return Regex.Replace(text, @"\s+", " ").Trim().TrimEnd('-', '_').Trim();
    }

    public static string CountryName(RegionInfo region)
    {
        var code = (region.Country ?? "").Trim().ToUpperInvariant();
        if (code.Length > 0)
        {
            var name = MainLogic.CountryEnglishName(code);
            if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name, code, StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }
        var fromName = StripStreamingSuffix(region.Name);
        if (fromName.Length > 0) return fromName;
        var id = (region.Id ?? "").Trim();
        return id.Length > 0 ? MainLogic.CleanRegionName(id) : code;
    }

    public static string CityName(RegionInfo region)
    {
        var id = (region.Id ?? "").Trim();
        if (id.Length > 0 && RegionCityById.TryGetValue(id, out var mapped)) return mapped;

        var name = StripStreamingSuffix(region.Name);
        if (name.Length == 0)
        {
            var idCity = RegionCityById.TryGetValue(id, out var byId) ? byId : "";
            return idCity;
        }
        var countryCode = (region.Country ?? "").Trim();
        var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var remainder = name;
        if (tokens.Length >= 1)
        {
            var first = tokens[0];
            bool prefixIsCode = string.Equals(first, countryCode, StringComparison.OrdinalIgnoreCase) ||
                                (string.Equals(countryCode, "GB", StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(first, "UK", StringComparison.OrdinalIgnoreCase));
            if (prefixIsCode)
            {
                remainder = tokens.Length >= 2 ? string.Join(" ", tokens.Skip(1)).Trim() : "";
            }
        }
        if (remainder.Length == 0) return "";
        if (string.Equals(remainder, CountryName(region), StringComparison.OrdinalIgnoreCase)) return "";
        if (NonCityLabels.Contains(remainder)) return "";
        return remainder;
    }

    public static string GroupKey(RegionInfo region, string city)
    {
        var code = (region.Country ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) code = CountryName(region).ToUpperInvariant();
        return city.Length > 0
            ? "city|" + code + "|" + city.ToLowerInvariant()
            : "country|" + code;
    }

    /// <summary>Builds display names for all targets. Order of the input never affects numbering.</summary>
    public static Dictionary<string, string> BuildNames(IEnumerable<ServerTarget> targets)
    {
        var infos = Describe(targets);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in infos) result[kv.Key] = kv.Value.DisplayName;
        return result;
    }

    public static Dictionary<string, NameInfo> Describe(IEnumerable<ServerTarget> targets)
    {
        var list = targets.ToList();
        var pending = new List<(ServerTarget Target, string Country, string City, bool Streaming, string GroupKey)>();
        foreach (var target in list)
        {
            var region = target.Region ?? new RegionInfo();
            var country = CountryName(region);
            var city = CityName(region);
            var streaming = IsStreaming(region);
            var group = GroupKey(region, city);
            pending.Add((target, country, city, streaming, group));
        }

        var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in pending.GroupBy(p => p.GroupKey, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = group
                .OrderBy(p => (p.Target.RegionId ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => (p.Target.Server.Cn ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => (p.Target.Server.Ip ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Target.Key ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();
            bool numbered = ordered.Count > 1;
            for (int i = 0; i < ordered.Count; i++)
            {
                numbers[ordered[i].Target.Key] = numbered ? i + 1 : 0;
            }
        }

        var result = new Dictionary<string, NameInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in pending)
        {
            int number = numbers.TryGetValue(item.Target.Key, out var n) ? n : 0;
            string text = item.Country;
            if (item.City.Length > 0) text += " - " + item.City;
            if (number > 0) text += " " + number.ToString(CultureInfo.InvariantCulture);
            if (item.Streaming) text += StreamingSuffix;
            result[item.Target.Key] = new NameInfo(item.Country, item.City, number, item.Streaming, text, item.GroupKey);
        }
        return result;
    }

    public static string SingleName(ServerTarget target)
    {
        var names = BuildNames(new[] { target });
        return names.TryGetValue(target.Key, out var name) ? name : CountryName(target.Region);
    }

    // --- cache-backed lookups for tray/tooltip/menu/status, using the last good server list ---

    private sealed class Snapshot
    {
        public readonly Dictionary<string, string> ByFavoriteKey = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ByRegionIp = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ByRegion = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> CountryByRegion = new(StringComparer.OrdinalIgnoreCase);
        public string Raw = "";
    }

    private static readonly object CacheLock = new();
    private static Snapshot _snapshot = new();
    private static bool _snapshotLoaded;
    private static DateTime _lastSnapshotCheckUtc = DateTime.MinValue;

    public static void InvalidateCache()
    {
        lock (CacheLock)
        {
            _snapshotLoaded = false;
            _lastSnapshotCheckUtc = DateTime.MinValue;
        }
    }

    private static Snapshot GetSnapshot()
    {
        lock (CacheLock)
        {
            var now = DateTime.UtcNow;
            if (_snapshotLoaded && now - _lastSnapshotCheckUtc < TimeSpan.FromSeconds(5)) return _snapshot;
            _lastSnapshotCheckUtc = now;
            try
            {
                var cached = ServerListCache.TryRead();
                if (cached is null)
                {
                    _snapshot = new Snapshot();
                    _snapshotLoaded = true;
                    return _snapshot;
                }
                var raw = cached.Value.Raw ?? "";
                if (_snapshotLoaded && string.Equals(raw, _snapshot.Raw, StringComparison.Ordinal)) return _snapshot;
                var targets = ServerHealthLogic.Flatten(PiaApi.ParseServerList(raw));
                var names = Describe(targets);
                var snap = new Snapshot { Raw = raw };
                foreach (var target in targets)
                {
                    if (!names.TryGetValue(target.Key, out var info)) continue;
                    var regionId = target.RegionId ?? "";
                    var cn = target.Server.Cn ?? "";
                    var ip = target.Server.Ip ?? "";
                    if (cn.Length > 0) snap.ByFavoriteKey[MainLogic.FavoriteKey(regionId, cn)] = info.DisplayName;
                    if (ip.Length > 0) snap.ByRegionIp[regionId + "|" + ip] = info.DisplayName;
                    if (regionId.Length > 0 && !snap.ByRegion.ContainsKey(regionId)) snap.ByRegion[regionId] = info.DisplayName;
                    if (regionId.Length > 0) snap.CountryByRegion[regionId] = info.Country;
                }
                _snapshot = snap;
                _snapshotLoaded = true;
                return _snapshot;
            }
            catch
            {
                _snapshotLoaded = true;
                return _snapshot;
            }
        }
    }

    public static string ResolveDisplayName(string regionId, string serverIp, string serverCn)
    {
        var region = (regionId ?? "").Trim();
        if (region.Length == 0) return "";
        var snap = GetSnapshot();
        if (!string.IsNullOrWhiteSpace(serverCn))
        {
            var favorite = MainLogic.FavoriteKey(region, serverCn);
            if (snap.ByFavoriteKey.TryGetValue(favorite, out var byCn)) return byCn;
        }
        if (!string.IsNullOrWhiteSpace(serverIp))
        {
            var key = region + "|" + serverIp.Trim();
            if (snap.ByRegionIp.TryGetValue(key, out var byIp)) return byIp;
        }
        return "";
    }

    public static string ResolveCountryName(string regionId)
    {
        var region = (regionId ?? "").Trim();
        if (region.Length == 0) return "";
        var snap = GetSnapshot();
        if (snap.CountryByRegion.TryGetValue(region, out var country)) return country;
        return MainLogic.CleanRegionName(region);
    }

    /// <summary>
    /// Readable server name for a region id when only the region is known (for example an event log
    /// line such as region=us_washington_dc). Prefers the cached server-list display name and falls
    /// back to "Country - City" built from known country names, never returning underscores.
    /// </summary>
    public static string ResolveRegionName(string? regionId)
    {
        var region = (regionId ?? "").Trim();
        if (region.Length == 0) return "";
        var snap = GetSnapshot();
        if (snap.ByRegion.TryGetValue(region, out var full) && !string.IsNullOrWhiteSpace(full)) return full;
        string readable = MainLogic.CleanRegionName(region);
        if (readable.Length == 0) return "";
        string code = MainLogic.CountryCodeForRegionId(region);
        string country = code.Length > 0 ? MainLogic.CountryEnglishName(code) : "";
        string[] words = readable.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string city = readable;
        if (words.Length == 1 && words[0].Length <= 3) city = "";
        else if (words.Length > 1 && words[0].Length <= 3) city = string.Join(" ", words.Skip(1));
        if (country.Length > 0)
        {
            if (city.Length == 0 || string.Equals(city, country, StringComparison.OrdinalIgnoreCase))
            {
                return country;
            }
            return country + " - " + city;
        }
        return readable;
    }
}
