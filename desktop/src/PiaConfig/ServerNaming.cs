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
    private static readonly object NumberCacheLock = new();
    private static readonly Dictionary<string, int> NumberByRegionIp = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, int> NumberByRegionCn = new(StringComparer.OrdinalIgnoreCase);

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

        var assigned = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var displayNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in pending.GroupBy(p => p.GroupKey, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = group
                .OrderBy(p => (p.Target.RegionId ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => IpSortKey(p.Target))
                .ThenBy(p => (p.Target.Server.Cn ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Target.Key ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();
            var chosen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var used = new HashSet<int>();
            foreach (var item in ordered)
            {
                if (TryGetCachedNumber(item.Target, out int cached) && cached > 0 && used.Add(cached))
                {
                    chosen[item.Target.Key] = cached;
                }
            }
            int next = 1;
            foreach (var item in ordered)
            {
                if (chosen.ContainsKey(item.Target.Key)) continue;
                while (used.Contains(next)) next++;
                chosen[item.Target.Key] = next;
                used.Add(next);
            }
            bool numbered = ordered.Count > 1;
            foreach (var item in ordered)
            {
                int number = chosen[item.Target.Key];
                assigned[item.Target.Key] = number;
                displayNumbers[item.Target.Key] = numbered ? number : 0;
                StoreCachedNumber(item.Target, number);
            }
        }

        var result = new Dictionary<string, NameInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in pending)
        {
            int number = displayNumbers.TryGetValue(item.Target.Key, out var n) ? n : 0;
            if (!assigned.ContainsKey(item.Target.Key)) assigned[item.Target.Key] = 1;
            string text = item.Country;
            if (item.City.Length > 0) text += " - " + item.City;
            if (number > 0) text += " " + number.ToString(CultureInfo.InvariantCulture);
            if (item.Streaming) text += StreamingSuffix;
            result[item.Target.Key] = new NameInfo(item.Country, item.City, number, item.Streaming, text, item.GroupKey);
        }
        return result;
    }

    public static int StableNumberFor(ServerTarget target)
    {
        if (target is null) return 0;
        if (TryGetCachedNumber(target, out int cached) && cached > 0) return cached;
        try
        {
            var region = target.Region;
            if (region is null || region.AwgServers.Count == 0) return 0;
            string ip = (target.Server.Ip ?? "").Trim();
            string cn = (target.Server.Cn ?? "").Trim();
            bool member = region.AwgServers.Any(server =>
                string.Equals((server.Ip ?? "").Trim(), ip, StringComparison.OrdinalIgnoreCase) &&
                string.Equals((server.Cn ?? "").Trim(), cn, StringComparison.OrdinalIgnoreCase));
            if (!member) return 0;
            var siblings = region.AwgServers
                .Select(server => new ServerTarget { Region = region, Server = server })
                .ToList();
            Describe(siblings);
            if (TryGetCachedNumber(target, out cached) && cached > 0) return cached;
        }
        catch
        {
        }
        return 0;
    }

    public static void ResetNumberCache()
    {
        lock (NumberCacheLock)
        {
            NumberByRegionIp.Clear();
            NumberByRegionCn.Clear();
        }
    }

    private static string IpKey(string regionId, string ip) => (regionId ?? "").Trim() + "|" + (ip ?? "").Trim();
    private static string CnKey(string regionId, string cn) => (regionId ?? "").Trim() + "|" + (cn ?? "").Trim();

    private static bool TryGetCachedNumber(ServerTarget target, out int number)
    {
        number = 0;
        if (target is null) return false;
        string region = target.RegionId ?? "";
        string ip = target.Server.Ip ?? "";
        string cn = target.Server.Cn ?? "";
        lock (NumberCacheLock)
        {
            if (ip.Length > 0 && NumberByRegionIp.TryGetValue(IpKey(region, ip), out number)) return true;
            if (cn.Length > 0 && NumberByRegionCn.TryGetValue(CnKey(region, cn), out number)) return true;
        }
        number = 0;
        return false;
    }

    private static void StoreCachedNumber(ServerTarget target, int number)
    {
        if (target is null || number <= 0) return;
        string region = target.RegionId ?? "";
        string ip = target.Server.Ip ?? "";
        string cn = target.Server.Cn ?? "";
        lock (NumberCacheLock)
        {
            if (ip.Length > 0) NumberByRegionIp[IpKey(region, ip)] = number;
            if (cn.Length > 0) NumberByRegionCn[CnKey(region, cn)] = number;
        }
    }

    private static long IpSortKey(ServerTarget target)
    {
        if (!System.Net.IPAddress.TryParse(target.Server.Ip, out var ip)) return long.MaxValue;
        var bytes = ip.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return ((long)bytes[0] << 24) | ((long)bytes[1] << 16) | ((long)bytes[2] << 8) | bytes[3];
        }
        return long.MaxValue - 1;
    }

    public static string SingleName(ServerTarget target)
    {
        var names = BuildNames(new[] { target });
        return names.TryGetValue(target.Key, out var name) ? name : CountryName(target.Region);
    }

    // --- cache-backed lookups for tray/tooltip/menu/status, using the last good server list ---

    public sealed record ResolvedServerFavorite(
        string Key,
        string RegionId,
        string ServerIp,
        string ServerCn,
        string DisplayName,
        string CountryCode);

    private sealed class Snapshot
    {
        public readonly Dictionary<string, string> ByFavoriteKey = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ByRegionIp = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> ByRegion = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> CountryByRegion = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> CountryCodeByRegion = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, ResolvedServerFavorite> ByStableKey = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, ResolvedServerFavorite> ByLegacyKey = new(StringComparer.OrdinalIgnoreCase);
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
                    var countryCode = CountryCode(target.Region);
                    if (countryCode.Length == 0) countryCode = MainLogic.CountryCodeForRegionId(regionId);
                    var stableKey = MainLogic.FavoriteKey(target);
                    var resolved = new ResolvedServerFavorite(stableKey, regionId, ip, cn, info.DisplayName, countryCode);
                    snap.ByStableKey[stableKey] = resolved;
                    if (cn.Length > 0)
                    {
                        var legacyKey = MainLogic.FavoriteKey(regionId, cn);
                        snap.ByFavoriteKey[legacyKey] = info.DisplayName;
                        snap.ByLegacyKey[legacyKey] = resolved;
                    }
                    if (ip.Length > 0) snap.ByRegionIp[regionId + "|" + ip] = info.DisplayName;
                    if (regionId.Length > 0 && !snap.ByRegion.ContainsKey(regionId)) snap.ByRegion[regionId] = info.DisplayName;
                    if (regionId.Length > 0)
                    {
                        snap.CountryByRegion[regionId] = info.Country;
                        if (!snap.CountryCodeByRegion.ContainsKey(regionId)) snap.CountryCodeByRegion[regionId] = countryCode;
                    }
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

    /// <summary>Country code taken from the server-list country field, with a safe name-based fallback.</summary>
    public static string CountryCode(RegionInfo? region)
    {
        var code = (region?.Country ?? "").Trim().ToUpperInvariant();
        if (code.Length > 0) return code;
        return MainLogic.CountryCodeForRegionId(region?.Id);
    }

    /// <summary>Country code taken from the server-list country field, with a safe name-based fallback.</summary>
    public static string ResolveCountryCode(string? regionId)
    {
        var region = (regionId ?? "").Trim();
        if (region.Length == 0) return "";
        var snap = GetSnapshot();
        if (snap.CountryCodeByRegion.TryGetValue(region, out var code) && code.Length > 0) return code;
        return MainLogic.CountryCodeForRegionId(region);
    }

    public static ResolvedServerFavorite ResolveFavoriteInfo(string? favoriteKey)
    {
        var key = (favoriteKey ?? "").Trim();
        if (key.Length == 0)
        {
            return new ResolvedServerFavorite("", "", "", "", "", "");
        }
        var snap = GetSnapshot();
        if (snap.ByStableKey.TryGetValue(key, out var byStable)) return byStable;
        if (snap.ByLegacyKey.TryGetValue(key, out var byLegacy)) return byLegacy;
        string region = "";
        string city = "";
        int number = 1;
        string cn = "";
        string displayName = "";
        if (MainLogic.TryParseStableFavoriteKey(key, out var parsedRegion, out var parsedCity, out var parsedNumber))
        {
            region = parsedRegion;
            city = parsedCity;
            number = parsedNumber;
            string countryCode = ResolveCountryCode(region);
            string countryName = countryCode.Length > 0 ? MainLogic.CountryEnglishName(countryCode) : "";
            if (countryName.Length == 0) countryName = MainLogic.CleanRegionName(region);
            displayName = countryName;
            if (city.Length > 0) displayName += " - " + city;
            if (number > 0) displayName += " " + number.ToString(CultureInfo.InvariantCulture);
            if (displayName.Trim().Length == 0) displayName = key;
            return new ResolvedServerFavorite(key, region, "", "", displayName, countryCode);
        }
        if (MainLogic.TryParseFavoriteKey(key, out var legacyRegion, out var legacyCn))
        {
            region = legacyRegion;
            cn = legacyCn;
            displayName = ResolveDisplayName(region, "", cn);
            if (displayName.Length == 0) displayName = ResolveRegionName(region);
        }
        else
        {
            region = key;
            displayName = ResolveRegionName(region);
        }
        if (displayName.Length == 0) displayName = MainLogic.CleanRegionName(region);
        return new ResolvedServerFavorite(key, region, "", cn, displayName, ResolveCountryCode(region));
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
        bool streaming = IsStreamingRegionId(region);
        var snap = GetSnapshot();
        if (snap.ByRegion.TryGetValue(region, out var full) && !string.IsNullOrWhiteSpace(full))
        {
            return streaming && !full.EndsWith(StreamingSuffix, StringComparison.OrdinalIgnoreCase)
                ? full + StreamingSuffix
                : full;
        }
        string readableId = StripStreamingIdSuffix(region);
        string readable = MainLogic.CleanRegionName(readableId);
        if (readable.Length == 0) readable = MainLogic.CleanRegionName(region);
        if (readable.Length == 0) return "";
        string code = ResolveCountryCode(region);
        string country = code.Length > 0 ? MainLogic.CountryEnglishName(code) : "";
        string[] words = readable.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string city = readable;
        if (words.Length == 1 && words[0].Length <= 3) city = "";
        else if (words.Length > 1 && words[0].Length <= 3) city = string.Join(" ", words.Skip(1));
        string result;
        if (country.Length > 0)
        {
            if (city.Length == 0 || string.Equals(city, country, StringComparison.OrdinalIgnoreCase))
            {
                result = country;
            }
            else
            {
                result = country + " - " + city;
            }
        }
        else
        {
            result = readable;
        }
        return streaming ? result + StreamingSuffix : result;
    }

    private static bool IsStreamingRegionId(string regionId)
    {
        var id = (regionId ?? "").Trim();
        return id.EndsWith("-so", StringComparison.OrdinalIgnoreCase) ||
               id.EndsWith("_so", StringComparison.OrdinalIgnoreCase) ||
               id.EndsWith("-streaming", StringComparison.OrdinalIgnoreCase) ||
               id.EndsWith("_streaming", StringComparison.OrdinalIgnoreCase) ||
               id.Contains("streaming", StringComparison.OrdinalIgnoreCase);
    }

    private static string StripStreamingIdSuffix(string regionId)
    {
        var id = (regionId ?? "").Trim();
        foreach (string suffix in new[] { "-streaming", "_streaming", "-so", "_so" })
        {
            if (id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && id.Length > suffix.Length)
            {
                return id.Substring(0, id.Length - suffix.Length);
            }
        }
        return id;
    }
}
