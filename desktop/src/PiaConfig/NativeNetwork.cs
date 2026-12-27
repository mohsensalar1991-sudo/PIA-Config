using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PiaConfig;

/// <summary>
/// Native network state capture (no PowerShell process) used by connect/disconnect, monitor,
/// recovery, watchdog and diagnostics. It returns the same SystemState strings as the previous
/// PowerShell implementation; callers compare and validate these strings.
/// </summary>
internal static class NativeNetwork
{
    private const int AF_INET = 2;
    private const int AF_INET6 = 23;
    private const uint NO_ERROR = 0;
    private const uint ERROR_INSUFFICIENT_BUFFER = 122;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetIpForwardTable(IntPtr pIpForwardTable, ref int pdwSize, [MarshalAs(UnmanagedType.Bool)] bool bOrder);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetIpForwardTable2(ushort family, out IntPtr table);

    [DllImport("iphlpapi.dll")]
    private static extern void FreeMibTable(IntPtr table);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetIpInterfaceEntry(IntPtr row);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint SetIpInterfaceEntry(IntPtr row);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint ConvertInterfaceIndexToLuid(uint interfaceIndex, out NET_LUID interfaceLuid);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint ConvertInterfaceLuidToGuid(ref NET_LUID interfaceLuid, out Guid interfaceGuid);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint CreateIpForwardEntry2(ref MIB_IPFORWARD_ROW2 row);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint DeleteIpForwardEntry2(ref MIB_IPFORWARD_ROW2 row);

    [DllImport("iphlpapi.dll")]
    private static extern void InitializeIpForwardEntry(out MIB_IPFORWARD_ROW2 row);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint SetInterfaceDnsSettings(Guid interfaceGuid, ref DNS_INTERFACE_SETTINGS settings);

    [DllImport("dnsapi.dll", SetLastError = true)]
    private static extern bool DnsFlushResolverCache();

    [StructLayout(LayoutKind.Sequential)]
    private struct DNS_INTERFACE_SETTINGS
    {
        public uint Version;
        public ulong Flags;
        public IntPtr Domain;
        public IntPtr NameServer;
        public IntPtr SearchList;
        public uint RegistrationEnabled;
        public uint RegisterAdapterName;
        public uint EnableLLMNR;
        public uint QueryAdapterName;
        public IntPtr ProfileNameServer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_IPFORWARDROW
    {
        public uint dwForwardDest;
        public uint dwForwardMask;
        public uint dwForwardPolicy;
        public uint dwForwardNextHop;
        public uint dwForwardIfIndex;
        public uint dwForwardType;
        public uint dwForwardProto;
        public uint dwForwardAge;
        public uint dwForwardNextHopAS;
        public uint dwForwardMetric1;
        public uint dwForwardMetric2;
        public uint dwForwardMetric3;
        public uint dwForwardMetric4;
        public uint dwForwardMetric5;
    }

