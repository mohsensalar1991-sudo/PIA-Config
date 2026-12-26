using System.Globalization;

namespace PiaConfig;

public enum DetachedLivenessVerdict { Skipped, Healthy, FailedCounted, DeadServer }

public sealed class DetachedLivenessInput
{
    public string ConnectionId { get; init; } = "";
    public WatchdogState? PriorState { get; init; }
    public bool PhysicalInternetAvailable { get; init; }
    public bool ActiveDataPathOk { get; init; }
    public TunnelStats Stats { get; init; } = new();
    public DateTimeOffset NowUtc { get; init; }
}

public sealed class DetachedLivenessDecision
{
    public DetachedLivenessVerdict Verdict { get; init; }
    public int NextDeadServerChecks { get; init; }
    public long? NextLastRxBytes { get; init; }
    public DateTimeOffset? NextLastHandshakeUtc { get; init; }
    public DateTimeOffset? NextLastTickUtc { get; init; }
    public bool RunCleanup { get; init; }
    public string Reason { get; init; } = "";
    public string Action { get; init; } = "passive-detached-healthy";
}

/// <summary>
/// Conservative detached-tunnel liveness decisions for the watchdog. A dead server requires an
/// active in-tunnel data-path check failure plus available UAPI stats proving rx did not change
/// and no fresh handshake arrived, for at least three consecutive watchdog ticks. Public IP
/// probes are never part of this decision.
/// </summary>
public static class WatchdogLivenessLogic
{
    public const int DeadServerTickThreshold = 3;
    public static readonly TimeSpan SleepResumeGap = TimeSpan.FromSeconds(150);
    public const int ActiveProbeTimeoutMs = 5000;
    public const int StatsTimeoutMs = 1000;

    public static DetachedLivenessDecision Evaluate(DetachedLivenessInput input)
    {
        var prior = input.PriorState;
        bool sameConnection = prior is not null &&
            string.Equals(prior.ConnectionId, input.ConnectionId, StringComparison.OrdinalIgnoreCase);
        int priorFailures = sameConnection ? Math.Max(0, prior!.DeadServerChecks) : 0;
        long? priorRx = sameConnection ? prior!.LastRxBytes : null;
        DateTimeOffset? priorHandshake = sameConnection ? ParseUtc(prior!.LastHandshakeUtc) : null;
        DateTimeOffset? priorTick = sameConnection
            ? (ParseUtc(prior!.LastLivenessTickUtc) ?? ParseUtc(prior!.UpdatedAtUtc))
            : null;

        long? currentRx = input.Stats.Available ? Math.Max(0, input.Stats.RxBytes) : null;
        DateTimeOffset? currentHandshake = input.Stats.Available ? input.Stats.LastHandshakeUtc : null;

        DetachedLivenessDecision Make(
            DetachedLivenessVerdict verdict,
            int nextChecks,
            long? rx,
            DateTimeOffset? handshake,
            string reason,
            string action)
        {
            return new DetachedLivenessDecision
            {
                Verdict = verdict,
                NextDeadServerChecks = nextChecks,
                NextLastRxBytes = rx,
                NextLastHandshakeUtc = handshake,
                NextLastTickUtc = input.NowUtc,
                RunCleanup = verdict == DetachedLivenessVerdict.DeadServer,
                Reason = reason,
                Action = action,
            };
        }

        if (!input.PhysicalInternetAvailable)
        {
            // The physical link is down: an in-tunnel failure does not prove the server died.
            return Make(DetachedLivenessVerdict.Skipped, 0, currentRx, currentHandshake,
                "physical-internet-down", "passive-detached-physical-down");
        }
        if (priorTick.HasValue && IsResumeGap(priorTick.Value, input.NowUtc))
        {
            // Just resumed from sleep (or the clock moved): settle a fresh baseline and never count.
            return Make(DetachedLivenessVerdict.Skipped, 0, currentRx, currentHandshake,
                "resume-from-sleep", "passive-detached-resume-settle");
        }
        if (input.ActiveDataPathOk)
        {
            return Make(DetachedLivenessVerdict.Healthy, 0, currentRx, currentHandshake,
                "active-check-alive", "passive-detached-healthy");
        }
        if (!input.Stats.Available)
        {
            // Without UAPI stats we cannot prove rx is unchanged and no fresh handshake arrived.
            return Make(DetachedLivenessVerdict.Skipped, 0, null, null,
                "stats-unavailable", "passive-detached-stats-unavailable");
        }
        if (!priorTick.HasValue || priorRx is null)
        {
            // First tick for this connection (or after an indeterminate tick): store baseline only.
            return Make(DetachedLivenessVerdict.Skipped, 0, currentRx, currentHandshake,
                "baseline-required", "passive-detached-baseline");
        }
        if (input.Stats.RxBytes > priorRx.Value)
        {
            return Make(DetachedLivenessVerdict.Healthy, 0, currentRx, currentHandshake,
                "rx-progress", "passive-detached-rx-progress");
        }
        if (input.Stats.RxBytes < priorRx.Value)
        {
            // Counter reset or tunnel recreated since the previous tick: settle a new baseline.
            return Make(DetachedLivenessVerdict.Skipped, 0, currentRx, currentHandshake,
                "rx-reset", "passive-detached-rx-reset");
        }
        if (HasFreshHandshake(priorHandshake, currentHandshake))
        {
            return Make(DetachedLivenessVerdict.Healthy, 0, currentRx, currentHandshake,
                "fresh-handshake", "passive-detached-fresh-handshake");
        }

        int next = priorFailures + 1;
        if (next >= DeadServerTickThreshold)
        {
            return Make(DetachedLivenessVerdict.DeadServer, next, currentRx, currentHandshake,
                "detached-dead-server;third-consecutive-failed-tick", "cleanup-detached-dead-server");
        }
        return Make(DetachedLivenessVerdict.FailedCounted, next, currentRx, currentHandshake,
            "detached-dead-server;failed-tick-" + next.ToString(CultureInfo.InvariantCulture) + "-of-" +
            DeadServerTickThreshold.ToString(CultureInfo.InvariantCulture),
            "detached-dead-server-counted");
    }

    public static bool IsResumeGap(DateTimeOffset priorTickUtc, DateTimeOffset nowUtc)
    {
        var gap = nowUtc - priorTickUtc;
        return gap > SleepResumeGap || gap < TimeSpan.FromSeconds(-30);
    }

    public static bool HasFreshHandshake(DateTimeOffset? previous, DateTimeOffset? current)
    {
        if (!current.HasValue) return false;
        if (!previous.HasValue) return true;
        return current.Value > previous.Value;
    }

    public static DateTimeOffset? ParseUtc(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return parsed.ToUniversalTime();
        }
        return null;
    }

    public static bool AppliesToDetachedTunnel(bool captureOk, bool structuralHealthy, LeaseFileStatus leaseStatus,
        string? leaseMode, bool adoptingThisTick)
    {
        if (!captureOk || !structuralHealthy) return false;
        if (leaseStatus != LeaseFileStatus.Valid) return false;
        if (adoptingThisTick) return false;
        return LeaseModes.IsDetached(leaseMode);
    }

    public static bool IsPhysicalInternetAvailable(SystemState state, int tunnelIfIndex)
    {
        var route = state.DefaultRoute;
        if (route is null || route.IfIndex <= 0) return false;
        if (tunnelIfIndex > 0 && route.IfIndex == tunnelIfIndex) return false;
        var adapter = state.Adapters.FirstOrDefault(a => a.IfIndex == route.IfIndex);
        if (adapter is null) return false;
        return string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase);
    }
}
