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
    private static extern uint ConvertInterfaceIndexToLuid(uint interfaceIndex, out NET_LUID interfaceLuid);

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
        IntPtr p = Marshal.AllocHGlobal(256);
        try
        {
            for (int i = 0; i < 256; i++) Marshal.WriteByte(p, i, 0);
            // MIB_IPINTERFACE_ROW: Family at 0, InterfaceLuid at 8, InterfaceIndex at 16, Metric at 148.
            Marshal.WriteInt16(p, 0, AF_INET);
            NET_LUID luid;
            uint conv = ConvertInterfaceIndexToLuid((uint)ifIndex, out luid);
            if (conv != NO_ERROR)
            {
                int indexFallback = ReadRegistryMetric(interfaceId);
                return indexFallback >= 0 ? indexFallback : 25;
            }
            Marshal.WriteInt64(p, 8, (long)luid.Value);
            Marshal.WriteInt32(p, 16, ifIndex);
            uint ret = GetIpInterfaceEntry(p);
            if (ret == NO_ERROR)
            {
                int metric = Marshal.ReadInt32(p, 148);
                if (metric >= 0 && metric < 1000000) return metric;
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
}