    [StructLayout(LayoutKind.Explicit, Size = 28)]
    private struct SOCKADDR_INET
    {
        [FieldOffset(0)] public ushort si_family;
        [FieldOffset(2)] public ushort si_port;
        [FieldOffset(4)] public uint ipv4_addr;
        [FieldOffset(8)] public uint v6_0;
        [FieldOffset(12)] public uint v6_1;
        [FieldOffset(16)] public uint v6_2;
        [FieldOffset(20)] public uint v6_3;
        [FieldOffset(24)] public uint scope_id;
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct IP_ADDRESS_PREFIX
    {
        [FieldOffset(0)] public SOCKADDR_INET Prefix;
        [FieldOffset(28)] public byte PrefixLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NET_LUID
    {
        public ulong Value;
    }

    [StructLayout(LayoutKind.Explicit, Size = 104)]
    private struct MIB_IPFORWARD_ROW2
    {
        [FieldOffset(0)] public NET_LUID InterfaceLuid;
        [FieldOffset(8)] public uint InterfaceIndex;
        [FieldOffset(12)] public IP_ADDRESS_PREFIX DestinationPrefix;
        [FieldOffset(44)] public SOCKADDR_INET NextHop;
        [FieldOffset(72)] public byte SitePrefixLength;
        [FieldOffset(76)] public uint ValidLifetime;
        [FieldOffset(80)] public uint PreferredLifetime;
        [FieldOffset(84)] public uint Metric;
        [FieldOffset(88)] public int Protocol;
        [FieldOffset(92)] public byte Loopback;
        [FieldOffset(93)] public byte AutoconfigureAddress;
        [FieldOffset(94)] public byte Publish;
        [FieldOffset(95)] public byte Immortal;
        [FieldOffset(96)] public uint Age;
        [FieldOffset(100)] public uint Origin;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_IPFORWARD_TABLE2_HEADER
    {
        public uint NumEntries;
        public MIB_IPFORWARD_ROW2 Table;
    }

    public static SystemState CaptureState()
    {
        var state = new SystemState();
        var aliasByIf = new Dictionary<int, string>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            IPInterfaceProperties props;
            try { props = ni.GetIPProperties(); } catch { continue; }
            int ifIndex = 0;
            try { ifIndex = props.GetIPv4Properties()?.Index ?? 0; } catch { }
            if (ifIndex <= 0)
            {
                try { ifIndex = props.GetIPv6Properties()?.Index ?? 0; } catch { }
            }
            string status = ni.OperationalStatus == OperationalStatus.Up
                ? "Up"
                : (ni.OperationalStatus == OperationalStatus.Down ? "Disconnected" : ni.OperationalStatus.ToString());
            var adapterInfo = new AdapterInfo
            {
                Name = ni.Name ?? "",
                Description = ni.Description ?? "",
                Status = status,
                IfIndex = ifIndex,
            };
            if (TunnelAdapterClassifier.IsGhostTunnelPnpDevice(adapterInfo)) continue;
            state.Adapters.Add(adapterInfo);
            if (ifIndex > 0)
            {
                if (!aliasByIf.ContainsKey(ifIndex)) aliasByIf[ifIndex] = ni.Name ?? "";
                var dns = new List<string>();
                try
                {
                    foreach (var addr in props.DnsAddresses)
                    {
                        if (addr.AddressFamily == AddressFamily.InterNetwork) dns.Add(addr.ToString());
                    }
                }
                catch { }
                state.Dns.Add(ifIndex.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(",", dns));
                state.IpInterfaces.Add(new IpInterfaceInfo { IfIndex = ifIndex, Metric = ReadInterfaceMetric(ifIndex, ni.Id) });
            }
        }
        state.Adapters = state.Adapters
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.IfIndex)
            .ToList();
        state.Dns = state.Dns.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList();
        state.IpInterfaces = state.IpInterfaces.GroupBy(i => i.IfIndex).Select(g => g.First()).OrderBy(i => i.IfIndex).ToList();
        state.Routes = CaptureIpv4Routes();
        CaptureIpv6Routes(state, aliasByIf);
        state.DefaultRoute = BuildDefaultRoute(state.Routes, aliasByIf);
        return state;
    }

    private static int ReadInterfaceMetric(int ifIndex, string? interfaceId)
    {
        IntPtr p = Marshal.AllocHGlobal(IpInterfaceRowSize);
        try
        {
            for (int i = 0; i < IpInterfaceRowSize; i++) Marshal.WriteByte(p, i, 0);
            // MIB_IPINTERFACE_ROW: Family at 0, InterfaceLuid at 8, InterfaceIndex at 16, Metric at 148.
            Marshal.WriteInt16(p, 0, AF_INET);
            NET_LUID luid;
            uint conv = ConvertInterfaceIndexToLuid((uint)ifIndex, out luid);
            if (conv != NO_ERROR)
            {
                AppLog.Warn("PC-7000", "ConvertInterfaceIndexToLuid failed ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                       " error=" + conv.ToString(CultureInfo.InvariantCulture) + "; using registry metric fallback");
                int indexFallback = ReadRegistryMetric(interfaceId);
                return indexFallback >= 0 ? indexFallback : 25;
            }
            Marshal.WriteInt64(p, 8, (long)luid.Value);
            Marshal.WriteInt32(p, 16, ifIndex);
            uint ret = GetIpInterfaceEntry(p);
            if (ret == NO_ERROR)
            {
                int metric = Marshal.ReadInt32(p, OffsetIpInterfaceMetric);
                if (metric >= 0 && metric < 1000000) return metric;
            }
            else
            {
                AppLog.Warn("PC-7000", "GetIpInterfaceEntry failed ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                       " error=" + ret.ToString(CultureInfo.InvariantCulture) + "; using registry metric fallback");
            }
        }
        catch
        {
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
        int registryMetric = ReadRegistryMetric(interfaceId);
        if (registryMetric >= 0) return registryMetric;
        return 25;
    }

    private static int ReadRegistryMetric(string? interfaceId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(interfaceId)) return -1;
            string id = interfaceId.Trim();
            if (!id.StartsWith("{")) id = "{" + id + "}";
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id);
            if (key?.GetValue("InterfaceMetric") is int value && value >= 0) return value;
        }
        catch
        {
        }
        return -1;
    }

