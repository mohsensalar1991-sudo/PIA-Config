using System.IO;

using Microsoft.Win32;

namespace PiaConfig;

public sealed record WintunDeviceRecord(string InstanceId, string ConnectionName);

/// <summary>
/// Finds and removes only the exact leftover Wintun PnP device that belongs to PiaConfig:
/// enumerator SWD\Wintun, connection name exactly PIAConfigTunnel, and only when the
/// PIAConfigTunnel service no longer exists.
/// </summary>
public static class WintunPnpDevice
{
    private const string WintunEnumRoot = @"SYSTEM\CurrentControlSet\Enum\SWD\Wintun";
    private const string NetworkClassRoot = @"SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}";
    private const string WintunInstancePrefix = @"SWD\Wintun\";

    public static List<WintunDeviceRecord> FindExactTunnelDevices()
    {
        var result = new List<WintunDeviceRecord>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(WintunEnumRoot);
            if (root is null) return result;
            foreach (var instanceName in root.GetSubKeyNames())
            {
                if (string.IsNullOrWhiteSpace(instanceName)) continue;
                string connectionName = ReadConnectionName(instanceName);
                var record = new WintunDeviceRecord(WintunInstancePrefix + instanceName, connectionName);
                if (IsExactTunnelDevice(record)) result.Add(record);
            }
        }
        catch
        {
        }
        result.Sort((a, b) => string.Compare(a.InstanceId, b.InstanceId, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>All SWD\Wintun devices (PiaConfig and any other VPN's Wintun device), for diagnostics only.</summary>
    public static List<WintunDeviceRecord> FindAllDevices()
    {
        var result = new List<WintunDeviceRecord>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(WintunEnumRoot);
            if (root is null) return result;
            foreach (var instanceName in root.GetSubKeyNames())
            {
                if (string.IsNullOrWhiteSpace(instanceName)) continue;
                string connectionName = ReadConnectionName(instanceName);
                result.Add(new WintunDeviceRecord(WintunInstancePrefix + instanceName, connectionName));
            }
        }
        catch
        {
        }
        result.Sort((a, b) => string.Compare(a.InstanceId, b.InstanceId, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>
    /// Diagnostic-only description of every Wintun device: name, InstanceId and whether the exact
    /// PiaConfig matcher owns it. It never removes or changes anything.
    /// </summary>
    public static string BuildDiagnosticLine(IEnumerable<WintunDeviceRecord>? records, bool serviceExists, string reason = "")
    {
        var list = records?.Where(r => r is not null).ToList() ?? new List<WintunDeviceRecord>();
        var parts = new List<string>
        {
            "wintun diagnostic",
            "reason=" + (string.IsNullOrWhiteSpace(reason) ? "unknown" : reason.Trim().Replace(' ', '_')),
            "service_exists=" + (serviceExists ? "true" : "false"),
            "count=" + list.Count
        };
        for (int i = 0; i < list.Count; i++)
        {
            var device = list[i];
            string name = (device.ConnectionName ?? "").Trim();
            if (name.Length == 0) name = "<none>";
            name = name.Replace('"', '\'');
            string instance = (device.InstanceId ?? "").Trim();
            if (instance.Length == 0) instance = "<none>";
            parts.Add($"device={i} name=\"{name}\" instance={instance} belongs_to_pia_config={(IsExactTunnelDevice(device) ? "true" : "false")}");
        }
        return string.Join(" ", parts);
    }

    public static void LogWintunDiagnostics(string reason)
    {
        try
        {
            bool serviceExists = ServiceManager.Exists();
            var devices = FindAllDevices();
            AppLog.Info("PC-4024", BuildDiagnosticLine(devices, serviceExists, reason));
        }
        catch (Exception ex)
        {
            try
            {
                AppLog.Warn("PC-4023", "wintun diagnostic failed: " + ex.GetType().Name + ": " + ex.Message);
            }
            catch
            {
            }
        }
    }

    private static string ReadConnectionName(string instanceName)
    {
        var candidates = new List<string>();
        AddCandidate(candidates, instanceName);
        try
        {
            using var instanceKey = Registry.LocalMachine.OpenSubKey(WintunEnumRoot + "\\" + instanceName);
            if (instanceKey is not null)
            {
                if (instanceKey.GetValue("NetCfgInstanceId") is string netCfgId) AddCandidate(candidates, netCfgId);
                using var deviceParams = instanceKey.OpenSubKey("Device Parameters");
                if (deviceParams?.GetValue("NetCfgInstanceId") is string devNetCfgId) AddCandidate(candidates, devNetCfgId);
            }
        }
        catch
        {
        }
        foreach (var guid in candidates)
        {
            try
            {
                using var connection = Registry.LocalMachine.OpenSubKey(NetworkClassRoot + "\\" + guid + "\\Connection");
                if (connection?.GetValue("Name") is string name && !string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }
            }
            catch
            {
            }
        }
        return "";
    }

    private static void AddCandidate(List<string> candidates, string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) return;
        if (!v.StartsWith("{")) v = "{" + v + "}";
        if (!candidates.Contains(v, StringComparer.OrdinalIgnoreCase)) candidates.Add(v);
    }

    public static bool IsExactTunnelDevice(WintunDeviceRecord? record)
    {
        if (record is null) return false;
        if (!record.InstanceId.StartsWith(WintunInstancePrefix, StringComparison.OrdinalIgnoreCase)) return false;
        return string.Equals((record.ConnectionName ?? "").Trim(), ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase);
    }

    public static List<WintunDeviceRecord> SelectExactTunnelDevices(IEnumerable<WintunDeviceRecord> records)
    {
        return records.Where(IsExactTunnelDevice).ToList();
    }

    public static bool ShouldRemoveLeftover(bool serviceExists, int exactDeviceCount)
    {
        return !serviceExists && exactDeviceCount > 0;
    }

    public static bool HasExactTunnelDevice()
    {
        return FindExactTunnelDevices().Count > 0;
    }

    /// <summary>
    /// Removes exact leftover Wintun PnP device(s) when the PIAConfigTunnel service does not exist.
    /// Safe to call from disconnect, cleanup, watchdog, recovery and installer paths; returns true
    /// only when at least one device was removed successfully.
    /// </summary>
    public static bool RemoveLeftoverIfSafe(string reason)
    {
        try
        {
            LogWintunDiagnostics(reason);
            bool serviceExists = ServiceManager.Exists();
            var devices = FindExactTunnelDevices();
            if (!ShouldRemoveLeftover(serviceExists, devices.Count)) return false;
            var pnputil = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            bool removedAny = false;
            foreach (var device in devices)
            {
                if (ServiceManager.Exists())
                {
                    AppLog.Info("PC-4022", $"leftover Wintun cleanup skipped: service appeared reason={reason}");
                    break;
                }
                var result = Ps.RunProcess(pnputil, new[] { "/remove-device", device.InstanceId }, null, 15000);
                if (result.ExitCode == 0 || result.ExitCode == 3010)
                {
                    removedAny = true;
                    AppLog.Info("PC-4022", $"removed leftover Wintun PnP device name={ServiceManager.TunnelName} instance={device.InstanceId} exit={result.ExitCode} reason={reason}");
                }
                else
                {
                    AppLog.Warn("PC-4023", $"failed to remove leftover Wintun PnP device instance={device.InstanceId} exit={result.ExitCode} reason={reason}");
                }
            }
            if (removedAny)
            {
                var remaining = FindExactTunnelDevices();
                if (remaining.Count == 0)
                {
                    AppLog.Info("PC-4022", $"leftover Wintun PnP removal verified reason={reason}");
                }
                else
                {
                    AppLog.Warn("PC-4023", $"leftover Wintun PnP device still present count={remaining.Count} reason={reason}");
                }
            }
            return removedAny;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4023", "leftover Wintun cleanup failed: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }
}
