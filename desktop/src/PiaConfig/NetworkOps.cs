using System.Globalization;
using System.Net;
using System.Text.Json;

namespace PiaConfig;

public sealed class AdapterInfo
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "";
    public int IfIndex { get; set; }
}

public sealed class IpInterfaceInfo
{
    public int IfIndex { get; set; }
    public int Metric { get; set; }
}

public sealed class PhysicalDefaultRoute
{
    public int IfIndex { get; set; }
    public string NextHop { get; set; } = "";
    public string Alias { get; set; } = "";
}

public sealed record TunnelReadiness(
    bool AdapterUp,
    bool HasAddress,
    bool SplitRoutes,
    bool Dns,
    bool EndpointRoute)
{
    public bool Ready => AdapterUp && HasAddress && SplitRoutes && Dns && EndpointRoute;
}

public sealed class SystemState
{
    public List<string> Routes { get; set; } = new();
    public List<string> Dns { get; set; } = new();
    public List<AdapterInfo> Adapters { get; set; } = new();
    public List<string> Ipv6DefaultRoutes { get; set; } = new();
    public List<string> Ipv6BlockRoutes { get; set; } = new();
    public List<IpInterfaceInfo> IpInterfaces { get; set; } = new();
    public PhysicalDefaultRoute? DefaultRoute { get; set; }
}

