using System.IO;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

/// <summary>Persisted Snooze timer and background schedule state (no secrets).</summary>
public sealed class AutomationState
{
    public int Version { get; set; } = 1;
    public DateTimeOffset? SnoozeUntilUtc { get; set; }
    public DateTimeOffset? SnoozeStartedAtUtc { get; set; }
    public string SnoozeRegion { get; set; } = "";
    public string SnoozeServerIp { get; set; } = "";
    public string SnoozeServerCn { get; set; } = "";
    public DateTimeOffset? NextScheduledListRefreshUtc { get; set; }
    public DateTimeOffset? NextScheduledHealthTestUtc { get; set; }
    public int ScheduledListRefreshHours { get; set; }
    public int ScheduledHealthTestHours { get; set; }

    public bool HasSnooze => SnoozeUntilUtc.HasValue && !string.IsNullOrWhiteSpace(SnoozeRegion);
}

public static class AutomationStateStore
{
    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "automation-state.json");

    private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static AutomationState Load(string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (!File.Exists(p)) return Sanitize(new AutomationState());
            var loaded = JsonSerializer.Deserialize<AutomationState>(File.ReadAllText(p), ReadOpts);
            return Sanitize(loaded ?? new AutomationState());
        }
        catch
        {
            return Sanitize(new AutomationState());
        }
    }

    public static void Save(AutomationState state, string? path = null)
    {
        try
        {
            if (state is null) return;
            var clean = Sanitize(state);
            var p = path ?? DefaultPath;
            if (path is null) AppPaths.EnsureDataDir();
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(clean, WriteOpts), new UTF8Encoding(false));
            File.Move(tmp, p, true);
            if (path is null) AppPaths.RestrictAcl(p, directory: false);
        }
        catch
        {
            // automation state is best effort; failures never break the app
        }
    }

    public static AutomationState Sanitize(AutomationState? state)
    {
        var clean = state ?? new AutomationState();
        clean.Version = 1;
        clean.SnoozeRegion = (clean.SnoozeRegion ?? "").Trim();
        clean.SnoozeServerIp = (clean.SnoozeServerIp ?? "").Trim();
        clean.SnoozeServerCn = (clean.SnoozeServerCn ?? "").Trim();
        if (!clean.SnoozeUntilUtc.HasValue || clean.SnoozeUntilUtc.Value == DateTimeOffset.MinValue ||
            clean.SnoozeRegion.Length == 0)
        {
            clean.SnoozeUntilUtc = null;
            clean.SnoozeStartedAtUtc = null;
            clean.SnoozeRegion = "";
            clean.SnoozeServerIp = "";
            clean.SnoozeServerCn = "";
        }
        clean.NextScheduledListRefreshUtc = NormalizeTimestamp(clean.NextScheduledListRefreshUtc);
        clean.NextScheduledHealthTestUtc = NormalizeTimestamp(clean.NextScheduledHealthTestUtc);
        clean.ScheduledListRefreshHours = clean.ScheduledListRefreshHours > 0
            ? AutomationLogic.NormalizeScheduledListRefreshHours(clean.ScheduledListRefreshHours)
            : 0;
        clean.ScheduledHealthTestHours = clean.ScheduledHealthTestHours > 0
            ? AutomationLogic.NormalizeScheduledHealthHours(clean.ScheduledHealthTestHours)
            : 0;
        return clean;
    }

    private static DateTimeOffset? NormalizeTimestamp(DateTimeOffset? value)
    {
        if (!value.HasValue) return null;
        if (value.Value == DateTimeOffset.MinValue) return null;
        try
        {
            return value.Value.ToUniversalTime();
        }
        catch
        {
            return null;
        }
    }
}
