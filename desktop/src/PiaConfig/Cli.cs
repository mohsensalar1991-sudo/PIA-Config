using System.Text;

namespace PiaConfig;

public static class Cli
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 2;
        }
        var cmd = args[0].ToLowerInvariant();
        try
        {
            switch (cmd)
            {
                case "login":
                    return await LoginAsync();
                case "servers":
                    return await ServersAsync();
                case "connect":
                    if (args.Length < 2) return Usage("connect requires <region>");
                    return await new ConnectionManager().ConnectAsync(args[1], detachedAfterConnect: true);
                case "disconnect":
                    return await new ConnectionManager().DisconnectAsync();
                case "watchdog":
                    if (args.Length != 1) return Usage("watchdog takes no arguments");
                    return await WatchdogRunner.RunAsync();
                case "status":
                    return await new ConnectionManager().StatusAsync();
                case "diagnose":
                    return await new ConnectionManager().DiagnoseAsync();
                case "help":
                case "-h":
                case "--help":
                    PrintUsage();
                    return 0;
                default:
                    return Usage("unknown command: " + args[0]);
            }
        }
        catch (PiaStepException ex)
        {
            AppLog.Error(ex.Code, ex.Message);
            Console.Error.WriteLine("ERROR " + ex.Code + ": " + ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-9999", ex.GetType().Name + ": " + ex.Message);
            Console.Error.WriteLine("ERROR PC-9999: " + ex.Message);
            return 1;
        }
    }

    private static int Usage(string message)
    {
        Console.Error.WriteLine("ERROR PC-9002: " + message);
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("PiaConfig - PIA AmneziaWG desktop core");
        Console.WriteLine("Usage:");
        Console.WriteLine("  PiaConfig.exe                       Start the tray icon interface (no window needed)");
        Console.WriteLine("  PiaConfig.exe login                 Store PIA credentials (DPAPI encrypted)");
        Console.WriteLine("  PiaConfig.exe servers               List regions with AWG servers");
        Console.WriteLine("  PiaConfig.exe connect <region>      Connect to a region (up to 3 servers)");
        Console.WriteLine("  PiaConfig.exe disconnect            Remove the tunnel and restore routes/DNS");
        Console.WriteLine("  PiaConfig.exe status                Show connection state (0=connected, 2=not connected)");
        Console.WriteLine("  PiaConfig.exe diagnose              Print JSON diagnostics (no secrets)");
        Console.WriteLine("  PiaConfig.exe watchdog              Run one internal tunnel watchdog tick (fixed arguments only)");
    }

    private static async Task<int> LoginAsync()
    {
        AppPaths.EnsureDataDir();
        string? user;
        string? pass;
        if (Console.IsInputRedirected)
        {
            user = Console.In.ReadLine();
            pass = Console.In.ReadLine();
        }
        else
        {
            Console.Write("PIA username: ");
            user = Console.ReadLine();
            Console.Write("PIA password: ");
            pass = ReadPasswordMasked();
            Console.WriteLine();
        }
        user = (user ?? "").Trim();
        pass ??= "";
        if (user.Length == 0 || pass.Length == 0)
        {
            Console.Error.WriteLine("ERROR PC-1002: username and password are required.");
            return 1;
        }
        try
        {
            await PiaSession.GetTokenAsync(user, pass, forceRefresh: true);
        }
        catch (PiaStepException ex)
        {
            AppLog.Error(ex.Code, "login failed: " + ex.Message);
            Console.Error.WriteLine("ERROR " + ex.Code + ": login failed: " + ex.Message);
            return 1;
        }
        CredentialStore.Save(user, pass);
        AppLog.Info("PC-1000", "login succeeded");
        Console.WriteLine("Logged in. Credentials stored encrypted with DPAPI.");
        return 0;
    }

    private static string ReadPasswordMasked()
    {
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0)
                {
                    sb.Length--;
                    Console.Write("\b \b");
                }
                continue;
            }
            if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
                Console.Write('*');
            }
        }
        return sb.ToString();
    }

    private static async Task<int> ServersAsync()
    {
        var list = await PiaApi.GetServerListAsync();
        if (list.FromCache && !list.UsingFreshCache) Console.WriteLine("Note: server list loaded from cache.");
        var regions = list.Regions.Where(r => r.AwgServers.Count > 0)
            .OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var displayNames = ServerNaming.BuildNames(ServerHealthLogic.Flatten(regions));
        Console.WriteLine("AWG regions: " + regions.Count);
        Console.WriteLine("REGION_ID | NAME | COUNTRY | AWG_SERVERS | SERVER_NAMES");
        foreach (var r in regions)
        {
            var names = r.AwgServers
                .Select(s => displayNames.TryGetValue(ServerHealthLogic.ServerKey(r.Id, s), out var n) ? n : "")
                .Where(n => n.Length > 0)
                .ToList();
            Console.WriteLine(r.Id + " | " + r.Name + " | " + r.Country + " | " + r.AwgServers.Count + " | " + string.Join(", ", names));
        }
        return 0;
    }
}
