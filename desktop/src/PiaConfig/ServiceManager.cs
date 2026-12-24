using System.IO;

using System.Runtime.InteropServices;
using System.Text.Json;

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
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private static string ScPath => Path.Combine(Environment.SystemDirectory, "sc.exe");
    private static string PsExe => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    public static bool Exists()
    {
        var r = Ps.RunProcess(ScPath, new[] { "query", TunnelName }, null, 15000);
        return r.ExitCode == 0;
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
            var body = "$s = Get-Service -Name " + Ps.Quote(TunnelName) + " -ErrorAction SilentlyContinue; " +
                       "if ($s) { @{ exists = $true; status = [string]$s.Status } } else { @{ exists = $false; status = '' } }";
            var json = Ps.RunPowerShellJson(body, 15000);
            return JsonSerializer.Deserialize<ServiceStatusResult>(json, JsonOpts) ?? new ServiceStatusResult();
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
            "New-Service -Name " + Ps.Quote(tunnelName) + " -BinaryPathName $bp -DisplayName 'PIA Config Tunnel' -StartupType Manual -ErrorAction Stop | Out-Null; " +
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
        try
        {
            var body =
                "$deadline = (Get-Date).AddMilliseconds(" + timeoutMs + "); $s = $null; " +
                "while ((Get-Date) -lt $deadline) { $s = Get-Service -Name " + Ps.Quote(TunnelName) + " -ErrorAction SilentlyContinue; " +
                "if (-not $s -or [string]$s.Status -eq 'Stopped') { break }; Start-Sleep -Milliseconds 300 }; " +
                "$st = ''; if ($s) { $st = [string]$s.Status }; " +
                "@{ exists = [bool]$s; status = $st }";
            var json = Ps.RunPowerShellJson(body, timeoutMs + 10000);
            return JsonSerializer.Deserialize<ServiceStatusResult>(json, JsonOpts) ?? new ServiceStatusResult();
        }
        catch
        {
            return new ServiceStatusResult();
        }
    }

    public static AdapterWaitResult WaitForAdapter(int timeoutMs)
    {
        var body =
            "$deadline = (Get-Date).AddMilliseconds(" + timeoutMs + "); $a = $null; $ip = $null; " +
            "while ((Get-Date) -lt $deadline) { " +
            "$a = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq " + Ps.Quote(TunnelName) + " }) | Select-Object -First 1; " +
            "if ($a -and [string]$a.Status -eq 'Up') { " +
            "$ip = @(Get-NetIPAddress -InterfaceIndex ([int]$a.ifIndex) -AddressFamily IPv4 -ErrorAction SilentlyContinue) | Select-Object -First 1; " +
            "if ($ip) { break } }; Start-Sleep -Milliseconds 400 }; " +
            "if ($a) { @{ found = $true; up = ([string]$a.Status -eq 'Up'); hasIp = [bool]$ip; name = [string]$a.Name; description = [string]$a.InterfaceDescription; status = [string]$a.Status; ifIndex = [int]$a.ifIndex } } " +
            "else { @{ found = $false; up = $false; hasIp = $false; ifIndex = 0 } }";
        var json = Ps.RunPowerShellJson(body, timeoutMs + 10000);
        return JsonSerializer.Deserialize<AdapterWaitResult>(json, JsonOpts) ?? new AdapterWaitResult();
    }

    public static GoneResult WaitGone(int timeoutMs)
    {
        try
        {
            var body =
                "$deadline = (Get-Date).AddMilliseconds(" + timeoutMs + "); $svc = $null; $ad = $null; " +
                "while ((Get-Date) -lt $deadline) { " +
                "$svc = Get-Service -Name " + Ps.Quote(TunnelName) + " -ErrorAction SilentlyContinue; " +
                "$ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq " + Ps.Quote(TunnelName) + " }) | Select-Object -First 1; " +
                "if (-not $svc -and -not $ad) { break }; Start-Sleep -Milliseconds 400 }; " +
                "$st = ''; if ($svc) { $st = [string]$svc.Status }; " +
                "@{ serviceExists = [bool]$svc; adapterExists = [bool]$ad; serviceStatus = $st }";
            var json = Ps.RunPowerShellJson(body, timeoutMs + 10000);
            return JsonSerializer.Deserialize<GoneResult>(json, JsonOpts) ?? new GoneResult();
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
