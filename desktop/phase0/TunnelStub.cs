// Phase 0 service stub: loads tunnel.dll (amneziawg-windows embeddable tunnel
// library) and calls the exported WireGuardTunnelService(conf, serviceName).
// C# 5 compatible (compiled by .NET Framework csc.exe). ASCII only.
using System;
using System.Runtime.InteropServices;

class Program
{
    [DllImport("tunnel.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool WireGuardTunnelService(string confFile, string tunnelName);

    static int Main(string[] args)
    {
        if (args.Length < 3 || args[0] != "/service")
        {
            Console.Error.WriteLine("usage: PIAConfigTunnelStub.exe /service <conf> <serviceName>");
            return 2;
        }
        try
        {
            // amneziawg-windows WireGuardTunnelService(confString, tunnelName)
            // expects the config text, not its path.
            string confText = System.IO.File.ReadAllText(args[1], System.Text.Encoding.UTF8);
            bool ok = WireGuardTunnelService(confText, args[2]);
            return ok ? 0 : 1;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.ToString());
            return 3;
        }
    }
}
