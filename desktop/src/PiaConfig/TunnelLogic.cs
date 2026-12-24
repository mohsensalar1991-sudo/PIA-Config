namespace PiaConfig;

/// <summary>Pure tunnel-monitor decisions, kept separate so they can be unit tested.</summary>
public static class TunnelLogic
{
    /// <summary>
    /// True when an HTTP probe through the default route is going through the tunnel:
    /// we got an IP, it is not the pre-connect baseline IP, and it matches the recorded exit IP
    /// when one is known.
    /// </summary>
    public static bool IsTunnelHealthy(string? currentPublicIp, string? baselinePublicIp, string? exitPublicIp)
    {
        if (string.IsNullOrWhiteSpace(currentPublicIp)) return false;
        var cur = currentPublicIp.Trim();
        if (!string.IsNullOrWhiteSpace(baselinePublicIp) &&
            string.Equals(cur, baselinePublicIp.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (!string.IsNullOrWhiteSpace(exitPublicIp) &&
            !string.Equals(cur, exitPublicIp.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Picks up to <paramref name="max"/> connection candidates from a region, preferring servers
    /// other than the excluded ones (for example the server that just died). Falls back to all
    /// servers when the region has no other server.
    /// </summary>
    public static List<ServerEntry> SelectConnectCandidates(
        IReadOnlyList<ServerEntry> servers, IReadOnlyCollection<string>? excludeServerIps, int max = 3)
    {
        if (servers.Count == 0 || max <= 0) return new List<ServerEntry>();
        if (excludeServerIps is null || excludeServerIps.Count == 0)
        {
            return servers.Take(max).ToList();
        }
        var excluded = new HashSet<string>(
            excludeServerIps.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var preferred = servers.Where(s => !excluded.Contains(s.Ip)).Take(max).ToList();
        if (preferred.Count < max)
        {
            // Try the other servers first; use the excluded one only as a last resort.
            preferred.AddRange(servers.Where(s => excluded.Contains(s.Ip)).Take(max - preferred.Count));
        }
        return preferred;
    }

    public static string PickReconnectRegion(string statusRegion, string lastRegion)
    {
        if (!string.IsNullOrWhiteSpace(statusRegion)) return statusRegion.Trim();
        return string.IsNullOrWhiteSpace(lastRegion) ? "" : lastRegion.Trim();
    }

    /// <summary>
    /// True when a previously connected tunnel was lost (the state file still records a connected
    /// session but the service/adapter is no longer connected). A clean external disconnect deletes
    /// the state file and must not trigger an automatic reconnect.
    /// </summary>
    public static bool ShouldReconnectAfterLoss(QuickStatus status)
    {
        return status.StateExists &&
               string.Equals(status.StateStatus, "connected", StringComparison.OrdinalIgnoreCase);
    }
}
