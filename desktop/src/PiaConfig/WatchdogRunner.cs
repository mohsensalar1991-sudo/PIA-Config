using System.Globalization;
using System.IO;

namespace PiaConfig;

/// <summary>
/// Runs one watchdog tick (PiaConfig.exe watchdog) as a short-lived process, normally as SYSTEM.
/// It does not initialize WPF, the tray icon, the tray startup recovery or the normal connect path.
/// Recovery policy is cleanup-only (no automatic reconnect), and a healthy tunnel is never torn down
/// solely because a lease/heartbeat is missing or a probe failed.
/// </summary>
public static class WatchdogRunner
{
    public static async Task<int> RunAsync()
    {
        if (Environment.GetEnvironmentVariable("PIACONFIG_TEST_TASK_ENSURE") == "1")
        {
            bool ok = WatchdogTaskManager.EnsureInstalled(out var taskError);
            if (!ok)
            {
                AppLog.Error("PC-8204", "watchdog task ensure test hook failed: " + taskError);
                Console.Error.WriteLine("watchdog task ensure failed: " + taskError);
                return 1;
            }
            Console.WriteLine("watchdog task ensure ok");
            return 0;
        }
        try
        {
            return await RunTickAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8299", "watchdog tick failed: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static async Task<int> RunTickAsync()
    {
        using var watchdogMutex = NamedMutexGuard.TryAcquire(NamedMutexGuard.WatchdogMutexName, 0, out bool watchdogTimedOut, out var watchdogError);
        if (watchdogMutex is null)
        {
            if (!string.IsNullOrEmpty(watchdogError))
            {
                AppLog.Error("PC-8234", "watchdog mutex failed: " + watchdogError);
                return 1;
            }
            if (watchdogTimedOut)
            {
                AppLog.Warn("PC-8200", "duplicate watchdog tick skipped (watchdog mutex is held by another instance)");
                return 0;
            }
            AppLog.Warn("PC-8200", "duplicate watchdog tick skipped");
            return 0;
        }
        AppLog.Info("PC-8229", "watchdog tick start");

        using var operationMutex = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 2000, out bool operationTimedOut, out var operationError);
        if (operationMutex is null)
        {
            if (!string.IsNullOrEmpty(operationError))
            {
                AppLog.Error("PC-8234", "watchdog operation mutex failed: " + operationError);
                return 1;
            }
            if (operationTimedOut)
            {
                AppLog.Info("PC-8201", "watchdog tick skipped: a tunnel operation owns the operation mutex");
                return 0;
            }
            AppLog.Info("PC-8201", "watchdog tick skipped: operation mutex busy");
            return 0;
        }

        AppPaths.EnsureDataDir();
        var stateRead = StateStore.Inspect();
        var leaseRead = LeaseStore.Inspect();
        if (leaseRead.Status == LeaseFileStatus.Valid && leaseRead.Lease is not null &&
            !string.IsNullOrWhiteSpace(leaseRead.Lease.ExePath) &&
            !WatchdogTaskManager.PathsEqual(leaseRead.Lease.ExePath, AppPaths.ExePath))
        {
            AppLog.Warn("PC-8233", "watchdog executable path differs from lease exePath");
        }

        var (serviceExists, serviceRunning) = ServiceManager.NativeQuery(ServiceManager.TunnelName);
        bool captureOk = true;
        SystemState now = new();
        try
        {
            now = NetworkOps.CaptureState();
        }
        catch (Exception ex)
        {
            captureOk = false;
            AppLog.Warn("PC-8231", "watchdog network state capture failed; skipping destructive decisions: " + ex.GetType().Name);
        }
        var adapter = now.Adapters.FirstOrDefault(a => string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase));
        var healthFacts = new TunnelHealthFacts
        {
            CaptureOk = captureOk,
            ServiceExists = serviceExists,
            ServiceRunning = serviceRunning,
            AdapterExists = adapter is not null,
            AdapterUp = adapter is not null && string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase),
            AdapterIfIndex = adapter?.IfIndex ?? 0,
            Routes = now.Routes,
            Dns = now.Dns,
            SessionConfExists = File.Exists(AppPaths.SessionConf),
        };
        var healthResult = WatchdogLogic.EvaluateHealth(healthFacts);