    private static List<string> CaptureIpv4Routes()
    {
        var routes = new List<string>();
        int size = 0;
        uint first = GetIpForwardTable(IntPtr.Zero, ref size, false);
        if (first != ERROR_INSUFFICIENT_BUFFER && first != NO_ERROR)
        {
            throw new PiaStepException("PC-7001", "GetIpForwardTable size query failed: " + first.ToString(CultureInfo.InvariantCulture));
        }
        if (size <= 0) return routes;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            uint ret = GetIpForwardTable(buffer, ref size, false);
            if (ret != NO_ERROR)
            {
                throw new PiaStepException("PC-7001", "GetIpForwardTable failed: " + ret.ToString(CultureInfo.InvariantCulture));
            }
            int count = Marshal.ReadInt32(buffer, 0);
            int rowSize = Marshal.SizeOf<MIB_IPFORWARDROW>();
            for (int i = 0; i < count; i++)
            {
                IntPtr ptr = IntPtr.Add(buffer, 4 + i * rowSize);
                var row = Marshal.PtrToStructure<MIB_IPFORWARDROW>(ptr);
                if (row.dwForwardIfIndex == 0) continue;
                string dest = new IPAddress(BitConverter.GetBytes(row.dwForwardDest)).ToString();
                int prefixLen = PopCount(row.dwForwardMask);
                string prefix = dest + "/" + prefixLen.ToString(CultureInfo.InvariantCulture);
                if (prefix.StartsWith("224.", StringComparison.Ordinal) || prefix.StartsWith("255.", StringComparison.Ordinal)) continue;
                string nextHop = new IPAddress(BitConverter.GetBytes(row.dwForwardNextHop)).ToString();
                string entry = prefix + "|" + nextHop + "|" +
                               row.dwForwardIfIndex.ToString(CultureInfo.InvariantCulture) + "|" +
                               row.dwForwardMetric1.ToString(CultureInfo.InvariantCulture);
                routes.Add(entry);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        routes.Sort(StringComparer.Ordinal);
        return routes;
    }

    private static void CaptureIpv6Routes(SystemState state, Dictionary<int, string> aliasByIf)
    {
        IntPtr table = IntPtr.Zero;
        uint ret = GetIpForwardTable2(AF_INET6, out table);
        if (ret != NO_ERROR)
        {
            throw new PiaStepException("PC-7001", "GetIpForwardTable2 failed: " + ret.ToString(CultureInfo.InvariantCulture));
        }
        if (table == IntPtr.Zero) return;
        try
        {
            int rowOffset = IntPtr.Size == 8 ? 8 : 4;
            int rowSize = Marshal.SizeOf<MIB_IPFORWARD_ROW2>();
            uint count = (uint)Marshal.ReadInt32(table, 0);
            for (int i = 0; i < (int)count; i++)
            {
                IntPtr ptr = IntPtr.Add(table, rowOffset + i * rowSize);
                var row = Marshal.PtrToStructure<MIB_IPFORWARD_ROW2>(ptr);
                int ifIndex = (int)row.InterfaceIndex;
                int prefixLen = row.DestinationPrefix.PrefixLength;
                byte[] bytes = Ipv6Bytes(row.DestinationPrefix.Prefix);
                bool allZero = bytes.All(b => b == 0);
                bool is8000 = bytes[0] == 0x80 && bytes.Skip(1).All(b => b == 0);
                if (prefixLen == 0 && allZero)
                {
                    string alias = aliasByIf.TryGetValue(ifIndex, out var name) ? name : "";
                    state.Ipv6DefaultRoutes.Add("::/0|" + ifIndex.ToString(CultureInfo.InvariantCulture) + "|" + alias);
                }
                else if (prefixLen == 1 && allZero)
                {
                    state.Ipv6BlockRoutes.Add("::/1|" + ifIndex.ToString(CultureInfo.InvariantCulture));
                }
                else if (prefixLen == 1 && is8000)
                {
                    state.Ipv6BlockRoutes.Add("8000::/1|" + ifIndex.ToString(CultureInfo.InvariantCulture));
                }
            }
        }
        finally
        {
            FreeMibTable(table);
        }
        state.Ipv6DefaultRoutes.Sort(StringComparer.Ordinal);
        state.Ipv6BlockRoutes.Sort(StringComparer.Ordinal);
    }

    private static PhysicalDefaultRoute? BuildDefaultRoute(List<string> routes, Dictionary<int, string> aliasByIf)
    {
        PhysicalDefaultRoute? best = null;
        int bestMetric = int.MaxValue;
        PhysicalDefaultRoute? fallback = null;
        int fallbackMetric = int.MaxValue;
        foreach (var route in routes)
        {
            var parts = route.Split('|');
            if (parts.Length < 4) continue;
            if (!string.Equals(parts[0], "0.0.0.0/0", StringComparison.Ordinal)) continue;
            if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int ifIndex) || ifIndex <= 0) continue;
            if (!int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int metric)) metric = int.MaxValue;
            string alias = aliasByIf.TryGetValue(ifIndex, out var name) ? name : "";
            var candidate = new PhysicalDefaultRoute { IfIndex = ifIndex, NextHop = parts[1], Alias = alias };
            if (!string.Equals(parts[1], "0.0.0.0", StringComparison.Ordinal))
            {
                if (best is null || metric < bestMetric)
                {
                    best = candidate;
                    bestMetric = metric;
                }
            }
            else if (fallback is null || metric < fallbackMetric)
            {
                fallback = candidate;
                fallbackMetric = metric;
            }
        }
        return best ?? fallback;
    }

