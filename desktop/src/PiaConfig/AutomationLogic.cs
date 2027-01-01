using System.Globalization;

namespace PiaConfig;

public enum AutoConnectDecision
{
    Disabled,
    AlreadyConnected,
    NoCredentials,
    NoTarget,
    Connect,
}

public sealed record AutoConnectPlan(
    AutoConnectDecision Decision,
    string RegionId = "",
    string ServerIp = "",
    string ServerCn = "",
    string Source = "");

public sealed record StartupRecoveryOutcome(
    bool PreviousConnectionActive,
    string Region,
    string ServerIp,
    string ServerCn)
{
    public static StartupRecoveryOutcome Empty { get; } = new(false, "", "", "");
}

/// <summary>
/// Pure scheduling and launch-connection policy for wave 2.3 (Snooze, auto-connect on launch,
/// scheduled background refresh/tests). Kept free of I/O and WPF so every decision is unit tested.
/// </summary>
public static class AutomationLogic
{
    public static readonly int[] SnoozeMinutesOptions = { 5, 30, 120 };
    public static readonly int[] ScheduledListRefreshHourOptions = { 6, 12, 24 };
    public static readonly int[] ScheduledHealthHourOptions = { 1, 6, 24 };
    public const int DefaultScheduledListRefreshHours = 6;
    public const int DefaultScheduledHealthHours = 6;

    public const int AutoConnectMaxAttempts = 3;
    public const int AutoConnectRetryBaseDelayMs = 5000;
    public const int AutoConnectRetryMaxDelayMs = 30000;

    public const int BackgroundBusyRetryMinutes = 5;
    public const int BackgroundFailureRetryMinutes = 15;

    public static int NormalizeSnoozeMinutes(int minutes)
    {
        return Array.IndexOf(SnoozeMinutesOptions, minutes) >= 0 ? minutes : SnoozeMinutesOptions[0];
    }

    public static bool IsSnoozeActive(DateTimeOffset? snoozeUntilUtc, DateTimeOffset now)
    {
        return snoozeUntilUtc.HasValue && snoozeUntilUtc.Value > now;
    }

    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        long totalHours = (long)Math.Floor(remaining.TotalHours);
        if (totalHours >= 1)
        {
            return totalHours.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   remaining.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   remaining.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }
        return remaining.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
               remaining.Seconds.ToString("00", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Decides whether a launch should connect automatically. A previous active connection
    /// (state/lease from before exit, sleep or restart) takes priority over the last saved server
    /// when both are present; the function itself never performs any network work.
    /// </summary>
    public static AutoConnectPlan DecideLaunchAutoConnect(
        bool enabled,
        bool alreadyConnected,
        bool hasCredentials,
        string? lastRegion,
        string? lastServerIp,
        string? lastServerCn,
        string? previousRegion,
        string? previousServerIp,
        string? previousServerCn,
        bool previousConnectionActive)
    {
        if (!enabled) return new AutoConnectPlan(AutoConnectDecision.Disabled);
        if (alreadyConnected) return new AutoConnectPlan(AutoConnectDecision.AlreadyConnected);
        string region = "";
        string ip = "";
        string cn = "";
        string source = "";
        if (previousConnectionActive && !string.IsNullOrWhiteSpace(previousRegion))
        {
            region = previousRegion!.Trim();
            ip = (previousServerIp ?? "").Trim();
            cn = (previousServerCn ?? "").Trim();
            source = "previous";
        }
        else
        {
            region = (lastRegion ?? "").Trim();
            ip = (lastServerIp ?? "").Trim();
            cn = (lastServerCn ?? "").Trim();
            source = "last";
        }
        if (region.Length == 0) return new AutoConnectPlan(AutoConnectDecision.NoTarget);
        if (!hasCredentials) return new AutoConnectPlan(AutoConnectDecision.NoCredentials, region, ip, cn, source);
        return new AutoConnectPlan(AutoConnectDecision.Connect, region, ip, cn, source);
    }

    /// <summary>Exponential retry delay after a failed automatic attempt (1-based failed attempt).</summary>
    public static int AutoConnectRetryDelayMs(int failedAttempt)
    {
        int exponent = Math.Clamp(failedAttempt - 1, 0, 3);
        long delay = (long)AutoConnectRetryBaseDelayMs << exponent;
        return (int)Math.Min(AutoConnectRetryMaxDelayMs, delay);
    }

    public static int NormalizeScheduledListRefreshHours(int hours)
    {
        return Array.IndexOf(ScheduledListRefreshHourOptions, hours) >= 0
            ? hours
            : DefaultScheduledListRefreshHours;
    }

    public static int NormalizeScheduledHealthHours(int hours)
    {
        return Array.IndexOf(ScheduledHealthHourOptions, hours) >= 0
            ? hours
            : DefaultScheduledHealthHours;
    }

    public static DateTimeOffset NextScheduledRun(DateTimeOffset now, int intervalHours)
    {
        return now.AddHours(Math.Clamp(intervalHours, 1, 24 * 7));
    }

    public static DateTimeOffset NextScheduledRetry(DateTimeOffset now, int retryMinutes)
    {
        return now.AddMinutes(Math.Clamp(retryMinutes, 1, 24 * 60));
    }

    public static bool IsScheduledTaskDue(DateTimeOffset? nextRunUtc, DateTimeOffset now)
    {
        return nextRunUtc.HasValue && nextRunUtc.Value <= now;
    }
}
