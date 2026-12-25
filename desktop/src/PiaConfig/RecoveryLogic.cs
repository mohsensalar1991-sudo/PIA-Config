using System.IO;

namespace PiaConfig;

public enum StateFileHealth { Missing, Valid, Corrupt }

/// <summary>Snapshot of the actual PIAConfig tunnel resources and the state file health.</summary>
public sealed class RecoveryInspection
{
    public StateFileHealth StateHealth { get; init; }
    public PiaState? State { get; init; }
    public bool ServiceExists { get; init; }
    public bool ServiceRunning { get; init; }
    public bool CaptureOk { get; init; } = true;
    public bool TunnelAdapterExists { get; init; }
    public bool TunnelAdapterUp { get; init; }
    public int TunnelAdapterIfIndex { get; init; }
    public bool SessionConfExists { get; init; }

    public bool ActualTunnelHealthy => CaptureOk && ServiceRunning && TunnelAdapterExists && TunnelAdapterUp;

    /// <summary>
    /// A running tunnel service plus a healthy adapter is enough to preserve the tunnel.
    /// If the network capture itself failed, preserve conservatively rather than tearing down
    /// a service that is demonstrably running.
    /// </summary>
    public bool ActiveTunnelEvidence => ServiceRunning && (!CaptureOk || ActualTunnelHealthy);

    public bool HasPiaResources => ServiceExists || TunnelAdapterExists;

    public bool StateFileExists => StateHealth != StateFileHealth.Missing;
}

public sealed record StartupRecoveryPlan(
    bool QuarantineCorruptState,
    bool PreserveTunnel,
    bool RunDisconnectCleanup,
    bool ReportUnresolved);

/// <summary>Pure recovery decisions, unit tested without touching the network.</summary>
public static class RecoveryLogic
{
    /// <summary>
    /// Decides what tray startup recovery should do. A healthy tunnel is never torn down merely
    /// because state.json is missing or corrupted; corrupted state is quarantined instead.
    /// </summary>
    public static StartupRecoveryPlan DecideStartupRecovery(RecoveryInspection inspection)
    {
        bool corrupt = inspection.StateHealth == StateFileHealth.Corrupt;
        bool missing = inspection.StateHealth == StateFileHealth.Missing;
        if (corrupt || missing)
        {
            if (inspection.ActiveTunnelEvidence)
            {
                return new StartupRecoveryPlan(
                    QuarantineCorruptState: corrupt,
                    PreserveTunnel: true,
                    RunDisconnectCleanup: false,
                    ReportUnresolved: corrupt || !inspection.CaptureOk);
            }
            bool leftovers = inspection.HasPiaResources || inspection.SessionConfExists;
            return new StartupRecoveryPlan(
                QuarantineCorruptState: corrupt,
                PreserveTunnel: false,
                RunDisconnectCleanup: leftovers,
                ReportUnresolved: corrupt);
        }

        bool valid = inspection.StateHealth == StateFileHealth.Valid && inspection.State is not null;
        bool validConnected = valid && inspection.ServiceRunning &&
                              string.Equals(inspection.State!.Status, "connected", StringComparison.OrdinalIgnoreCase);
        if (validConnected)
        {
            return new StartupRecoveryPlan(false, PreserveTunnel: true, RunDisconnectCleanup: false, ReportUnresolved: false);
        }
        bool anyLeftover = valid || inspection.HasPiaResources || inspection.SessionConfExists;
        return new StartupRecoveryPlan(false, PreserveTunnel: false, RunDisconnectCleanup: anyLeftover, ReportUnresolved: false);
    }
}

/// <summary>Reads the real service/adapter state and state-file health for recovery decisions.</summary>
public static class RecoveryInspector
{
    public static RecoveryInspection Inspect(string? statePath = null)
    {
        var read = StateStore.Inspect(statePath);
        var (serviceExists, serviceRunning) = ServiceManager.NativeQuery(ServiceManager.TunnelName);
        bool captureOk = true;
        SystemState now = new();
        try
        {
            now = NetworkOps.CaptureState();
        }
        catch
        {
            captureOk = false;
        }
        var adapter = now.Adapters.FirstOrDefault(a => string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase));
        var health = read.Status == StateFileStatus.Valid
            ? StateFileHealth.Valid
            : (read.Status == StateFileStatus.Corrupt ? StateFileHealth.Corrupt : StateFileHealth.Missing);
        return new RecoveryInspection
        {
            StateHealth = health,
            State = read.State,
            ServiceExists = serviceExists,
            ServiceRunning = serviceRunning,
            CaptureOk = captureOk,
            TunnelAdapterExists = adapter is not null,
            TunnelAdapterUp = adapter is not null && string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase),
            TunnelAdapterIfIndex = adapter?.IfIndex ?? 0,
            SessionConfExists = File.Exists(AppPaths.SessionConf),
        };
    }
}
