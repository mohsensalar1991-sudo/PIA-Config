using System.IO;

using System.Runtime.InteropServices;

namespace PiaConfig;

public sealed class AdapterWaitResult
{
    public bool Found { get; set; }
    public bool Up { get; set; }
    public bool HasIp { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "";
    public int IfIndex { get; set; }
}

public sealed class ServiceStatusResult
{
    public bool Exists { get; set; }
    public string Status { get; set; } = "";
}

public sealed class GoneResult
{
    public bool ServiceExists { get; set; }
    public bool AdapterExists { get; set; }
    public string ServiceStatus { get; set; } = "";
}

public static class ServiceManager
{
    public const string TunnelName = "PIAConfigTunnel";
    private static string ScPath => Path.Combine(Environment.SystemDirectory, "sc.exe");

    public static bool Exists()
    {
        return NativeQuery(TunnelName).Exists;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    private const uint SC_MANAGER_CONNECT = 0x0001;
    private const uint SERVICE_QUERY_STATUS = 0x0004;
    private const uint SERVICE_RUNNING = 4;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenServiceW(IntPtr hSCManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr hService, out SERVICE_STATUS serviceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    /// <summary>Fast native service query (no PowerShell/sc.exe process) for UI status display.</summary>
    public static (bool Exists, bool Running) NativeQuery(string name)
    {
        try
        {
            IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return (false, false);
            try
            {
                IntPtr svc = OpenServiceW(scm, name, SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero) return (false, false);
                try
                {
                    if (!QueryServiceStatus(svc, out var status)) return (true, false);
                    return (true, status.dwCurrentState == SERVICE_RUNNING);
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }
        catch
        {
            return (false, false);
        }
    }

    public static ServiceStatusResult Status()
    {
        try
        {
            var q = NativeQuery(TunnelName);
            return new ServiceStatusResult
            {
                Exists = q.Exists,
                Status = q.Exists ? (q.Running ? "Running" : "Stopped") : "",
            };
        }
        catch
        {
            return new ServiceStatusResult();
        }
    }

    public static void Install(string exePath, string confPath, string tunnelName)
    {
        var binPath = "\"" + exePath + "\" /service \"" + confPath + "\" " + tunnelName;
        var body =
            "$bp = " + Ps.Quote(binPath) + "; " +
            "New-Service -Name " + Ps.Quote(tunnelName) + " -BinaryPathName $bp -DisplayName 'PiaConfig Tunnel' -StartupType Manual -ErrorAction Stop | Out-Null; " +
            "& sc.exe sidtype " + tunnelName + " unrestricted | Out-Null; " +
            "& sc.exe config " + tunnelName + " depend= Nsi/TcpIp | Out-Null; " +
            "@{ ok = $true }";
        Ps.RunPowerShellJson(body, 25000);
    }

    public static void Start()
    {
        var r = Ps.RunProcess(ScPath, new[] { "start", TunnelName }, null, 20000);
        if (r.ExitCode != 0 && r.ExitCode != 1056)
        {
            var detail = FirstLine(r.StdOut + " " + r.StdErr);
            throw new PiaStepException("PC-3002", "starting tunnel service failed: " + detail);
        }
    }

    public static void Stop()
    {
        Ps.RunProcess(ScPath, new[] { "stop", TunnelName }, null, 15000);
    }

    public static void Delete()
    {
        Ps.RunProcess(ScPath, new[] { "delete", TunnelName }, null, 15000);
    }

    public static ServiceStatusResult WaitStopped(int timeoutMs)
    {
        var deadline = Environment.TickCount64 + Math.Max(0, timeoutMs);
        while (true)
        {
            var q = NativeQuery(TunnelName);
            var result = new ServiceStatusResult
            {
                Exists = q.Exists,
                Status = q.Exists ? (q.Running ? "Running" : "Stopped") : "",
            };
            if (!result.Exists || !q.Running) return result;
            if (Environment.TickCount64 >= deadline) return result;
            Thread.Sleep(150);
        }
    }

    public static AdapterWaitResult WaitForAdapter(int timeoutMs, CancellationToken cancelToken = default)
    {
        var deadline = Environment.TickCount64 + Math.Max(0, timeoutMs);
        AdapterWaitResult? last = null;
        while (true)
        {
            if (cancelToken.IsCancellationRequested) throw new OperationCanceledException(cancelToken);
            if (NetworkOps.TryGetAdapter(TunnelName, out var adapter) && adapter is not null)
            {
                last = adapter;
                if (adapter.Up && adapter.HasIp) return adapter;
            }
            if (Environment.TickCount64 >= deadline) return last ?? new AdapterWaitResult();
            Thread.Sleep(250);
        }
    }

    public static GoneResult WaitGone(int timeoutMs)
    {
        try
        {
            var deadline = Environment.TickCount64 + Math.Max(0, timeoutMs);
            while (true)
            {
                var service = NativeQuery(TunnelName);
                bool adapterExists = NetworkOps.TryGetAdapter(TunnelName, out _);
                var result = new GoneResult
                {
                    ServiceExists = service.Exists,
                    AdapterExists = adapterExists,
                    ServiceStatus = service.Exists ? (service.Running ? "Running" : "Stopped") : "",
                };
                if (!result.ServiceExists && !result.AdapterExists) return result;
                if (Environment.TickCount64 >= deadline) return result;
                Thread.Sleep(200);
            }
        }
        catch
        {
            // if the check itself failed, report pessimistically so callers verify again
            return new GoneResult { ServiceExists = Exists(), AdapterExists = false, ServiceStatus = "" };
        }
    }

    private static string FirstLine(string s)
    {
        foreach (var l in s.Split('\n'))
        {
            var t = l.Trim();
            if (t.Length > 0) return t.Length > 200 ? t.Substring(0, 200) : t;
        }
        return "";
    }
}
