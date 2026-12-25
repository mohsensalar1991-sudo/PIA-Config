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

public sealed class SystemState
{
    public List<string> Routes { get; set; } = new();
    public List<string> Dns { get; set; } = new();
    public List<AdapterInfo> Adapters { get; set; } = new();
    public List<string> Ipv6DefaultRoutes { get; set; } = new();
    public List<IpInterfaceInfo> IpInterfaces { get; set; } = new();
    public PhysicalDefaultRoute? DefaultRoute { get; set; }
}

public static class NetworkOps
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static SystemState CaptureState()
    {
        const string body =
            "$routes = @(Get-NetRoute -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.DestinationPrefix -notlike '224.*' -and $_.DestinationPrefix -notlike '255.*' } | ForEach-Object { '{0}|{1}|{2}|{3}' -f $_.DestinationPrefix, $_.NextHop, $_.InterfaceIndex, $_.RouteMetric } | Sort-Object); " +
            "$dns = @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object { '{0}|{1}' -f $_.InterfaceIndex, (($_.ServerAddresses) -join ',') } | Sort-Object); " +
            "$adapters = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | ForEach-Object { @{ name = [string]$_.Name; description = [string]$_.InterfaceDescription; status = [string]$_.Status; ifIndex = [int]$_.ifIndex } }); " +
            "$v6 = @(Get-NetRoute -AddressFamily IPv6 -DestinationPrefix '::/0' -ErrorAction SilentlyContinue | ForEach-Object { '{0}|{1}|{2}' -f $_.DestinationPrefix, $_.InterfaceIndex, $_.InterfaceAlias } | Sort-Object); " +
            "$ifs = @(Get-NetIPInterface -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object { @{ ifIndex = [int]$_.ifIndex; metric = [int]$_.InterfaceMetric } }); " +
            "$dr = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Where-Object { $_.NextHop -and $_.NextHop -ne '0.0.0.0' } | Sort-Object RouteMetric) | Select-Object -First 1; " +
            "if (-not $dr) { $dr = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric) | Select-Object -First 1 }; " +
            "$def = $null; if ($dr) { $def = @{ ifIndex = [int]$dr.InterfaceIndex; nextHop = [string]$dr.NextHop; alias = [string]$dr.InterfaceAlias } }; " +
            "@{ routes = $routes; dns = $dns; adapters = $adapters; ipv6DefaultRoutes = $v6; ipInterfaces = $ifs; defaultRoute = $def }";
        var json = Ps.RunPowerShellJson(body, 30000);
        try
        {
            var state = JsonSerializer.Deserialize<SystemState>(json, JsonOpts);
            return state ?? new SystemState();
        }
        catch (Exception ex)
        {
            throw new PiaStepException("PC-7001", "failed to parse system network state", ex);
        }
    }

    public static void EnsureEndpointRoute(string endpointIp, int endpointIfIndex, string endpointNextHop)
    {
        if (!IPAddress.TryParse(endpointIp, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new PiaStepException("PC-3004", "invalid IPv4 endpoint address: " + endpointIp);
        }
        if (endpointIfIndex <= 0)
        {
            throw new PiaStepException("PC-3004", "invalid physical interface index for endpoint route");
        }
        var body =
            "Remove-NetRoute -DestinationPrefix " + Ps.Quote(endpointIp + "/32") + " -InterfaceIndex " + endpointIfIndex + " -NextHop " + Ps.Quote(endpointNextHop) + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix " + Ps.Quote(endpointIp + "/32") + " -InterfaceIndex " + endpointIfIndex + " -NextHop " + Ps.Quote(endpointNextHop) + " -RouteMetric 1 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "@{ ok = $true }";
        Ps.RunPowerShellJson(body, 15000);
    }

    public static void ApplyTunnelNetwork(int tunnelIfIndex, string endpointIp, int endpointIfIndex, string endpointNextHop, IReadOnlyList<string> dnsServers)
    {
        if (!IPAddress.TryParse(endpointIp, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new PiaStepException("PC-3004", "invalid IPv4 endpoint address: " + endpointIp);
        }
        var dnsList = string.Join(", ", dnsServers.Select(Ps.Quote));
        var body =
            "Remove-NetRoute -DestinationPrefix '0.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '0.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "Remove-NetRoute -DestinationPrefix '128.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -Confirm:$false -ErrorAction SilentlyContinue | Out-Null; " +
            "New-NetRoute -DestinationPrefix '128.0.0.0/1' -InterfaceIndex " + tunnelIfIndex + " -RouteMetric 0 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null; " +
            "Set-DnsClientServerAddress -InterfaceIndex " + tunnelIfIndex + " -ServerAddresses @(" + dnsList + ") -ErrorAction Stop; " +
            "$metricSet = $false; try { Set-NetIPInterface -InterfaceIndex " + tunnelIfIndex + " -AddressFamily IPv4 -InterfaceMetric 1 -ErrorAction Stop; $metricSet = $true } catch { }; " +
            "& ipconfig.exe /flushdns | Out-Null; " +
            "@{ ok = $true; metricSet = $metricSet }";
        Ps.RunPowerShellJson(body, 30000);
    }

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
        }
        sb.Append("@{ ok = $true }");
        return sb.ToString();
    }

    public static void CleanupTunnelNetwork(string endpointIp, int endpointIfIndex, string endpointNextHop, int tunnelIfIndex)
    {
        Ps.RunPowerShellJson(BuildCleanupScript(endpointIp, endpointIfIndex, endpointNextHop, tunnelIfIndex), 30000);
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

    /// <summary>Returns the current ifIndex of the PIAConfigTunnel adapter, or 0 when it does not exist.</summary>
    public static int CurrentTunnelIfIndex(SystemState state)
    {
        var adapter = state.Adapters.FirstOrDefault(a => string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase));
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

    public static bool HasTunnelRouteResidue(SystemState now, PiaState state)
    {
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

    /// <summary>True when an IPv6 default route exists on an adapter other than the IPv4-only tunnel.</summary>
    public static bool HasIpv6LeakRisk(SystemState state, int tunnelIfIndex)
    {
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
