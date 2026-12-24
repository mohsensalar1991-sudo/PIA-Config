using System.IO;

using System.Diagnostics;
using System.Text;

namespace PiaConfig;

public static class Ps
{
    public static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    public static (int ExitCode, string StdOut, string StdErr) RunProcess(string fileName, IEnumerable<string> args, string? stdin = null, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin != null,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        var outSb = new StringBuilder();
        var errSb = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) outSb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };
        try
        {
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (stdin != null)
            {
                p.StandardInput.Write(stdin);
                p.StandardInput.Close();
            }
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return (-1, outSb.ToString(), errSb.ToString() + " [timeout]");
            }
            p.WaitForExit();
            return (p.ExitCode, outSb.ToString(), errSb.ToString());
        }
        catch (Exception ex)
        {
            return (-2, outSb.ToString(), ex.Message);
        }
    }

    public static string RunPowerShellJson(string body, int timeoutMs = 30000)
    {
        var script =
            "$ErrorActionPreference='Stop'; " +
            "$r = & { " + body + " }; " +
            "$j = ConvertTo-Json -InputObject $r -Depth 6 -Compress; " +
            "[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($j))";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var psExe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var (code, stdout, stderr) = RunProcess(psExe, new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded }, null, timeoutMs);
        if (code != 0)
        {
            throw new PiaStepException("PC-7000", "PowerShell operation failed: " + FirstLine(stderr + "\n" + stdout));
        }
        var b64 = stdout.Trim();
        if (b64.Length == 0)
        {
            throw new PiaStepException("PC-7000", "PowerShell returned no data");
        }
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(b64));
        }
        catch (Exception ex)
        {
            throw new PiaStepException("PC-7000", "PowerShell returned invalid data", ex);
        }
    }

    private static string FirstLine(string s)
    {
        foreach (var l in s.Split('\n'))
        {
            var t = l.Trim();
            if (t.Length > 0) return t.Length > 220 ? t.Substring(0, 220) : t;
        }
        return "";
    }
}
