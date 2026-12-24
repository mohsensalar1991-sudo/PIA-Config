using System.Runtime.InteropServices;
using System.Text;

namespace PiaConfig;

internal static class Program
{
    [DllImport("tunnel.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool WireGuardTunnelService(string confText, string tunnelName);

    private static int Main(string[] args)
    {
        if (args.Length >= 3 && args[0] == "/service")
        {
            try
            {
                // amneziawg-windows WireGuardTunnelService expects the config text, not its path.
                string confText = File.ReadAllText(args[1], Encoding.UTF8);
                bool ok = WireGuardTunnelService(confText, args[2]);
                if (!ok) AppLog.Error("PC-9001", "tunnel service exited with failure");
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                AppLog.Error("PC-9000", "tunnel service stub error: " + ex.GetType().Name + ": " + ex.Message);
                return 3;
            }
        }
        return Cli.RunAsync(args).GetAwaiter().GetResult();
    }
}
