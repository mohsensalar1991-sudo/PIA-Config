using System.IO;

using System.Globalization;

namespace PiaConfig;

public static class AppLog
{
    private static readonly object Gate = new();

    public static void Info(string code, string message) => Write("INFO", code, message);
    public static void Warn(string code, string message) => Write("WARN", code, message);
    public static void Error(string code, string message) => Write("ERR", code, message);

    private static void Write(string level, string code, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                var path = AppPaths.LogFile;
                Rotate(path);
                var line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-ddTHH:mm:ss.fffZ} [{1}] [{2}] {3}{4}",
                    DateTime.UtcNow, level, code, message, Environment.NewLine);
                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // logging must never crash the app
        }
    }

    private static void Rotate(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 1_000_000)
            {
                var p1 = path + ".1";
                var p2 = path + ".2";
                if (File.Exists(p2)) File.Delete(p2);
                if (File.Exists(p1)) File.Move(p1, p2);
                File.Move(path, p1);
            }
        }
        catch
        {
        }
    }

    public static List<string> GetRecentErrors(string path, int max = 12)
    {
        var res = new List<string>();
        try
        {
            if (!File.Exists(path)) return res;
            var lines = File.ReadAllLines(path);
            for (int i = lines.Length - 1; i >= 0 && res.Count < max; i--)
            {
                if (lines[i].Contains(" [ERR] ", StringComparison.Ordinal) || lines[i].Contains(" [WARN] ", StringComparison.Ordinal))
                {
                    res.Add(lines[i]);
                }
            }
            res.Reverse();
        }
        catch
        {
        }
        return res;
    }
}