        OwnerState ownerState = OwnerState.Lost;
        string ownerDetail = "no-live-owner";
        if (leaseRead.Status == LeaseFileStatus.Valid && leaseRead.Lease is not null &&
            (string.Equals(leaseRead.Lease.Mode, LeaseModes.OwnedActive, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(leaseRead.Lease.Mode, LeaseModes.Connecting, StringComparison.OrdinalIgnoreCase)))
        {
            if (!ProcessIdentity.IsOwnerAlive(leaseRead.Lease, out ownerDetail))
            {
                ownerState = OwnerState.Lost;
            }
            else
            {
                var facts = new LeaseOwnerFacts
                {
                    ProcessExists = true,
                    ProcessStartMatches = true,
                    ProcessHeartbeatUtc = ParseTimestampOrDefault(leaseRead.Lease.ProcessHeartbeatUtc),
                    MonitorHeartbeatUtc = ParseTimestampOrDefault(leaseRead.Lease.MonitorHeartbeatUtc),
                };
                ownerState = WatchdogLogic.EvaluateOwner(facts, DateTimeOffset.UtcNow);
                ownerDetail = ownerState.ToString();
            }
        }

        var priorState = WatchdogStateStore.Load();
        var input = new WatchdogInputs
        {
            LeaseStatus = leaseRead.Status,
            Lease = leaseRead.Lease,
            StateFileExists = stateRead.Status != StateFileStatus.Missing,
            SessionConfExists = healthFacts.SessionConfExists,
            Health = healthFacts,
            Owner = ownerState,
            WatchdogConnectionId = priorState?.ConnectionId ?? "",
            PreviousUnhealthyChecks = priorState?.UnhealthyChecks ?? 0,
        };
        var decision = WatchdogLogic.Decide(input);
        bool detachedHealthy = WatchdogLivenessLogic.AppliesToDetachedTunnel(
            captureOk, healthResult.Healthy, leaseRead.Status, leaseRead.Lease?.Mode, decision.AdoptDetachedObserved);
        bool leaseUnresolved = false;

        if (decision.QuarantineLease)
        {
            if (!LeaseStore.TryQuarantineCorrupt(out _, out var leaseQuarantineError, reason: leaseRead.Reason))
            {
                leaseUnresolved = true;
                AppLog.Warn("PC-8202", "invalid tunnel lease could not be quarantined; leaving it intact for the next tick: " + (leaseQuarantineError ?? "lease mutex unavailable"));
            }
        }
        if (stateRead.IsInvalid && !decision.RunCleanup)
        {
            // Preserve a healthy tunnel, but archive the invalid state file without touching the network.
            if (!StateStore.TryQuarantineCorrupt(out _, out var stateQError, reason: stateRead.Reason))
            {
                AppLog.Warn("PC-8144", "invalid state.json could not be quarantined by watchdog: " + stateQError);
            }
        }

        if (decision.ResetUnhealthy && !detachedHealthy)
        {
            WatchdogStateStore.Delete();
        }
        if (decision.IncrementUnhealthy)
        {
            WatchdogStateStore.Save(new WatchdogState
            {
                ConnectionId = decision.CounterKey,
                UnhealthyChecks = decision.NextUnhealthyChecks,
            });
            AppLog.Warn("PC-8213", $"watchdog unhealthy check {decision.NextUnhealthyChecks}/{WatchdogLogic.CleanupFailureThreshold}: {decision.Reason}");
        }

        if (decision.AdoptDetachedObserved)
        {
            if (leaseUnresolved)
            {
                AppLog.Warn("PC-8210", "healthy tunnel preserved, but lease adoption waits because the invalid lease could not be quarantined");
            }
            else
            {
                var adopted = BuildDetachedObservedLease(leaseRead, stateRead, decision.AdoptReason);
                try
                {
                    if (!LeaseStore.Save(adopted, null, 3000, out var adoptSaveError))
                    {
                        AppLog.Warn("PC-8212", "healthy tunnel preserved; lease adoption write failed: " + (adoptSaveError ?? "lease mutex unavailable"));
                    }
                    else
                    {
                        string code = decision.AdoptReason switch
                        {
                            "owner-unresponsive" => "PC-8211",
                            "owner-lost" => "PC-8210",
                            _ => "PC-8212",
                        };
                        AppLog.Info(code, $"healthy tunnel adopted as DetachedObserved reason={decision.AdoptReason}");
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-8212", "healthy tunnel preserved; lease adoption write failed: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        DetachedLivenessDecision? liveness = null;
        WatchdogState? livenessPendingState = null;
        bool runCleanup = decision.RunCleanup;
        string cleanupCounterKey = decision.CounterKey;
        string cleanupAction = decision.Action;
        string cleanupReason = decision.Reason;
        if (detachedHealthy && leaseRead.Lease is not null)
        {
            var lease = leaseRead.Lease;
            var livenessNow = DateTimeOffset.UtcNow;
            bool physicalInternet = WatchdogLivenessLogic.IsPhysicalInternetAvailable(now, adapter?.IfIndex ?? 0);
            var priorForLease = priorState is not null &&
                string.Equals(priorState.ConnectionId, lease.ConnectionId, StringComparison.OrdinalIgnoreCase)
                ? priorState
                : null;
            var priorTick = priorForLease is not null
                ? (WatchdogLivenessLogic.ParseUtc(priorForLease.LastLivenessTickUtc) ??
                   WatchdogLivenessLogic.ParseUtc(priorForLease.UpdatedAtUtc))
                : null;
            bool resumeSettle = priorTick.HasValue && WatchdogLivenessLogic.IsResumeGap(priorTick.Value, livenessNow);
            var stats = await TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, WatchdogLivenessLogic.StatsTimeoutMs);
            bool activeDataPathOk = false;
            if (physicalInternet && !resumeSettle)
            {
                var dnsServers = stateRead.State?.DnsServers;
                if ((dnsServers is null || dnsServers.Count == 0) && adapter is not null)
                {
                    dnsServers = NetworkOps.DnsForInterface(now, adapter.IfIndex);
                }
                activeDataPathOk = await ConnectionManager.QueryTunnelDataPathAsync(
                    WatchdogLivenessLogic.ActiveProbeTimeoutMs, dnsServers);
            }
            liveness = WatchdogLivenessLogic.Evaluate(new DetachedLivenessInput
            {
                ConnectionId = lease.ConnectionId,
                PriorState = priorForLease,
                PhysicalInternetAvailable = physicalInternet,
                ActiveDataPathOk = activeDataPathOk,
                Stats = stats,
                NowUtc = livenessNow,
            });
            var livenessState = new WatchdogState
            {
                ConnectionId = lease.ConnectionId,
                UnhealthyChecks = 0,
                DeadServerChecks = liveness.NextDeadServerChecks,
                LastRxBytes = liveness.NextLastRxBytes,
                LastHandshakeUtc = liveness.NextLastHandshakeUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "",
                LastLivenessTickUtc = liveness.NextLastTickUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "",
            };
            WatchdogStateStore.Save(livenessState);
            string handshakeAge = stats.LastHandshakeUtc.HasValue
                ? Math.Max(0, (livenessNow - stats.LastHandshakeUtc.Value).TotalSeconds).ToString("0", CultureInfo.InvariantCulture) + "s"
                : "none";
            string priorRxText = priorForLease?.LastRxBytes is long priorRxValue
                ? priorRxValue.ToString(CultureInfo.InvariantCulture)
                : "none";
            AppLog.Info("PC-8240", $"detached liveness verdict={liveness.Verdict} action={liveness.Action} reason={liveness.Reason} checks={liveness.NextDeadServerChecks}/{WatchdogLivenessLogic.DeadServerTickThreshold} active_ok={activeDataPathOk} stats_available={stats.Available} rx_bytes={stats.RxBytes} rx_prev={priorRxText} last_handshake_age={handshakeAge} physical_internet={physicalInternet} resume_settle={resumeSettle}");
            if (liveness.RunCleanup)
            {
                runCleanup = true;
                cleanupCounterKey = lease.ConnectionId;
                cleanupAction = liveness.Action;
                cleanupReason = liveness.Reason;
                livenessState.UnhealthyChecks = WatchdogLogic.CleanupFailureThreshold;
                livenessPendingState = livenessState;
                AppLog.Warn("PC-8241", $"detached tunnel server appears dead after {liveness.NextDeadServerChecks} consecutive failed ticks; running cleanup-only (no reconnect)");
                AppLog.Warn("PC-8242", $"watchdog cleanup diagnostic source=watchdog reason={liveness.Reason} lease_mode={lease.Mode} lease_id={lease.ConnectionId} owner={ownerState} healthy={healthResult.Healthy} checks={liveness.NextDeadServerChecks}/{WatchdogLivenessLogic.DeadServerTickThreshold} active_ok={activeDataPathOk} stats_available={stats.Available} stats_error={stats.Error} rx_bytes={stats.RxBytes} rx_prev={priorRxText} tx_bytes={stats.TxBytes} last_handshake_age={handshakeAge} physical_internet={physicalInternet} resume_settle={resumeSettle}");
            }
        }

        if (runCleanup)
        {
            if (liveness is null || !liveness.RunCleanup)
            {
                AppLog.Warn("PC-8242", $"watchdog cleanup diagnostic source=watchdog reason={decision.Reason} lease_mode={leaseRead.Lease?.Mode ?? leaseRead.Status.ToString()} owner={ownerState}({ownerDetail}) healthy={healthResult.Healthy} health_reasons=[{string.Join(",", healthResult.Reasons)}] unhealthy_checks={decision.NextUnhealthyChecks}/{WatchdogLogic.CleanupFailureThreshold}");
            }
            var cm = new ConnectionManager(_ => { }, _ => { });
            DisconnectResult result;
            try
            {
                result = await cm.RunCleanupUnderOperationMutexAsync();
            }
            catch (Exception ex)
            {
                AppLog.Error("PC-8216", "watchdog cleanup threw: " + ex.GetType().Name + ": " + ex.Message);
                if (livenessPendingState is not null)
                {
                    livenessPendingState.UnhealthyChecks = Math.Max(WatchdogLogic.CleanupFailureThreshold, livenessPendingState.UnhealthyChecks);
                    WatchdogStateStore.Save(livenessPendingState);
                }
                else
                {
                    SavePendingCleanup(cleanupCounterKey, decision);
                }
                result = new DisconnectResult { Fully = false };
            }
            if (ConnectionManager.IsCleanupComplete(result))
            {
                WatchdogStateStore.Delete();
                AppLog.Info("PC-8214", "watchdog cleanup complete");
            }
            else
            {
                if (livenessPendingState is not null)
                {
                    livenessPendingState.UnhealthyChecks = Math.Max(WatchdogLogic.CleanupFailureThreshold, livenessPendingState.UnhealthyChecks);
                    WatchdogStateStore.Save(livenessPendingState);
                }
                else
                {
                    SavePendingCleanup(cleanupCounterKey, decision);
                }
                AppLog.Warn("PC-8215", $"watchdog cleanup incomplete; retrying on the next tick (serviceGone={result.ServiceGone} adapterGone={result.AdapterGone} routesOk={result.RoutesOk} dnsOk={result.DnsOk} captured={result.StateCaptured} leaseCleanupComplete={result.LeaseCleanupComplete})");
            }
        }

        if (decision.RemoveTask && !leaseUnresolved)
        {
            WatchdogStateStore.Delete();
            if (WatchdogTaskManager.TryRemove(out var removeError))
            {
                AppLog.Info("PC-8217", "watchdog is idle; scheduled task removed");
            }
            else
            {
                AppLog.Warn("PC-8203", "watchdog is idle; task removal failed: " + removeError);
            }
        }

        string summaryAction = liveness?.Action ?? decision.Action;
        string summaryReason = liveness?.Reason ?? decision.Reason;
        if (liveness?.RunCleanup == true)
        {
            summaryAction = cleanupAction;
            summaryReason = cleanupReason;
        }
        AppLog.Info("PC-8230", $"watchdog tick: mode={leaseRead.Lease?.Mode ?? leaseRead.Status.ToString()} owner={ownerState}({ownerDetail}) healthy={healthResult.Healthy} action={summaryAction} reason={summaryReason} quarantineLease={decision.QuarantineLease && !leaseUnresolved}");
        return 0;
    }

    private static void SavePendingCleanup(string counterKey, WatchdogDecision decision)
    {
        if (string.IsNullOrEmpty(counterKey)) return;
        WatchdogStateStore.Save(new WatchdogState
        {
            ConnectionId = counterKey,
            UnhealthyChecks = Math.Max(WatchdogLogic.CleanupFailureThreshold, decision.NextUnhealthyChecks),
        });
    }

    private static DateTimeOffset ParseTimestampOrDefault(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) &&
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return parsed;
        }
        return DateTimeOffset.MinValue;
    }

    private static TunnelLease BuildDetachedObservedLease(LeaseReadResult leaseRead, StateReadResult stateRead, string reason)
    {
        var now = LeaseStore.NowIso();
        var existing = leaseRead.Status == LeaseFileStatus.Valid ? leaseRead.Lease : null;
        TunnelLease lease;
        if (existing is not null)
        {
            lease = existing;
            lease.Mode = LeaseModes.DetachedObserved;
            lease.Reason = reason;
            lease.OwnerPid = 0;
            lease.OwnerProcessStartUtc = "";
            lease.OwnerSessionId = 0;
            lease.ProcessHeartbeatUtc = now;
            lease.MonitorHeartbeatUtc = now;
            lease.UpdatedAtUtc = now;
            if (string.IsNullOrWhiteSpace(lease.ExePath)) lease.ExePath = AppPaths.ExePath;
            return lease;
        }
        lease = new TunnelLease
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            Mode = LeaseModes.DetachedObserved,
            Reason = reason,
            OwnerPid = 0,
            OwnerProcessStartUtc = "",
            OwnerSessionId = 0,
            ProcessHeartbeatUtc = now,
            MonitorHeartbeatUtc = now,
            UpdatedAtUtc = now,
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = AppPaths.ExePath,
        };
        var state = stateRead.State;
        if (state is not null && !string.IsNullOrWhiteSpace(state.EndpointIp) && state.EndpointIfIndex > 0 &&
            !string.IsNullOrWhiteSpace(state.EndpointNextHop))
        {
            lease.EndpointIp = state.EndpointIp;
            lease.EndpointIfIndex = state.EndpointIfIndex;
            lease.EndpointNextHop = state.EndpointNextHop;
        }
        return lease;
    }
}
