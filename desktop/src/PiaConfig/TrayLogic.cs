namespace PiaConfig;

public enum TrayVisualState { Disconnected, Connected, Busy }

/// <summary>Pure tray presentation logic, kept separate so it can be unit tested.</summary>
public static class TrayLogic
{
    public static TrayVisualState VisualState(QuickStatus status, bool busy)
    {
        if (busy) return TrayVisualState.Busy;
        return status.Connected ? TrayVisualState.Connected : TrayVisualState.Disconnected;
    }

    public static string StatusText(QuickStatus status, bool busy)
    {
        if (busy) return "در حال انجام عملیات…";
        if (status.Connected)
        {
            if (!string.IsNullOrEmpty(status.ExitIp))
                return "متصل — " + Ltr(status.Region) + " (IP خروج: " + Ltr(status.ExitIp) + ")";
            return "متصل — " + Ltr(status.Region);
        }
        if (status.ServiceExists || status.ServiceRunning || status.StateExists || status.LeaseExists)
            return "قطع — باقیمانده اتصال قبلی";
        return "قطع";
    }

    private static string Ltr(string value) => "\u2066" + value + "\u2069";

    public static bool NeedsDisconnectPrompt(QuickStatus status)
    {
        return status.Connected || status.ServiceExists || status.ServiceRunning || status.StateExists || status.LeaseExists;
    }

    public static string ConnectMenuLabel(UiSettings settings)
    {
        return string.IsNullOrWhiteSpace(settings.LastRegion) ? "اتصال" : "اتصال به " + Ltr(settings.LastRegion);
    }

    public static string LastErrorOrDefault(IReadOnlyList<string> errors, string fallback)
    {
        for (int i = errors.Count - 1; i >= 0; i--)
        {
            if (!string.IsNullOrWhiteSpace(errors[i])) return errors[i].Trim();
        }
        return fallback;
    }

    /// <summary>
    /// Picks the most useful error line for display: the generic "connection failed on all servers"
    /// line is skipped in favor of the specific underlying error (TLS, timeout, route, cleanup, ...).
    /// </summary>
    public static string BestError(IReadOnlyList<string> output, IReadOnlyList<string> errors, string fallback)
    {
        string? generic = null;
        for (int i = errors.Count - 1; i >= 0; i--)
        {
            var line = (errors[i] ?? "").Trim();
            if (line.Length == 0) continue;
            if (line.Contains("PC-3010", StringComparison.OrdinalIgnoreCase))
            {
                generic ??= line;
                continue;
            }
            return line;
        }
        for (int i = output.Count - 1; i >= 0; i--)
        {
            var line = (output[i] ?? "").Trim();
            if (line.Length == 0) continue;
            if (!line.Contains("ERROR PC-", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.Contains("PC-3010", StringComparison.OrdinalIgnoreCase))
            {
                generic ??= line;
                continue;
            }
            return line;
        }
        if (generic is not null) return generic;
        return LastErrorOrDefault(errors, fallback);
    }
}
