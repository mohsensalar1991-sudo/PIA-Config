using System.IO;

using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;

namespace PiaConfig;

public static class AppPaths
{
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PiaConfig");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string CredentialsFile => Path.Combine(DataDir, "credentials.dat");
    public static string StateFile => Path.Combine(DataDir, "state.json");
    public static string SessionConf => Path.Combine(DataDir, "session.conf");
    public static string ServerlistCache => Path.Combine(DataDir, "serverlist-v7.json");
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
            bool created = false;
            if (!Directory.Exists(DataDir))
            {
                Directory.CreateDirectory(DataDir);
                created = true;
            }
            if (created) RestrictAcl(DataDir, directory: true);
            if (!Directory.Exists(LogDir)) Directory.CreateDirectory(LogDir);
        }
        catch
        {
            // logging and commands report failures themselves; directory creation is best effort
        }
    }

    public static void RestrictAcl(string path, bool directory)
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
            if (p != null)
            {
                p.WaitForExit(10000);
            }
        }
        catch
        {
            // ACL hardening is best effort; failures are visible in logs/tests
        }
    }
}