public static class NetworkOps
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static SystemState CaptureState()
    {
        try
        {
            return NativeNetwork.CaptureState();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-7000", "native network capture failed, falling back to PowerShell: " + ex.GetType().Name + ": " + ex.Message);
            return CaptureStatePowerShell();
        }
    }

    private static SystemState CaptureStatePowerShell()
    {
        const string body =
            "$routes = @(Get-NetRoute -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.DestinationPrefix -notlike '224.*' -and $_.DestinationPrefix -notlike '255.*' } | ForEach-Object { '{0}|{1}|{2}|{3}' -f $_.DestinationPrefix, $_.NextHop, $_.InterfaceIndex, $_.RouteMetric } | Sort-Object); " +
            "$dns = @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object { '{0}|{1}' -f $_.InterfaceIndex, (($_.ServerAddresses) -join ',') } | Sort-Object); " +
            "$adapters = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | ForEach-Object { @{ name = [string]$_.Name; description = [string]$_.InterfaceDescription; status = [string]$_.Status; ifIndex = [int]$_.ifIndex } }); " +
            "$v6r = @(Get-NetRoute -AddressFamily IPv6 -ErrorAction SilentlyContinue | Where-Object { $_.DestinationPrefix -eq '::/0' -or $_.DestinationPrefix -eq '::/1' -or $_.DestinationPrefix -eq '8000::/1' }); " +
            "$v6 = @($v6r | Where-Object { $_.DestinationPrefix -eq '::/0' } | ForEach-Object { '{0}|{1}|{2}' -f $_.DestinationPrefix, $_.InterfaceIndex, $_.InterfaceAlias } | Sort-Object); " +
            "$v6b = @($v6r | Where-Object { $_.DestinationPrefix -ne '::/0' } | ForEach-Object { '{0}|{1}' -f $_.DestinationPrefix, $_.InterfaceIndex } | Sort-Object); " +
            "$ifs = @(Get-NetIPInterface -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object { @{ ifIndex = [int]$_.ifIndex; metric = [int]$_.InterfaceMetric } }); " +
            "$dr = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Where-Object { $_.NextHop -and $_.NextHop -ne '0.0.0.0' } | Sort-Object RouteMetric) | Select-Object -First 1; " +
            "if (-not $dr) { $dr = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric) | Select-Object -First 1 }; " +
            "$def = $null; if ($dr) { $def = @{ ifIndex = [int]$dr.InterfaceIndex; nextHop = [string]$dr.NextHop; alias = [string]$dr.InterfaceAlias } }; " +
            "@{ routes = $routes; dns = $dns; adapters = $adapters; ipv6DefaultRoutes = $v6; ipv6BlockRoutes = $v6b; ipInterfaces = $ifs; defaultRoute = $def }";
        var json = Ps.RunPowerShellJson(body, 30000);
        try
        {
            var state = JsonSerializer.Deserialize<SystemState>(json, JsonOpts);
            if (state is null) return new SystemState();
            state.Adapters = TunnelAdapterClassifier.LiveAdapters(state.Adapters);
            return state;
        }
        catch (Exception ex)
        {
            throw new PiaStepException("PC-7001", "failed to parse system network state", ex);
        }
    }

    public static void EnsureEndpointRoute(string endpointIp, int endpointIfIndex, string endpointNextHop)
    {
        var plan = NativeRoutePlan.BuildEndpointRoute(endpointIp, endpointIfIndex, endpointNextHop);
        NativeNetwork.ApplyEndpointRoute(plan);
    }

    public static void ApplyTunnelNetwork(int tunnelIfIndex, string endpointIp, int endpointIfIndex, string endpointNextHop, IReadOnlyList<string> dnsServers)
    {
        if (!IPAddress.TryParse(endpointIp, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new PiaStepException("PC-3004", "invalid IPv4 endpoint address: " + endpointIp);
        }
        var plan = NativeRoutePlan.BuildApplyTunnel(tunnelIfIndex, dnsServers);
        NativeNetwork.ApplyTunnel(plan);
    }

    /// <summary>Legacy PowerShell form kept as the behavior reference compared by unit tests.</summary>
    public static string BuildApplyScript(int tunnelIfIndex, IReadOnlyList<string> dnsServers)
    {
        var dnsList = string.Join(", ", dnsServers.Select(Ps.Quote));
        return
            "Remove-NetRoute -DestinationPrefix '0.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '0.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "Remove-NetRoute -DestinationPrefix '128.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '128.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "Set-DnsClientServerAddress -InterfaceIndex " + tunnelIfIndex + " -ServerAddresses @(" + dnsList + ") -ErrorAction Stop; " +
            "$metricSet = $false; try { Set-NetIPInterface -InterfaceIndex " + tunnelIfIndex + " -AddressFamily IPv4 -InterfaceMetric 1 -ErrorAction Stop; $metricSet = $true } catch { }; " +
            "$v6ok = $false; try { " +
            "Remove-NetRoute -DestinationPrefix '::/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '::/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "Remove-NetRoute -DestinationPrefix '8000::/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '8000::/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "$v6ok = $true } catch { $v6ok = $false }; " +
            "& ipconfig.exe /flushdns | Out-Null; " +
            "@{ ok = $true; metricSet = $metricSet; ipv6Blocked = $v6ok }";
    }

    /// <summary>Legacy PowerShell form kept as the behavior reference compared by unit tests.</summary>
    public static string BuildCleanupScript(string endpointIp, int endpointIfIndex, string endpointNextHop, int tunnelIfIndex)
    {
        var sb = new System.Text.StringBuilder();
        if (!string.IsNullOrEmpty(endpointIp) && endpointIfIndex > 0 && IPAddress.TryParse(endpointIp, out _))
        {
            sb.Append("Remove-NetRoute -DestinationPrefix " + Ps.Quote(endpointIp + "/32") +
                      " -InterfaceIndex " + endpointIfIndex +
                      " -NextHop " + Ps.Quote(string.IsNullOrEmpty(endpointNextHop) ? "0.0.0.0" : endpointNextHop) +
                      " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; ");
        }
        if (tunnelIfIndex > 0)
        {
            sb.Append("Remove-NetRoute -DestinationPrefix '0.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; ");
            sb.Append("Remove-NetRoute -DestinationPrefix '128.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; ");
            sb.Append("Remove-NetRoute -DestinationPrefix '::/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; ");
            sb.Append("Remove-NetRoute -DestinationPrefix '8000::/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; ");
        }
        sb.Append("@{ ok = $true }");
        return sb.ToString();
    }

    public static void CleanupTunnelNetwork(string endpointIp, int endpointIfIndex, string endpointNextHop, int tunnelIfIndex)
    {
        var plan = NativeRoutePlan.BuildCleanupTunnel(endpointIp, endpointIfIndex, endpointNextHop, tunnelIfIndex);
        NativeNetwork.CleanupTunnel(plan);
    }

    /// <summary>Native adapter lookup (no PowerShell) used by connect/disconnect wait loops.</summary>
    public static bool TryGetAdapter(string name, out AdapterWaitResult? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(name)) return false;
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!string.Equals(ni.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ni.Description, name, StringComparison.OrdinalIgnoreCase)) continue;
                string status = ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                    ? "Up"
                    : (ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Down ? "Disconnected" : ni.OperationalStatus.ToString());
                var props = ni.GetIPProperties();
                bool hasIpv4 = props.UnicastAddresses.Any(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                int ifIndex = 0;
                try { ifIndex = props.GetIPv4Properties()?.Index ?? 0; } catch { }
                var adapter = new AdapterInfo
                {
                    Name = ni.Name ?? "",
                    Description = ni.Description ?? "",
                    Status = status,
                    IfIndex = ifIndex,
                };
                if (TunnelAdapterClassifier.IsGhostTunnelPnpDevice(adapter)) continue;
                result = new AdapterWaitResult
                {
                    Found = true,
                    Up = string.Equals(status, "Up", StringComparison.OrdinalIgnoreCase),
                    HasIp = hasIpv4,
                    Name = ni.Name,
                    Description = ni.Description,
                    Status = status,
                    IfIndex = ifIndex,
                };
                return true;
            }
        }
        catch
        {
        }
        return false;
    }

    /// <summary>Returns the live PIAConfigTunnel adapter (ignoring a leftover Wintun PnP ghost), if any.</summary>
    public static AdapterInfo? TunnelAdapter(SystemState state)
    {
        return TunnelAdapterClassifier.FindTunnelAdapter(state.Adapters);
    }

    public static bool HasLiveTunnelAdapter(SystemState state)
    {
        return TunnelAdapterClassifier.HasLiveTunnelAdapter(state.Adapters);
    }

    /// <summary>
    /// Checks that the tunnel adapter, its IPv4 address, both split routes and tunnel DNS are ready
    /// before starting the post-connect probes. Probes are not loosened: this only avoids firing
    /// full public-IP/HTTP/DNS attempts while the network configuration is still settling.
    /// </summary>
    public static TunnelReadiness EvaluateTunnelReadiness(SystemState state, AdapterWaitResult? wait, string? endpointIp)
    {
        var live = TunnelAdapter(state);
        int index = wait is not null && wait.IfIndex > 0 ? wait.IfIndex : live?.IfIndex ?? 0;
        bool up = wait is not null && wait.Up && index > 0;
        bool hasAddress = wait is not null && wait.HasIp && index > 0;
        bool splitRoutes = false;
        bool dns = false;
        if (index > 0)
        {
            var routes = TunnelRouteDestinations(state, index);
            splitRoutes = routes.Contains("0.0.0.0/1", StringComparer.OrdinalIgnoreCase) &&
                          routes.Contains("128.0.0.0/1", StringComparer.OrdinalIgnoreCase);
            dns = DnsForInterface(state, index).Count > 0;
        }
        bool endpointRoute = false;
        if (!string.IsNullOrWhiteSpace(endpointIp))
        {
            string prefix = endpointIp.Trim() + "/32|";
            endpointRoute = state.Routes.Any(r => r.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        return new TunnelReadiness(up, hasAddress, splitRoutes, dns, endpointRoute);
    }

    /// <summary>Returns the current ifIndex of the PIAConfigTunnel adapter, or 0 when it does not exist.</summary>
    public static int CurrentTunnelIfIndex(SystemState state)
    {
        var adapter = TunnelAdapter(state);
        return adapter?.IfIndex ?? 0;
    }

    public static List<string> TunnelRouteDestinations(SystemState state, int tunnelIfIndex)
    {
        var result = new List<string>();
        foreach (var r in state.Routes)
        {
            var parts = r.Split('|');
            if (parts.Length >= 3 && int.TryParse(parts[2], out var idx) && idx == tunnelIfIndex)
            {
                result.Add(parts[0]);
            }
        }
        return result;
    }

    public static List<string> DnsForInterface(SystemState state, int ifIndex)
    {
        var result = new List<string>();
        foreach (var d in state.Dns)
        {
            int sep = d.IndexOf('|');
            if (sep <= 0) continue;
            if (int.TryParse(d.Substring(0, sep), out var idx) && idx == ifIndex)
            {
                var rest = d.Substring(sep + 1).Trim();
                if (rest.Length > 0)
                {
                    result.AddRange(rest.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
            }
        }
        return result;
    }

    public static List<AdapterInfo> OtherTunnels(IEnumerable<AdapterInfo> adapters)
    {
        var result = new List<AdapterInfo>();
        foreach (var a in adapters)
        {
            if (!string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase)) continue;
            var text = (a.Name + " " + a.Description).ToLowerInvariant();
            if (text.Contains("pseudo-interface") || text.Contains("ip-https") || text.Contains("6to4") || text.Contains("kernel debug")) continue;
            if (text.Contains("vpn") || text.Contains("tap") || text.Contains("tun") || text.Contains("wireguard") ||
                text.Contains("amnezia") || text.Contains("wintun") || text.Contains("openvpn") || text.Contains("hiddify") ||
                text.Contains("sing-box") || text.Contains("singbox") || text.Contains("clash") || text.Contains("mihomo") ||
                text.Contains("tailscale") || text.Contains("zerotier") || text.Contains("nordlynx") || text.Contains("proton"))
            {
                result.Add(a);
            }
        }
        return result;
    }

    /// <summary>
    /// Returns the active non-PiaConfig tunnel adapter that currently carries the IPv4 default route,
    /// or null when the default route is not on another VPN/TUN adapter.
    /// </summary>
    public static AdapterInfo? ActiveUpstreamTunnel(IEnumerable<AdapterInfo>? adapters, PhysicalDefaultRoute? defaultRoute)
    {
        if (adapters is null || defaultRoute is null || defaultRoute.IfIndex <= 0) return null;
        foreach (var tunnel in OtherTunnels(adapters.Where(a => a is not null)))
        {
            if (tunnel.IfIndex == defaultRoute.IfIndex) return tunnel;
        }
        return null;
    }

    public static bool HasTunnelRouteResidue(SystemState now, PiaState state)
    {
        if (HasIpv6BlockResidue(now)) return true;
        int tunnelIfIndex = CurrentTunnelIfIndex(now);
        if (tunnelIfIndex > 0)
        {
            foreach (var r in now.Routes)
            {
                var parts = r.Split('|');
                if (parts.Length >= 3 && int.TryParse(parts[2], out var idx) && idx == tunnelIfIndex) return true;
            }
        }
        if (!string.IsNullOrWhiteSpace(state.EndpointIp) && state.EndpointIfIndex > 0)
        {
            var nextHop = string.IsNullOrWhiteSpace(state.EndpointNextHop) ? "0.0.0.0" : state.EndpointNextHop;
            var prefix = state.EndpointIp + "/32|" + nextHop + "|" + state.EndpointIfIndex.ToString(CultureInfo.InvariantCulture) + "|";
            foreach (var r in now.Routes)
            {
                if (r.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    public static bool HasTunnelDnsResidue(SystemState now, PiaState state)
    {
        int tunnelIfIndex = CurrentTunnelIfIndex(now);
        return tunnelIfIndex > 0 && DnsForInterface(now, tunnelIfIndex).Count > 0;
    }

    /// <summary>True when both IPv6 leak-protection routes (::/1 and 8000::/1) exist on the tunnel adapter.</summary>
    public static bool IsIpv6BlockActive(SystemState state, int tunnelIfIndex)
    {
        if (tunnelIfIndex <= 0) return false;
        bool first = false;
        bool second = false;
        foreach (var route in state.Ipv6BlockRoutes)
        {
            var parts = route.Split('|');
            if (parts.Length < 2 || !int.TryParse(parts[1], out var idx) || idx != tunnelIfIndex) continue;
            if (string.Equals(parts[0], "::/1", StringComparison.Ordinal)) first = true;
            else if (string.Equals(parts[0], "8000::/1", StringComparison.Ordinal)) second = true;
        }
        return first && second;
    }

    /// <summary>True when an IPv6 leak-protection route is still present on the current tunnel adapter.</summary>
    public static bool HasIpv6BlockResidue(SystemState now)
    {
        int tunnelIfIndex = CurrentTunnelIfIndex(now);
        if (tunnelIfIndex <= 0) return false;
        foreach (var route in now.Ipv6BlockRoutes)
        {
            var parts = route.Split('|');
            if (parts.Length >= 2 && int.TryParse(parts[1], out var idx) && idx == tunnelIfIndex) return true;
        }
        return false;
    }

    /// <summary>True when an IPv6 default route exists on an adapter other than the IPv4-only tunnel and is not blocked.</summary>
    public static bool HasIpv6LeakRisk(SystemState state, int tunnelIfIndex)
    {
        if (IsIpv6BlockActive(state, tunnelIfIndex)) return false;
        foreach (var route in state.Ipv6DefaultRoutes)
        {
            var parts = route.Split('|');
            if (parts.Length < 2) continue;
            if (!int.TryParse(parts[1], out var idx)) continue;
            if (tunnelIfIndex > 0 && idx == tunnelIfIndex) continue;
            var adapter = state.Adapters.FirstOrDefault(a => a.IfIndex == idx);
            if (adapter is not null && !string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase)) continue;
            return true;
        }
        return false;
    }

    public static bool SnapshotsEqual(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        }
        return true;
    }
}
