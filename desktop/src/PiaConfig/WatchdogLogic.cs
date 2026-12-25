using System.Globalization;

namespace PiaConfig;

public enum OwnerState { Alive, Lost, Unresponsive }

public sealed class LeaseOwnerFacts
{
    public bool ProcessExists { get; init; }
    public bool ProcessStartMatches { get; init; } = true;
    public DateTimeOffset ProcessHeartbeatUtc { get; init; }
    public DateTimeOffset MonitorHeartbeatUtc { get; init; }
}

public sealed class TunnelHealthFacts
{
    public bool CaptureOk { get; init; } = true;
    public bool ServiceExists { get; init; }
    public bool ServiceRunning { get; init; }
    public bool AdapterExists { get; init; }
    public bool AdapterUp { get; init; }
    public int AdapterIfIndex { get; init; }
    public IReadOnlyList<string> Routes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Dns { get; init; } = Array.Empty<string>();
    public bool SessionConfExists { get; init; }
}

public sealed class TunnelHealthResult
{
    public bool Healthy { get; init; }
    public bool Determinate { get; init; } = true;
    public List<string> Reasons { get; init; } = new();
}

public sealed class WatchdogInputs
{
    public LeaseFileStatus LeaseStatus { get; init; } = LeaseFileStatus.Missing;
    public TunnelLease? Lease { get; init; }
    public bool StateFileExists { get; init; }
    public bool SessionConfExists { get; init; }
    public TunnelHealthFacts Health { get; init; } = new();
    public OwnerState Owner { get; init; } = OwnerState.Lost;
    public string WatchdogConnectionId { get; init; } = "";
    public int PreviousUnhealthyChecks { get; init; }
}

public sealed class WatchdogDecision
{
    public bool QuarantineLease { get; init; }
    public bool SkipDestructive { get; init; }
    public bool AdoptDetachedObserved { get; init; }
    public string AdoptReason { get; init; } = "";
    public bool IncrementUnhealthy { get; init; }
    public bool ResetUnhealthy { get; init; }
    public bool RunCleanup { get; init; }
    public bool RemoveTask { get; init; }
    public int NextUnhealthyChecks { get; init; }
    public string CounterKey { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Action { get; init; } = "passive";
}

/// <summary>Pure watchdog decisions: lease ownership, structural tunnel health and two-check cleanup policy.</summary>
public static class WatchdogLogic
{
    public static readonly TimeSpan ProcessHeartbeatStale = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan MonitorHeartbeatStale = TimeSpan.FromSeconds(120);
    public const int CleanupFailureThreshold = 2;
    public const string OrphanCounterKey = "orphan";

    public static OwnerState EvaluateOwner(LeaseOwnerFacts facts, DateTimeOffset nowUtc)
    {
        if (!facts.ProcessExists || !facts.ProcessStartMatches) return OwnerState.Lost;
        if (nowUtc - facts.ProcessHeartbeatUtc > ProcessHeartbeatStale) return OwnerState.Lost;
        if (nowUtc - facts.MonitorHeartbeatUtc > MonitorHeartbeatStale) return OwnerState.Unresponsive;
        return OwnerState.Alive;
    }

    public static TunnelHealthResult EvaluateHealth(TunnelHealthFacts facts)
    {
        var reasons = new List<string>();
        if (!facts.CaptureOk)
        {
            return new TunnelHealthResult { Healthy = false, Determinate = false, Reasons = new List<string> { "capture-failed" } };
        }
        if (!facts.ServiceRunning)
        {
            reasons.Add(facts.ServiceExists ? "service-not-running" : "service-missing");
        }
        if (!facts.AdapterExists)
        {
            reasons.Add("adapter-missing");
        }
        else if (!facts.AdapterUp)
        {
            reasons.Add("adapter-down");
        }
        if (facts.AdapterExists && facts.AdapterUp && facts.AdapterIfIndex > 0)
        {
            if (!HasRouteOnInterface(facts.Routes, "0.0.0.0/1", facts.AdapterIfIndex))
            {
                reasons.Add("route-0.0.0.0/1-missing");
            }
            if (!HasRouteOnInterface(facts.Routes, "128.0.0.0/1", facts.AdapterIfIndex))
            {
                reasons.Add("route-128.0.0.0/1-missing");
            }
            if (!HasDnsOnInterface(facts.Dns, facts.AdapterIfIndex))
            {
                reasons.Add("dns-missing");
            }
        }
        bool healthy = facts.ServiceRunning && facts.AdapterExists && facts.AdapterUp && facts.AdapterIfIndex > 0 && reasons.Count == 0;
        return new TunnelHealthResult { Healthy = healthy, Determinate = true, Reasons = reasons };
    }

    public static bool HasRouteOnInterface(IReadOnlyList<string> routes, string destinationPrefix, int ifIndex)
    {
        foreach (var route in routes)
        {
            var parts = route.Split('|');
            if (parts.Length < 3) continue;
            if (!string.Equals(parts[0].Trim(), destinationPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int idx) && idx == ifIndex)
            {
                return true;
            }
        }
        return false;
    }

    public static bool HasDnsOnInterface(IReadOnlyList<string> dns, int ifIndex)
    {
        foreach (var entry in dns)
        {
            int sep = entry.IndexOf('|');
            if (sep <= 0) continue;
            if (!int.TryParse(entry.Substring(0, sep).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int idx) || idx != ifIndex) continue;
            if (entry.Substring(sep + 1).Trim().Length > 0) return true;
        }
        return false;
    }

