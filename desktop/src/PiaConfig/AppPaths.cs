using System.IO;

using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;

namespace PiaConfig;

public static class AppPaths
{
    private static readonly object AclGate = new();
    private static bool _dataDirAclDone;
    private static bool _logDirAclDone;

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PiaConfig");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string CredentialsFile => Path.Combine(DataDir, "credentials.dat");
    public static string StateFile => Path.Combine(DataDir, "state.json");
    public static string LeaseFile => Path.Combine(DataDir, "tunnel-lease.json");
    public static string WatchdogStateFile => Path.Combine(DataDir, "watchdog-state.json");
    public static string SessionConf => Path.Combine(DataDir, "session.conf");
    public static string ServerlistCache => Path.Combine(DataDir, "serverlist-v7.json");
    public static string UsageFile => Path.Combine(DataDir, "usage.json");
    public static string LogFile => Path.Combine(LogDir, "pia-config.log");
    public static string ExePath => Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "PiaConfig.exe";
    public static string BaseDir => AppContext.BaseDirectory;
    public static string PiaCaFile => Path.Combine(BaseDir, "ca.rsa.4096.crt");

    public static string Version
    {
        get
        {
            try
            {
                var info = typeof(AppPaths).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (!string.IsNullOrWhiteSpace(info))
                {
                    int plus = info.IndexOf('+');
                    return plus > 0 ? info.Substring(0, plus) : info;
                }
                return typeof(AppPaths).Assembly.GetName().Version?.ToString() ?? "0.0.0";
            }
            catch
            {
                return "0.0.0";
            }
        }
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static void EnsureDataDir()
    {
        try
        {
            lock (AclGate)
            {
                bool createdData = false;
                if (!Directory.Exists(DataDir))
                {
                    Directory.CreateDirectory(DataDir);
                    createdData = true;
                }
                // Harden the ACL even if the directory already existed (for example pre-created by another user).
                // Try once per process; a fresh process retries if a previous attempt failed.
                if (createdData || !_dataDirAclDone)
                {
                    RestrictAcl(DataDir, directory: true);
                    _dataDirAclDone = true;
                }
                bool createdLog = false;
                if (!Directory.Exists(LogDir))
                {
                    Directory.CreateDirectory(LogDir);
                    createdLog = true;
                }
                if (createdLog || !_logDirAclDone)
                {
                    RestrictAcl(LogDir, directory: true);
                    _logDirAclDone = true;
                }
            }
        }
        catch
        {
            // logging and commands report failures themselves; directory creation is best effort
        }
    }

    public static bool RestrictAcl(string path, bool directory)
    {
        try
        {
            var perm = directory ? "(OI)(CI)F" : "F";
            var psi = new ProcessStartInfo("icacls.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add(path);
            psi.ArgumentList.Add("/inheritance:r");
            psi.ArgumentList.Add("/grant:r");
            psi.ArgumentList.Add("*S-1-5-18:" + perm);
            psi.ArgumentList.Add("*S-1-5-32-544:" + perm);
            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(10000))
            {
                try { p.Kill(); } catch { }
                return false;
            }
            p.WaitForExit();
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
