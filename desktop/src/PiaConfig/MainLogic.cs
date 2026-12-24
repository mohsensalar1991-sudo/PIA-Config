using System.Globalization;
using System.Linq;

namespace PiaConfig;

/// <summary>Pure main-window logic (search, filter, favorites), unit tested without UI.</summary>
public static class MainLogic
{
    public static string FormatLastUpdated(DateTimeOffset? fetchedAtUtc)
    {
        if (fetchedAtUtc is null) return "نامشخص";
        return fetchedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    public static List<RegionInfo> FilterRegions(
        IEnumerable<RegionInfo> regions,
        string? search,
        bool favoritesOnly,
        IReadOnlyCollection<string> favorites)
    {
        var favSet = new HashSet<string>(favorites ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var term = (search ?? "").Trim();
        var result = new List<RegionInfo>();
        foreach (var region in regions)
        {
            if (region.AwgServers.Count == 0) continue;
            if (favoritesOnly && !favSet.Contains(region.Id)) continue;
            if (term.Length > 0)
            {
                bool match = Contains(region.Id, term) || Contains(region.Name, term) || Contains(region.Country, term);
                if (!match) continue;
            }
            result.Add(region);
        }
        return result;
    }

    public static List<ServerTarget> FilterServerTargets(
        IEnumerable<ServerTarget> targets,
        string? search,
        bool favoritesOnly,
        IReadOnlyCollection<string> favorites)
    {
        var favSet = new HashSet<string>(favorites ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var term = (search ?? "").Trim();
        var result = new List<ServerTarget>();
        foreach (var target in targets)
        {
            if (favoritesOnly && !favSet.Contains(target.RegionId)) continue;
            if (term.Length > 0)
            {
                bool match = Contains(target.RegionId, term) || Contains(target.RegionName, term) ||
                             Contains(target.Country, term) || Contains(target.Server.Ip, term) ||
                             Contains(target.Server.Cn, term);
                if (!match) continue;
            }
            result.Add(target);
        }
        return result;
    }

    public static bool MatchesConnectedServer(ServerTarget target, QuickStatus status)
    {
        if (!status.Connected) return false;
        if (!string.Equals(target.RegionId, status.Region, StringComparison.OrdinalIgnoreCase)) return false;
        if (string.IsNullOrEmpty(status.ServerIp)) return false;
        return string.Equals(target.Server.Ip, status.ServerIp, StringComparison.OrdinalIgnoreCase);
    }

    public static bool ToggleFavorite(UiSettings settings, string regionId)
    {
        if (settings.Favorites is null) settings.Favorites = new List<string>();
        int idx = settings.Favorites.FindIndex(f => string.Equals(f, regionId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            settings.Favorites.RemoveAt(idx);
            return false;
        }
        settings.Favorites.Add(regionId);
        return true;
    }

    public static bool IsFavorite(UiSettings settings, string regionId)
    {
        return settings.Favorites.Any(f => string.Equals(f, regionId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Contains(string value, string term)
    {
        return value.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}
