namespace PiaConfig;

public sealed class PlannedRouteDelete
{
    public bool Ipv6 { get; init; }
    public string Prefix { get; init; } = "";
    public int PrefixLength { get; init; }
    public int IfIndex { get; init; }
    public string? NextHop { get; init; }
}

public sealed class PlannedRouteCreate
{
    public bool Ipv6 { get; init; }
    public string Prefix { get; init; } = "";
    public int PrefixLength { get; init; }
    public int IfIndex { get; init; }
    public string NextHop { get; init; } = "";
    public uint Metric { get; init; }
}

public sealed class PlannedRoutePair
{
    public PlannedRouteDelete Delete { get; init; } = new();
    public PlannedRouteCreate Create { get; init; } = new();
}

public sealed class EndpointRoutePlan
{
    public PlannedRouteDelete Delete { get; init; } = new();
    public PlannedRouteCreate Create { get; init; } = new();
}

public sealed class ApplyTunnelPlan
{
    public List<PlannedRoutePair> Ipv4Routes { get; init; } = new();
    public int DnsIfIndex { get; init; }
    public List<string> DnsServers { get; init; } = new();
    public int MetricIfIndex { get; init; }
    public uint InterfaceMetric { get; init; }
    public List<PlannedRoutePair> Ipv6Routes { get; init; } = new();
    public bool FlushDns { get; init; }
}

public sealed class CleanupTunnelPlan
{
    public PlannedRouteDelete? EndpointRoute { get; init; }
    public List<PlannedRouteDelete> TunnelRoutes { get; init; } = new();
}

/// <summary>
/// Pure description of the route/DNS changes applied by the native network code. Kept separate from
/// the Win32 calls so tests can compare every operation against the legacy PowerShell builders.
/// </summary>
public static class NativeRoutePlan
{
    public static EndpointRoutePlan BuildEndpointRoute(string endpointIp, int endpointIfIndex, string endpointNextHop)
    {
        if (!System.Net.IPAddress.TryParse(endpointIp, out var parsed) ||
            parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new PiaStepException("PC-3004", "invalid IPv4 endpoint address: " + endpointIp);
        }
        if (endpointIfIndex <= 0)
        {
            throw new PiaStepException("PC-3004", "invalid physical interface index for endpoint route");
        }
        return new EndpointRoutePlan
        {
            Delete = new PlannedRouteDelete
            {
                Ipv6 = false,
                Prefix = endpointIp,
                PrefixLength = 32,
                IfIndex = endpointIfIndex,
                NextHop = endpointNextHop,
            },
            Create = new PlannedRouteCreate
            {
                Ipv6 = false,
                Prefix = endpointIp,
                PrefixLength = 32,
                IfIndex = endpointIfIndex,
                NextHop = endpointNextHop,
                Metric = 1,
            },
        };
    }

    public static ApplyTunnelPlan BuildApplyTunnel(int tunnelIfIndex, IReadOnlyList<string> dnsServers)
    {
        return new ApplyTunnelPlan
        {
            Ipv4Routes = new List<PlannedRoutePair>
            {
                Pair("0.0.0.0", 1, tunnelIfIndex, "0.0.0.0", 0, ipv6: false),
                Pair("128.0.0.0", 1, tunnelIfIndex, "0.0.0.0", 0, ipv6: false),
            },
            DnsIfIndex = tunnelIfIndex,
            DnsServers = dnsServers.ToList(),
            MetricIfIndex = tunnelIfIndex,
            InterfaceMetric = 1,
            Ipv6Routes = new List<PlannedRoutePair>
            {
                Pair("::", 1, tunnelIfIndex, "::", 0, ipv6: true),
                Pair("8000::", 1, tunnelIfIndex, "::", 0, ipv6: true),
            },
            FlushDns = true,
        };
    }

    public static CleanupTunnelPlan BuildCleanupTunnel(string endpointIp, int endpointIfIndex, string endpointNextHop, int tunnelIfIndex)
    {
        PlannedRouteDelete? endpoint = null;
        if (!string.IsNullOrEmpty(endpointIp) && endpointIfIndex > 0 &&
            System.Net.IPAddress.TryParse(endpointIp, out var parsed))
        {
            endpoint = new PlannedRouteDelete
            {
                Ipv6 = parsed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6,
                Prefix = endpointIp,
                PrefixLength = 32, // legacy BuildCleanupScript always removes endpointIp + "/32"
                IfIndex = endpointIfIndex,
                NextHop = string.IsNullOrEmpty(endpointNextHop) ? "0.0.0.0" : endpointNextHop,
            };
        }
        var tunnelRoutes = new List<PlannedRouteDelete>();
        if (tunnelIfIndex > 0)
        {
            tunnelRoutes.Add(new PlannedRouteDelete { Ipv6 = false, Prefix = "0.0.0.0", PrefixLength = 1, IfIndex = tunnelIfIndex });
            tunnelRoutes.Add(new PlannedRouteDelete { Ipv6 = false, Prefix = "128.0.0.0", PrefixLength = 1, IfIndex = tunnelIfIndex });
            tunnelRoutes.Add(new PlannedRouteDelete { Ipv6 = true, Prefix = "::", PrefixLength = 1, IfIndex = tunnelIfIndex });
            tunnelRoutes.Add(new PlannedRouteDelete { Ipv6 = true, Prefix = "8000::", PrefixLength = 1, IfIndex = tunnelIfIndex });
        }
        return new CleanupTunnelPlan { EndpointRoute = endpoint, TunnelRoutes = tunnelRoutes };
    }

    private static PlannedRoutePair Pair(string prefix, int prefixLength, int ifIndex, string nextHop, uint metric, bool ipv6)
    {
        return new PlannedRoutePair
        {
            Delete = new PlannedRouteDelete
            {
                Ipv6 = ipv6,
                Prefix = prefix,
                PrefixLength = prefixLength,
                IfIndex = ifIndex,
            },
            Create = new PlannedRouteCreate
            {
                Ipv6 = ipv6,
                Prefix = prefix,
                PrefixLength = prefixLength,
                IfIndex = ifIndex,
                NextHop = nextHop,
                Metric = metric,
            },
        };
    }
}
