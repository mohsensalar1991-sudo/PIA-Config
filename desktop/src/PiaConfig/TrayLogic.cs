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
                return "متصل — " + status.Region + " (IP خروج: " + status.ExitIp + ")";
            return "متصل — " + status.Region;
        }
        if (status.ServiceExists || status.ServiceRunning || status.StateExists)
            return "قطع — باقیماندهٔ اتصال قبلی";
        return "قطع";
    }

    public static bool NeedsDisconnectPrompt(QuickStatus status)
    {
        return status.Connected || status.ServiceExists || status.ServiceRunning || status.StateExists;
    }

    public static string ConnectMenuLabel(UiSettings settings)
    {
        return string.IsNullOrWhiteSpace(settings.LastRegion) ? "اتصال" : "اتصال به " + settings.LastRegion;
    }

    public static string LastErrorOrDefault(IReadOnlyList<string> errors, string fallback)
    {
        for (int i = errors.Count - 1; i >= 0; i--)
        {
            if (!string.IsNullOrWhiteSpace(errors[i])) return errors[i].Trim();
        }
        return fallback;
    }
}
