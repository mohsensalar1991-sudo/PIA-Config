namespace PiaConfig;

public enum TrayVisualState { Ready, Connected, Disconnected, Connecting, Busy, Error }

/// <summary>Pure tray presentation logic, kept separate so it can be unit tested.</summary>
public static class TrayLogic
{
    public static TrayVisualState VisualState(QuickStatus status, bool busy, bool connecting = false, bool userDisconnected = false, bool error = false)
    {
        if (busy) return connecting ? TrayVisualState.Connecting : TrayVisualState.Busy;
        if (error) return TrayVisualState.Error;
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

    public static string ConnectedLabel(QuickStatus status, string? displayName = null)
    {
        var server = !string.IsNullOrWhiteSpace(displayName) ? displayName.Trim() : ConnectedServerName(status);
        return server.Length > 0 ? "متصل - " + Ltr(server) : "متصل";
    }

    public static string StatusText(QuickStatus status, bool busy, string? displayName = null)
    {
        if (busy) return "در حال انجام عملیات…";
        if (status.Connected) return ConnectedLabel(status, displayName);
        if (status.ServiceExists || status.ServiceRunning || status.StateExists || status.LeaseExists)
            return "قطع — باقیمانده اتصال قبلی";
        return "قطع";
    }

    private static string Ltr(string value) => "\u2066" + value + "\u2069";

    public static bool NeedsDisconnectPrompt(QuickStatus status)
    {
        return status.Connected || status.ServiceExists || status.ServiceRunning || status.StateExists || status.LeaseExists;
    }

    public const int CleanupRetryBaseDelayMs = 5000;
    public const int CleanupRetryMaxDelayMs = 30000;

    public const string ExitChoiceAsk = "ask";
    public const string ExitChoiceDisconnect = "disconnect";
    public const string ExitChoiceKeep = "keep";
    public const string RememberExitText = "همیشه همین انتخاب را انجام بده";

    public static string NormalizeExitChoice(string? value)
    {
        var normalized = (value ?? "").Trim().ToLowerInvariant();
        return normalized is ExitChoiceDisconnect or ExitChoiceKeep ? normalized : ExitChoiceAsk;
    }

    /// <summary>True to disconnect on exit, false to keep the tunnel, null to ask the user.</summary>
    public static bool? RememberedExitDisconnect(string? exitChoice)
    {
        return NormalizeExitChoice(exitChoice) switch
        {
            ExitChoiceDisconnect => true,
            ExitChoiceKeep => false,
            _ => null,
        };
    }

    public static string ExitChoiceSetting(bool disconnect, bool remember)
    {
        if (!remember) return ExitChoiceAsk;
        return disconnect ? ExitChoiceDisconnect : ExitChoiceKeep;
    }

    /// <summary>Short capped backoff between automatic cleanup retries after a failed reconnect.</summary>
    public static int CleanupRetryDelayMs(int attempt)
    {
        int exponent = Math.Clamp(attempt - 1, 0, 3);
        long delay = (long)CleanupRetryBaseDelayMs << exponent;
        return (int)Math.Min(CleanupRetryMaxDelayMs, delay);
    }

    public static bool IsToggleClickAction(string? action)
    {
        return string.Equals((action ?? "").Trim(), "toggle", StringComparison.OrdinalIgnoreCase);
    }

    public static string ConnectMenuLabel(UiSettings settings, string? displayLabel = null)
    {
        if (string.IsNullOrWhiteSpace(settings.LastRegion)) return "اتصال";
        var label = string.IsNullOrWhiteSpace(displayLabel) ? settings.LastRegion : displayLabel.Trim();
        return "اتصال به " + Ltr(label);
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