    public static bool HasExactEndpointRoute(IReadOnlyList<string> routes, string endpointIp, int endpointIfIndex, string endpointNextHop)
    {
        if (string.IsNullOrWhiteSpace(endpointIp) || endpointIfIndex <= 0) return false;
        string prefix = endpointIp.Trim() + "/32";
        string nextHop = string.IsNullOrWhiteSpace(endpointNextHop) ? "0.0.0.0" : endpointNextHop.Trim();
        foreach (var route in routes)
        {
            var parts = route.Split('|');
            if (parts.Length < 3) continue;
            if (!string.Equals(parts[0].Trim(), prefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(parts[1].Trim(), nextHop, StringComparison.OrdinalIgnoreCase)) continue;
            if (int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int idx) && idx == endpointIfIndex)
            {
                return true;
            }
        }
        return false;
    }

    public static WatchdogDecision Decide(WatchdogInputs input)
    {
        bool quarantineLease = input.LeaseStatus == LeaseFileStatus.CorruptJson || input.LeaseStatus == LeaseFileStatus.InvalidLease;
        TunnelLease? lease = input.LeaseStatus == LeaseFileStatus.Valid ? input.Lease : null;
        if (!input.Health.CaptureOk)
        {
            return new WatchdogDecision
            {
                QuarantineLease = quarantineLease,
                SkipDestructive = true,
                Reason = "capture-failed",
                Action = "passive-capture-failed",
            };
        }

        var health = EvaluateHealth(input.Health);
        if (lease is not null)
        {
            string key = lease.ConnectionId;
            int prior = string.Equals(input.WatchdogConnectionId, key, StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0, input.PreviousUnhealthyChecks)
                : 0;
            bool staleCounter = input.PreviousUnhealthyChecks > 0 &&
                                !string.Equals(input.WatchdogConnectionId, key, StringComparison.OrdinalIgnoreCase);
            bool isOwned = string.Equals(lease.Mode, LeaseModes.OwnedActive, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(lease.Mode, LeaseModes.Connecting, StringComparison.OrdinalIgnoreCase);
            if (isOwned)
            {
                if (input.Owner == OwnerState.Alive)
                {
                    return ResetIfNeeded(quarantineLease, prior > 0 || staleCounter, "owner-alive");
                }
                if (health.Healthy)
                {
                    string reason = input.Owner == OwnerState.Unresponsive ? "owner-unresponsive" : "owner-lost";
                    return new WatchdogDecision
                    {
                        QuarantineLease = quarantineLease,
                        AdoptDetachedObserved = true,
                        AdoptReason = reason,
                        ResetUnhealthy = prior > 0 || staleCounter,
                        CounterKey = key,
                        Reason = reason,
                        Action = "adopt-" + reason,
                    };
                }
                return UnhealthyDecision(quarantineLease, key, prior, "owner-" + input.Owner.ToString().ToLowerInvariant() + "-unhealthy", input.Owner);
            }
            if (health.Healthy)
            {
                return ResetIfNeeded(quarantineLease, prior > 0 || staleCounter, "detached-healthy");
            }
            return UnhealthyDecision(quarantineLease, key, prior, "detached-unhealthy", OwnerState.Lost);
        }

        bool hasResources = input.Health.ServiceExists || input.Health.AdapterExists;
        if (hasResources)
        {
            int prior = string.Equals(input.WatchdogConnectionId, OrphanCounterKey, StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0, input.PreviousUnhealthyChecks)
                : 0;
            if (health.Healthy)
            {
                return new WatchdogDecision
                {
                    QuarantineLease = quarantineLease,
                    AdoptDetachedObserved = true,
                    AdoptReason = "startup-adopt",
                    ResetUnhealthy = prior > 0,
                    CounterKey = OrphanCounterKey,
                    Reason = "healthy-tunnel-missing-lease",
                    Action = "adopt-startup-adopt",
                };
            }
            return UnhealthyDecision(quarantineLease, OrphanCounterKey, prior, "orphan-unhealthy", OwnerState.Lost);
        }

        bool fileEvidence = input.StateFileExists || input.SessionConfExists || quarantineLease ||
                            input.LeaseStatus != LeaseFileStatus.Missing;
        if (fileEvidence)
        {
            return new WatchdogDecision
            {
                QuarantineLease = quarantineLease,
                RunCleanup = true,
                CounterKey = OrphanCounterKey,
                Reason = "stale-files-no-resources",
                Action = "cleanup-stale-files",
            };
        }
        return new WatchdogDecision
        {
            QuarantineLease = quarantineLease,
            RemoveTask = true,
            Reason = "idle",
            Action = "idle-remove-task",
        };
    }

    private static WatchdogDecision ResetIfNeeded(bool quarantineLease, bool reset, string reason)
    {
        return new WatchdogDecision
        {
            QuarantineLease = quarantineLease,
            ResetUnhealthy = reset,
            Reason = reason,
            Action = "passive-" + reason,
        };
    }

    private static WatchdogDecision UnhealthyDecision(bool quarantineLease, string key, int prior, string reason, OwnerState owner)
    {
        int next = prior + 1;
        if (next >= CleanupFailureThreshold)
        {
            return new WatchdogDecision
            {
                QuarantineLease = quarantineLease,
                SkipDestructive = false,
                RunCleanup = true,
                CounterKey = key,
                NextUnhealthyChecks = CleanupFailureThreshold,
                Reason = reason + ";second-check",
                Action = "cleanup-" + reason,
            };
        }
        return new WatchdogDecision
        {
            QuarantineLease = quarantineLease,
            SkipDestructive = false,
            IncrementUnhealthy = true,
            CounterKey = key,
            NextUnhealthyChecks = 1,
            Reason = reason + ";first-check",
            Action = "unhealthy-counted-1",
        };
    }
}
