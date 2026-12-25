namespace PiaConfig;

public enum TrayVisualState { Ready, Connected, Disconnected, Connecting, Busy }

/// <summary>Pure tray presentation logic, kept separate so it can be unit tested.</summary>
public static class TrayLogic
{
    public static TrayVisualState VisualState(QuickStatus status, bool busy, bool connecting = false, bool userDisconnected = false)
    {
        if (busy) return connecting ? TrayVisualState.Connecting : TrayVisualState.Busy;
        if (status.Connected) return TrayVisualState.Connected;
        if (userDisconnected) return TrayVisualState.Disconnected;
        return TrayVisualState.Ready;
    }

    public static string ConnectedServerName(QuickStatus status)
    {
        if (!string.IsNullOrWhiteSpace(status.ServerCn)) return status.ServerCn.Trim();
        if (!string.IsNullOrWhiteSpace(status.ServerIp)) return status.ServerIp.Trim();
        return "";
    }

    public static string ConnectedLabel(QuickStatus status)
    {
        var server = ConnectedServerName(status);
        return server.Length > 0 ? "متصل — " + Ltr(server) : "متصل";
    }

    public static string StatusText(QuickStatus status, bool busy)
    {
        if (busy) return "در حال انجام عملیات…";
        if (status.Connected)
        {
            var server = ConnectedServerName(status);
            var serverPart = server.Length > 0 ? " — " + Ltr(server) : "";
            if (!string.IsNullOrEmpty(status.ExitIp))
                return "متصل — " + Ltr(status.Region) + serverPart + " (IP خروج: " + Ltr(status.ExitIp) + ")";
            return "متصل — " + Ltr(status.Region) + serverPart;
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