    private static int PopCount(uint value)
    {
        int n = 0;
        uint v = value;
        while (v != 0)
        {
            n += (int)(v & 1u);
            v >>= 1;
        }
        return n;
    }

    private static byte[] Ipv6Bytes(SOCKADDR_INET addr)
    {
        var bytes = new byte[16];
        Buffer.BlockCopy(BitConverter.GetBytes(addr.v6_0), 0, bytes, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(addr.v6_1), 0, bytes, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(addr.v6_2), 0, bytes, 8, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(addr.v6_3), 0, bytes, 12, 4);
        return bytes;
    }

    public static void ApplyEndpointRoute(EndpointRoutePlan plan)
    {
        DeleteMatchingRoutesBestEffort(plan.Delete);
        CreateRouteRequired(plan.Create);
    }

    public static void ApplyTunnel(ApplyTunnelPlan plan)
    {
        foreach (var pair in plan.Ipv4Routes)
        {
            DeleteMatchingRoutesBestEffort(pair.Delete);
            CreateRouteRequired(pair.Create);
        }
        SetDnsServersRequired(plan.DnsIfIndex, plan.DnsServers);
        TrySetInterfaceMetric(plan.MetricIfIndex, plan.InterfaceMetric);
        try
        {
            foreach (var pair in plan.Ipv6Routes)
            {
                DeleteMatchingRoutesBestEffort(pair.Delete);
                CreateRouteRequired(pair.Create);
            }
        }
        catch (Exception ex)
        {
            // The legacy apply script wrapped IPv6 leak-protection routes in try/catch and
            // reported ipv6Blocked=false without failing the connect; keep best-effort behavior
            // but log the failure instead of swallowing it.
            AppLog.Warn("PC-7000", "IPv6 blackhole route setup failed: " + ex.GetType().Name + ": " + ex.Message);
        }
        if (plan.FlushDns) FlushDnsCache();
    }

    public static void CleanupTunnel(CleanupTunnelPlan plan)
    {
        if (plan.EndpointRoute is not null) DeleteMatchingRoutesBestEffort(plan.EndpointRoute);
        foreach (var route in plan.TunnelRoutes) DeleteMatchingRoutesBestEffort(route);
    }

    private sealed class RouteKey
    {
        public bool Ipv6 { get; init; }
        public IPAddress Address { get; init; } = IPAddress.Any;
        public int PrefixLength { get; init; }
        public int IfIndex { get; init; }
        public IPAddress? NextHop { get; init; }
    }

