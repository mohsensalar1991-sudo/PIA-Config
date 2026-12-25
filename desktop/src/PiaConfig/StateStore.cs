using System.Globalization;
using System.IO;

using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class PiaState
{
    public string Status { get; set; } = "connecting";
    public string Region { get; set; } = "";
    public string ServerIp { get; set; } = "";
    public string ServerCn { get; set; } = "";
    public int ServerPort { get; set; }
    public string PeerIp { get; set; } = "";
    public List<string> DnsServers { get; set; } = new();
    public int TunnelIfIndex { get; set; }
    public string EndpointIp { get; set; } = "";
    public int EndpointIfIndex { get; set; }
    public string EndpointNextHop { get; set; } = "";
    public string ExitPublicIp { get; set; } = "";
    public string BaselinePublicIp { get; set; } = "";
    public List<string> BaselineRoutes { get; set; } = new();
    public List<string> BaselineDns { get; set; } = new();
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public enum StateFileStatus { Missing, Valid, Corrupt }

public sealed class StateReadResult
{
    public StateFileStatus Status { get; init; }
    public PiaState? State { get; init; }
}

public static class StateStore
{
    public const string QuarantinePrefix = "state.corrupt-";
    public const string QuarantineSuffix = ".json";
    public const int MaxQuarantineFiles = 5;

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static StateReadResult Inspect(string? path = null)
    {
        var file = path ?? AppPaths.StateFile;
        try
        {
            if (!File.Exists(file)) return new StateReadResult { Status = StateFileStatus.Missing };
            var state = JsonSerializer.Deserialize<PiaState>(File.ReadAllText(file), ReadOpts);
            if (state is null) return new StateReadResult { Status = StateFileStatus.Corrupt };
            return new StateReadResult { Status = StateFileStatus.Valid, State = state };
        }
        catch
        {
            return new StateReadResult { Status = File.Exists(file) ? StateFileStatus.Corrupt : StateFileStatus.Missing };
        }
    }

    public static PiaState? Load(string? path = null)
    {
        return Inspect(path).State;
    }

    /// <summary>
    /// Atomically renames a corrupted state.json to a timestamped quarantine file in the same
    /// directory and keeps at most <paramref name="maxFiles"/> historical quarantine files.
    /// The original file content is preserved for diagnostics and unrelated files are untouched.
    /// </summary>
    public static bool TryQuarantineCorrupt(out string? quarantinedPath, out string? error, string? statePath = null, int maxFiles = MaxQuarantineFiles)
    {
        quarantinedPath = null;
        error = null;
        var source = statePath ?? AppPaths.StateFile;
        try
        {
            if (!File.Exists(source)) return true;
            var dir = Path.GetDirectoryName(source);
            if (string.IsNullOrEmpty(dir))
            {
                error = "state file directory is missing";
                return false;
            }
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture);
            var destination = Path.Combine(dir, QuarantinePrefix + stamp + QuarantineSuffix);
            int suffix = 1;
            while (File.Exists(destination))
            {
                destination = Path.Combine(dir, QuarantinePrefix + stamp + "-" + suffix.ToString(CultureInfo.InvariantCulture) + QuarantineSuffix);
                suffix++;
            }
            File.Move(source, destination);
            if (statePath is null)
            {
                try { AppPaths.RestrictAcl(destination, directory: false); } catch { }
            }
            PruneQuarantine(dir, maxFiles);
            quarantinedPath = destination;
            AppLog.Warn("PC-8144", "corrupted state file quarantined as " + Path.GetFileName(destination));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            AppLog.Warn("PC-8144", "could not quarantine corrupted state file: " + error);
            return false;
        }
    }

    /// <summary>Keeps only the newest <paramref name="maxFiles"/> state.corrupt-*.json files in the directory.</summary>
    public static void PruneQuarantine(string directory, int maxFiles = MaxQuarantineFiles)
    {
        try
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
            int keep = Math.Max(1, maxFiles);
            var files = new DirectoryInfo(directory)
                .GetFiles(QuarantinePrefix + "*" + QuarantineSuffix)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (int i = keep; i < files.Count; i++)
            {
                try { files[i].Delete(); } catch { }
            }
        }
        catch
        {
        }
    }

    public static void Save(PiaState state)
    {
        AppPaths.EnsureDataDir();
        state.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var tmp = AppPaths.StateFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, WriteOpts), new UTF8Encoding(false));
        File.Move(tmp, AppPaths.StateFile, true);
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(AppPaths.StateFile)) File.Delete(AppPaths.StateFile);
        }
        catch
        {
        }
    }
}
