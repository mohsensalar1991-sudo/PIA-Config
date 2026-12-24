using System.IO;

using System.Runtime.InteropServices;
using System.Text;

namespace PiaConfig;

internal static class Program
{
    [DllImport("tunnel.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool WireGuardTunnelService(string confText, string tunnelName);

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [STAThread]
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
        if (args.Length == 0)
        {
            HideConsoleIfOwned();
            return TrayApp.Run();
        }
        return Cli.RunAsync(args).GetAwaiter().GetResult();
    }

    /// <summary>When started by double-click (no parent console), hide the console window of this console-subsystem exe.</summary>
    private static void HideConsoleIfOwned()
    {
        try
        {
            var list = new uint[4];
            uint count = GetConsoleProcessList(list, (uint)list.Length);
            IntPtr hwnd = GetConsoleWindow();
            if (count == 1 && hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, 0);
            }
        }
        catch
        {
        }
    }
}
