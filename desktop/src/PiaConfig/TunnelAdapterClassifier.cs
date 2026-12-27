namespace PiaConfig;

/// <summary>
/// Central adapter presence rules so connect, disconnect, watchdog, recovery and diagnostics all
/// agree on what counts as a live PIAConfigTunnel adapter and what is only a leftover PnP device.
/// </summary>
public static class TunnelAdapterClassifier
{
    public static bool IsExactTunnelName(string? name)
    {
        return string.Equals((name ?? "").Trim(), ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The .NET 10 NetworkInterface enumeration can return a leftover Wintun PnP device named
    /// PIAConfigTunnel with ifIndex 0 and status Disconnected even though it is not a live network
    /// interface (PowerShell Get-NetAdapter does not show it). Only that exact ghost shape is
    /// filtered: a live adapter in Up, Down/Disconnected or Disabled state is still a real adapter.
    /// </summary>
    public static bool IsGhostTunnelPnpDevice(AdapterInfo? adapter)
    {
        if (adapter is null) return false;
        if (!IsExactTunnelName(adapter.Name)) return false;
        if (adapter.IfIndex > 0) return false;
        var status = (adapter.Status ?? "").Trim();
        bool down = string.Equals(status, "Disconnected", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "Down", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "Not Present", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "NotPresent", StringComparison.OrdinalIgnoreCase);
        if (!down) return false;
        var description = (adapter.Description ?? "").ToLowerInvariant();
        return description.Contains("wireguard") || description.Contains("wintun");
    }

    public static bool IsLiveTunnelAdapter(AdapterInfo? adapter)
    {
        return adapter is not null && IsExactTunnelName(adapter.Name) && !IsGhostTunnelPnpDevice(adapter);
    }

    public static AdapterInfo? FindTunnelAdapter(IEnumerable<AdapterInfo>? adapters)
    {
        if (adapters is null) return null;
        return adapters.FirstOrDefault(IsLiveTunnelAdapter);
    }

    public static bool HasLiveTunnelAdapter(IEnumerable<AdapterInfo>? adapters)
    {
        return FindTunnelAdapter(adapters) is not null;
    }

    public static List<AdapterInfo> LiveAdapters(IEnumerable<AdapterInfo>? adapters)
    {
        if (adapters is null) return new List<AdapterInfo>();
        return adapters.Where(a => !IsGhostTunnelPnpDevice(a)).ToList();
    }
}
