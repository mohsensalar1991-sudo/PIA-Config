namespace PiaConfig;

public enum TunnelMonitorVerdict { Healthy, ProbeFailedTunnelAlive, ProbeFailedUnknown, DeadServer }

/// <summary>Pure tunnel-monitor decisions, kept separate so they can be unit tested.</summary>
public static class TunnelLogic
{
    public const int DeadServerFailureThreshold = 3;
    public static readonly TimeSpan DeadServerObservationWindow = TimeSpan.FromSeconds(12);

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

    public static bool HasRecentHandshake(TunnelStats? stats, DateTimeOffset nowUtc, TimeSpan maxAge)
    {
        if (stats is null || !stats.Available || stats.LastHandshakeUtc is null) return false;
        var age = nowUtc - stats.LastHandshakeUtc.Value;
        return age >= TimeSpan.FromSeconds(-5) && age <= maxAge;
    }

    public static long? NextRxBaseline(TunnelStats? stats)
    {
        if (stats is null || !stats.Available) return null;
        return Math.Max(0, stats.RxBytes);
    }

    public static bool HasDataProgress(TunnelStats? stats, long? baselineRx)
    {
        if (stats is null || !stats.Available || baselineRx is null) return false;
        // Only received bytes prove that the remote peer is alive. WireGuard tx_bytes keeps
        // growing even when the server is dead because local packets are still encrypted and sent.
        return stats.RxBytes > baselineRx.Value;
    }

    /// <summary>
    /// A public-IP probe failure alone must not tear down a tunnel. When the probe fails, a working
    /// data path or fresh tunnel handshake/received data keeps the tunnel; a dead server has neither.
    /// </summary>
    public static bool ShouldAcceptConnectAsUnverified(TunnelStats? stats, DateTimeOffset startedAtUtc, bool dataPathOk)
    {
        if (stats is not null && stats.Available)
        {
            if (stats.LastHandshakeUtc is null || stats.LastHandshakeUtc.Value < startedAtUtc.AddSeconds(-2)) return false;
            return stats.RxBytes > 0 || dataPathOk;
        }
        return dataPathOk;
    }

    public static TunnelMonitorVerdict EvaluateMonitorHealth(
        bool publicIpHealthy,
        bool dataPathAlive,
        TunnelStats? stats,
        DateTimeOffset nowUtc,
        DateTimeOffset? failureSinceUtc,
        long? baselineRxBytes,
        int consecutiveProbeFailures)
    {
        if (publicIpHealthy) return TunnelMonitorVerdict.Healthy;
        if (dataPathAlive) return TunnelMonitorVerdict.ProbeFailedTunnelAlive;
        if (HasDataProgress(stats, baselineRxBytes)) return TunnelMonitorVerdict.ProbeFailedTunnelAlive;
        if (stats is not null && stats.Available && stats.LastHandshakeUtc is not null &&
            failureSinceUtc.HasValue && stats.LastHandshakeUtc.Value > failureSinceUtc.Value &&
            nowUtc - stats.LastHandshakeUtc.Value <= TimeSpan.FromSeconds(15))
        {
            return TunnelMonitorVerdict.ProbeFailedTunnelAlive;
        }
        bool observedLongEnough = failureSinceUtc.HasValue && nowUtc - failureSinceUtc.Value >= DeadServerObservationWindow;
        if (consecutiveProbeFailures >= DeadServerFailureThreshold && observedLongEnough) return TunnelMonitorVerdict.DeadServer;
        return TunnelMonitorVerdict.ProbeFailedUnknown;
    }

    /// <summary>
    /// Picks up to <paramref name="max"/> connection candidates from a region, preferring servers
    /// other than the excluded ones (for example the server that just died). Falls back to all
    /// servers when the region has no other server.
    /// </summary>
    public static List<ServerEntry> SelectConnectCandidates(
        IReadOnlyList<ServerEntry> servers, IReadOnlyCollection<string>? excludeServerIps, int max = 3, string? preferredServerIp = null)
    {
        if (servers.Count == 0 || max <= 0) return new List<ServerEntry>();
        var excluded = new HashSet<string>(
            (excludeServerIps ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var result = new List<ServerEntry>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(preferredServerIp))
        {
            var wanted = preferredServerIp.Trim();
            var preferred = servers.FirstOrDefault(s => string.Equals(s.Ip, wanted, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null && !excluded.Contains(preferred.Ip) && added.Add(preferred.Ip))
            {
                result.Add(preferred);
            }
        }
        foreach (var server in servers)
        {
            if (result.Count >= max) break;
            if (excluded.Contains(server.Ip)) continue;
            if (added.Add(server.Ip)) result.Add(server);
        }
        if (result.Count < max)
        {
            // Try the other servers first; use excluded ones only as a last resort.
            foreach (var server in servers)
            {
                if (result.Count >= max) break;
                if (!excluded.Contains(server.Ip)) continue;
                if (added.Add(server.Ip)) result.Add(server);
            }
        }
        return result.Take(max).ToList();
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

    /// <summary>
    /// Final monitor decision after re-checking the tunnel state while holding the tunnel operation
    /// mutex. A transient snapshot taken in the middle of an external CLI disconnect can look like a
    /// lost tunnel (service stopped while state.json still says connected); deferring when the
    /// operation mutex is busy and trusting the re-checked status prevents an unwanted reconnect.
    /// </summary>
    public static MonitorLossDecision DecideMonitorLossAfterRecheck(bool operationBusy, QuickStatus? verifiedStatus)
    {
        if (operationBusy || verifiedStatus is null) return MonitorLossDecision.WaitForOperation;
        if (verifiedStatus.Connected) return MonitorLossDecision.StillConnected;
        return ShouldReconnectAfterLoss(verifiedStatus)
            ? MonitorLossDecision.Reconnect
            : MonitorLossDecision.ExternalDisconnect;
    }
}

public enum MonitorLossDecision
{
    WaitForOperation,
    Reconnect,
    ExternalDisconnect,
    StillConnected,
}

/// <summary>
/// Stateful probe-failure tracker used by the tray monitor. It keeps the failure window and
/// compares every check against the previous stats check (not the first failure), and leaves the
/// baseline unknown (null) when UAPI stats were unavailable.
/// </summary>
public sealed class MonitorProbeTracker
{
    public int ConsecutiveFailures { get; private set; }
    public DateTimeOffset? FailureSinceUtc { get; private set; }
    public long? PreviousRxBytes { get; private set; }

    public void Reset()
    {
        ConsecutiveFailures = 0;
        FailureSinceUtc = null;
        PreviousRxBytes = null;
    }

    public TunnelMonitorVerdict OnProbeFailed(bool dataPathAlive, TunnelStats? stats, DateTimeOffset nowUtc)
    {
        ConsecutiveFailures++;
        if (!FailureSinceUtc.HasValue) FailureSinceUtc = nowUtc;
        var verdict = TunnelLogic.EvaluateMonitorHealth(
            false, dataPathAlive, stats, nowUtc, FailureSinceUtc, PreviousRxBytes, ConsecutiveFailures);
        PreviousRxBytes = TunnelLogic.NextRxBaseline(stats);
        if (verdict == TunnelMonitorVerdict.ProbeFailedTunnelAlive)
        {
            // The tunnel proved alive during this check (active data path, rx progress or a fresh
            // handshake): clear the failure streak and its start time. Keep the rx baseline from
            // this check so the next failure still compares against the previous check.
            ConsecutiveFailures = 0;
            FailureSinceUtc = null;
        }
        return verdict;
    }
}