    internal static void DeleteMatchingRoutesBestEffort(PlannedRouteDelete route)
    {
        try
        {
            if (route.PrefixLength < 0 || route.PrefixLength > (route.Ipv6 ? 128 : 32))
            {
                AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped invalid metadata prefix=" + route.Prefix +
                                       " prefixLength=" + route.PrefixLength.ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (route.IfIndex <= 0)
            {
                AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped invalid metadata prefix=" + route.Prefix + " ifIndex=" + route.IfIndex.ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (!IPAddress.TryParse(route.Prefix, out var prefix))
            {
                AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped invalid prefix=" + route.Prefix);
                return;
            }
            if (route.Ipv6 != (prefix.AddressFamily == AddressFamily.InterNetworkV6))
            {
                AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped address family mismatch prefix=" + route.Prefix + " ipv6=" + route.Ipv6);
                return;
            }
            IPAddress? nextHop = null;
            if (!string.IsNullOrEmpty(route.NextHop))
            {
                if (!IPAddress.TryParse(route.NextHop, out nextHop))
                {
                    AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped invalid nextHop=" + route.NextHop + " prefix=" + route.Prefix);
                    return;
                }
                if (route.Ipv6 != (nextHop.AddressFamily == AddressFamily.InterNetworkV6))
                {
                    AppLog.Warn("PC-7000", "DeleteMatchingRoutes skipped next hop family mismatch prefix=" + route.Prefix + " nextHop=" + route.NextHop);
                    return;
                }
            }
            var key = new RouteKey
            {
                Ipv6 = route.Ipv6,
                Address = prefix,
                PrefixLength = route.PrefixLength,
                IfIndex = route.IfIndex,
                NextHop = nextHop,
            };
            foreach (var row in ReadForwardRows(route.Ipv6))
            {
                if (!RouteMatches(row, key)) continue;
                var copy = row;
                uint ret = DeleteIpForwardEntry2(ref copy);
                if (ret != NO_ERROR)
                {
                    AppLog.Warn("PC-7000", "DeleteIpForwardEntry2 failed prefix=" + route.Prefix + "/" + route.PrefixLength.ToString(CultureInfo.InvariantCulture) +
                                           " ifIndex=" + route.IfIndex.ToString(CultureInfo.InvariantCulture) +
                                           " nextHop=" + (string.IsNullOrEmpty(route.NextHop) ? "*" : route.NextHop) +
                                           " error=" + ret.ToString(CultureInfo.InvariantCulture));
                }
            }
        }
        catch (Exception ex)
        {
            // Legacy script used Remove-NetRoute -ErrorAction SilentlyContinue for deletes;
            // keep cleanup best-effort but never drop an API failure silently.
            AppLog.Warn("PC-7000", "DeleteMatchingRoutes failed prefix=" + route.Prefix + "/" + route.PrefixLength.ToString(CultureInfo.InvariantCulture) +
                                   " ifIndex=" + route.IfIndex.ToString(CultureInfo.InvariantCulture) + ": " +
                                   ex.GetType().Name + ": " + ex.Message);
        }
    }

    internal static void CreateRouteRequired(PlannedRouteCreate route)
    {
        if (route.IfIndex <= 0)
        {
            throw new PiaStepException("PC-7000", "invalid interface index for route: " + route.IfIndex.ToString(CultureInfo.InvariantCulture));
        }
        int maxPrefix = route.Ipv6 ? 128 : 32;
        if (route.PrefixLength < 0 || route.PrefixLength > maxPrefix)
        {
            throw new PiaStepException("PC-7000", "invalid route prefix length: " + route.PrefixLength.ToString(CultureInfo.InvariantCulture));
        }
        if (!IPAddress.TryParse(route.Prefix, out var destination))
        {
            throw new PiaStepException("PC-7000", "invalid route destination: " + route.Prefix);
        }
        if (!IPAddress.TryParse(route.NextHop, out var nextHop))
        {
            throw new PiaStepException("PC-7000", "invalid route next hop: " + route.NextHop);
        }
        bool destinationV6 = destination.AddressFamily == AddressFamily.InterNetworkV6;
        bool nextHopV6 = nextHop.AddressFamily == AddressFamily.InterNetworkV6;
        if (destinationV6 != route.Ipv6 || nextHopV6 != route.Ipv6)
        {
            throw new PiaStepException("PC-7000", "route address family mismatch for " + route.Prefix);
        }
        uint conv = ConvertInterfaceIndexToLuid((uint)route.IfIndex, out NET_LUID luid);
        if (conv != NO_ERROR)
        {
            throw new PiaStepException("PC-7000", "ConvertInterfaceIndexToLuid failed for route ifIndex=" + route.IfIndex.ToString(CultureInfo.InvariantCulture) +
                                                  " error=" + conv.ToString(CultureInfo.InvariantCulture));
        }
        InitializeIpForwardEntry(out MIB_IPFORWARD_ROW2 row);
        row.InterfaceLuid = luid;
        row.InterfaceIndex = (uint)route.IfIndex;
        byte[] destBytes = destination.GetAddressBytes();
        MaskPrefixBytes(destBytes, route.PrefixLength);
        row.DestinationPrefix.Prefix = BuildSockAddr(destination.AddressFamily, destBytes);
        row.DestinationPrefix.PrefixLength = (byte)route.PrefixLength;
        row.NextHop = BuildSockAddr(nextHop.AddressFamily, nextHop.GetAddressBytes());
        row.SitePrefixLength = 0;
        row.Metric = route.Metric;
        row.Protocol = 3; // MIB_IPPROTO_NETMGMT
        uint ret = CreateIpForwardEntry2(ref row);
        if (ret != NO_ERROR)
        {
            throw new PiaStepException("PC-7000", "CreateIpForwardEntry2 failed prefix=" + route.Prefix + "/" + route.PrefixLength.ToString(CultureInfo.InvariantCulture) +
                                                  " ifIndex=" + route.IfIndex.ToString(CultureInfo.InvariantCulture) +
                                                  " nextHop=" + route.NextHop + " error=" + ret.ToString(CultureInfo.InvariantCulture));
        }
    }

    internal static void SetDnsServersRequired(int ifIndex, IReadOnlyList<string> servers)
    {
        if (ifIndex <= 0)
        {
            throw new PiaStepException("PC-7000", "invalid interface index for DNS: " + ifIndex.ToString(CultureInfo.InvariantCulture));
        }
        uint conv = ConvertInterfaceIndexToLuid((uint)ifIndex, out NET_LUID luid);
        if (conv != NO_ERROR)
        {
            throw new PiaStepException("PC-7000", "ConvertInterfaceIndexToLuid failed for DNS ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                                  " error=" + conv.ToString(CultureInfo.InvariantCulture));
        }
        uint guidResult = ConvertInterfaceLuidToGuid(ref luid, out Guid interfaceGuid);
        if (guidResult != NO_ERROR)
        {
            throw new PiaStepException("PC-7000", "ConvertInterfaceLuidToGuid failed ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                                  " error=" + guidResult.ToString(CultureInfo.InvariantCulture));
        }
        IntPtr nameServer = Marshal.StringToHGlobalUni(string.Join(",", servers));
        try
        {
            var settings = new DNS_INTERFACE_SETTINGS
            {
                Version = 1,
                Flags = 0x2, // DNS_SETTING_NAMESERVER (IPv4)
                NameServer = nameServer,
            };
            uint ret = SetInterfaceDnsSettings(interfaceGuid, ref settings);
            if (ret != NO_ERROR)
            {
                throw new PiaStepException("PC-7000", "SetInterfaceDnsSettings failed ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                                      " error=" + ret.ToString(CultureInfo.InvariantCulture));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(nameServer);
        }
    }

    internal const int IpInterfaceRowSize = 256;
    internal const int OffsetIpInterfaceUseAutomaticMetric = 44;
    internal const int OffsetIpInterfaceSitePrefixLength = 144;
    internal const int OffsetIpInterfaceMetric = 148;

    internal static bool TrySetInterfaceMetric(int ifIndex, uint metric)
    {
        return TrySetInterfaceMetric(ifIndex, metric, out _);
    }

    internal static bool TrySetInterfaceMetric(int ifIndex, uint metric, out uint errorCode)
    {
        bool ok = TrySetInterfaceMetricCore(ifIndex, metric, useAutomaticMetric: false, out errorCode);
        if (!ok)
        {
            AppLog.Warn("PC-7000", "SetIpInterfaceEntry failed ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                   " metric=" + metric.ToString(CultureInfo.InvariantCulture) +
                                   " error=" + errorCode.ToString(CultureInfo.InvariantCulture));
        }
        return ok;
    }

    internal static bool TrySetInterfaceMetricCore(int ifIndex, uint metric, bool useAutomaticMetric, out uint errorCode)
    {
        errorCode = NO_ERROR;
        IntPtr p = Marshal.AllocHGlobal(IpInterfaceRowSize);
        try
        {
            for (int i = 0; i < IpInterfaceRowSize; i++) Marshal.WriteByte(p, i, 0);
            // MIB_IPINTERFACE_ROW: Family at 0, InterfaceLuid at 8, InterfaceIndex at 16,
            // UseAutomaticMetric at 44, SitePrefixLength at 144, Metric at 148.
            Marshal.WriteInt16(p, 0, AF_INET);
            uint conv = ConvertInterfaceIndexToLuid((uint)ifIndex, out NET_LUID luid);
            if (conv != NO_ERROR)
            {
                errorCode = conv;
                return false;
            }
            Marshal.WriteInt64(p, 8, (long)luid.Value);
            Marshal.WriteInt32(p, 16, ifIndex);
            uint getResult = GetIpInterfaceEntry(p);
            if (getResult != NO_ERROR)
            {
                errorCode = getResult;
                return false;
            }
            // Set-NetIPInterface -InterfaceMetric disables automatic metric automatically.
            // For IPv4 SetIpInterfaceEntry requires SitePrefixLength to be zero (GetIpInterfaceEntry
            // can return the raw IPv4 value, e.g. 64, which makes SetIpInterfaceEntry return 87).
            Marshal.WriteByte(p, OffsetIpInterfaceSitePrefixLength, 0);
            Marshal.WriteByte(p, OffsetIpInterfaceUseAutomaticMetric, useAutomaticMetric ? (byte)1 : (byte)0);
            Marshal.WriteInt32(p, OffsetIpInterfaceMetric, (int)metric);
            uint ret = SetIpInterfaceEntry(p);
            if (ret != NO_ERROR)
            {
                errorCode = ret;
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            errorCode = uint.MaxValue;
            AppLog.Warn("PC-7000", "SetIpInterfaceEntry exception ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                   ": " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    internal static bool TryGetIpInterfaceRow(int ifIndex, out byte[]? row, out uint errorCode)
    {
        row = null;
        errorCode = NO_ERROR;
        IntPtr p = Marshal.AllocHGlobal(IpInterfaceRowSize);
        try
        {
            for (int i = 0; i < IpInterfaceRowSize; i++) Marshal.WriteByte(p, i, 0);
            Marshal.WriteInt16(p, 0, AF_INET);
            uint conv = ConvertInterfaceIndexToLuid((uint)ifIndex, out NET_LUID luid);
            if (conv != NO_ERROR)
            {
                errorCode = conv;
                return false;
            }
            Marshal.WriteInt64(p, 8, (long)luid.Value);
            Marshal.WriteInt32(p, 16, ifIndex);
            uint getResult = GetIpInterfaceEntry(p);
            if (getResult != NO_ERROR)
            {
                errorCode = getResult;
                return false;
            }
            var bytes = new byte[IpInterfaceRowSize];
            Marshal.Copy(p, bytes, 0, bytes.Length);
            row = bytes;
            return true;
        }
        catch (Exception ex)
        {
            errorCode = uint.MaxValue;
            AppLog.Warn("PC-7000", "GetIpInterfaceEntry exception ifIndex=" + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                   ": " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    internal static bool SetIpInterfaceRow(byte[] row, out uint errorCode)
    {
        errorCode = NO_ERROR;
        if (row is null || row.Length < IpInterfaceRowSize)
        {
            errorCode = 87; // ERROR_INVALID_PARAMETER
            return false;
        }
        IntPtr p = Marshal.AllocHGlobal(IpInterfaceRowSize);
        try
        {
            Marshal.Copy(row, 0, p, IpInterfaceRowSize);
            // For IPv4 MIB_IPINTERFACE_ROW SitePrefixLength must be zero.
            Marshal.WriteByte(p, OffsetIpInterfaceSitePrefixLength, 0);
            uint ret = SetIpInterfaceEntry(p);
            errorCode = ret;
            if (ret != NO_ERROR)
            {
                AppLog.Warn("PC-7000", "SetIpInterfaceEntry row restore failed error=" + ret.ToString(CultureInfo.InvariantCulture));
            }
            return ret == NO_ERROR;
        }
        catch (Exception ex)
        {
            errorCode = uint.MaxValue;
            AppLog.Warn("PC-7000", "SetIpInterfaceEntry row restore exception: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    internal static bool FlushDnsCache()
    {
        try
        {
            bool ok = DnsFlushResolverCache();
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                AppLog.Warn("PC-7000", "DnsFlushResolverCache failed win32_error=" + err.ToString(CultureInfo.InvariantCulture));
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-7000", "DnsFlushResolverCache failed: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }

    internal static bool TryGetRouteMetric(bool ipv6, string prefix, int prefixLength, int ifIndex, string? nextHop, out uint metric)
    {
        metric = 0;
        if (prefixLength < 0 || prefixLength > (ipv6 ? 128 : 32)) return false;
        if (ifIndex <= 0) return false;
        if (!IPAddress.TryParse(prefix, out var address)) return false;
        if (ipv6 != (address.AddressFamily == AddressFamily.InterNetworkV6)) return false;
        IPAddress? hop = null;
        if (!string.IsNullOrEmpty(nextHop))
        {
            if (!IPAddress.TryParse(nextHop, out hop)) return false;
            if (ipv6 != (hop.AddressFamily == AddressFamily.InterNetworkV6)) return false;
        }
        var key = new RouteKey
        {
            Ipv6 = ipv6,
            Address = address,
            PrefixLength = prefixLength,
            IfIndex = ifIndex,
            NextHop = hop,
        };
        foreach (var row in ReadForwardRows(ipv6))
        {
            if (!RouteMatches(row, key)) continue;
            metric = row.Metric;
            return true;
        }
        return false;
    }

    private static List<MIB_IPFORWARD_ROW2> ReadForwardRows(bool ipv6)
    {
        uint ret = GetIpForwardTable2(ipv6 ? (ushort)AF_INET6 : (ushort)AF_INET, out IntPtr table);
        if (ret != NO_ERROR)
        {
            throw new PiaStepException("PC-7000", "GetIpForwardTable2 failed: " + ret.ToString(CultureInfo.InvariantCulture));
        }
        var rows = new List<MIB_IPFORWARD_ROW2>();
        if (table == IntPtr.Zero) return rows;
        try
        {
            int rowOffset = IntPtr.Size == 8 ? 8 : 4;
            int rowSize = Marshal.SizeOf<MIB_IPFORWARD_ROW2>();
            int count = Marshal.ReadInt32(table, 0);
            for (int i = 0; i < count; i++)
            {
                rows.Add(Marshal.PtrToStructure<MIB_IPFORWARD_ROW2>(IntPtr.Add(table, rowOffset + i * rowSize)));
            }
        }
        finally
        {
            FreeMibTable(table);
        }
        return rows;
    }

    private static bool RouteMatches(MIB_IPFORWARD_ROW2 row, RouteKey key)
    {
        if ((int)row.InterfaceIndex != key.IfIndex) return false;
        if (row.DestinationPrefix.PrefixLength != key.PrefixLength) return false;
        ushort expectedFamily = key.Ipv6 ? (ushort)AF_INET6 : (ushort)AF_INET;
        if (row.DestinationPrefix.Prefix.si_family != expectedFamily) return false;
        byte[] rowPrefix = SockAddrBytes(row.DestinationPrefix.Prefix, key.Ipv6);
        byte[] wantPrefix = key.Address.GetAddressBytes();
        if (!PrefixEquals(rowPrefix, wantPrefix, key.PrefixLength)) return false;
        if (key.NextHop is not null)
        {
            if (row.NextHop.si_family != expectedFamily) return false;
            byte[] rowNextHop = SockAddrBytes(row.NextHop, key.Ipv6);
            byte[] wantNextHop = key.NextHop.GetAddressBytes();
            if (!BytesEqual(rowNextHop, wantNextHop)) return false;
        }
        return true;
    }

    private static bool PrefixEquals(byte[] a, byte[] b, int prefixLength)
    {
        int fullBytes = prefixLength / 8;
        int remainingBits = prefixLength % 8;
        if (a.Length < fullBytes || b.Length < fullBytes) return false;
        for (int i = 0; i < fullBytes; i++)
        {
            if (a[i] != b[i]) return false;
        }
        if (remainingBits > 0)
        {
            if (a.Length <= fullBytes || b.Length <= fullBytes) return false;
            int mask = 0xFF << (8 - remainingBits);
            if ((a[fullBytes] & mask) != (b[fullBytes] & mask)) return false;
        }
        return true;
    }

    private static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    private static void MaskPrefixBytes(byte[] bytes, int prefixLength)
    {
        int fullBytes = prefixLength / 8;
        int remainingBits = prefixLength % 8;
        if (remainingBits > 0 && fullBytes < bytes.Length)
        {
            bytes[fullBytes] &= (byte)(0xFF << (8 - remainingBits));
            fullBytes++;
        }
        for (int i = fullBytes; i < bytes.Length; i++) bytes[i] = 0;
    }

    private static SOCKADDR_INET BuildSockAddr(AddressFamily family, byte[] bytes)
    {
        var addr = new SOCKADDR_INET();
        if (family == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            addr.si_family = AF_INET;
            addr.ipv4_addr = BitConverter.ToUInt32(bytes, 0);
        }
        else if (family == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            addr.si_family = AF_INET6;
            addr.v6_0 = BitConverter.ToUInt32(bytes, 0);
            addr.v6_1 = BitConverter.ToUInt32(bytes, 4);
            addr.v6_2 = BitConverter.ToUInt32(bytes, 8);
            addr.v6_3 = BitConverter.ToUInt32(bytes, 12);
        }
        else
        {
            throw new PiaStepException("PC-7000", "invalid address family/bytes for route address");
        }
        return addr;
    }

    private static byte[] SockAddrBytes(SOCKADDR_INET addr, bool ipv6)
    {
        if (!ipv6)
        {
            var v4 = new byte[4];
            Buffer.BlockCopy(BitConverter.GetBytes(addr.ipv4_addr), 0, v4, 0, 4);
            return v4;
        }
        return Ipv6Bytes(addr);
    }
}
