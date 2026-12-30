using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

public static class LeaseModes
{
    public const string Connecting = "Connecting";
    public const string OwnedActive = "OwnedActive";
    public const string DetachedIntentional = "DetachedIntentional";
    public const string DetachedObserved = "DetachedObserved";

    public static bool IsKnown(string? mode)
    {
        return string.Equals(mode, Connecting, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(mode, OwnedActive, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(mode, DetachedIntentional, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(mode, DetachedObserved, StringComparison.OrdinalIgnoreCase);
    }

    public static string Normalize(string? mode)
    {
        if (string.Equals(mode, Connecting, StringComparison.OrdinalIgnoreCase)) return Connecting;
        if (string.Equals(mode, OwnedActive, StringComparison.OrdinalIgnoreCase)) return OwnedActive;
        if (string.Equals(mode, DetachedIntentional, StringComparison.OrdinalIgnoreCase)) return DetachedIntentional;
        if (string.Equals(mode, DetachedObserved, StringComparison.OrdinalIgnoreCase)) return DetachedObserved;
        return "";
    }

    public static bool IsDetached(string? mode)
    {
        return string.Equals(mode, DetachedIntentional, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(mode, DetachedObserved, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Tunnel ownership lease stored in %ProgramData%\PiaConfig\tunnel-lease.json.
/// Contains no secret, only ownership, heartbeat and validated endpoint metadata.
/// </summary>
public sealed class TunnelLease
{
    public string ConnectionId { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Reason { get; set; } = "";
    public int OwnerPid { get; set; }
    public string OwnerProcessStartUtc { get; set; } = "";
    public int OwnerSessionId { get; set; }
    public string ProcessHeartbeatUtc { get; set; } = "";
    public string MonitorHeartbeatUtc { get; set; } = "";
    public string UpdatedAtUtc { get; set; } = "";
    public string TunnelServiceName { get; set; } = ServiceManager.TunnelName;
    public string AdapterName { get; set; } = ServiceManager.TunnelName;
    public string EndpointIp { get; set; } = "";
    public int EndpointIfIndex { get; set; }
    public string EndpointNextHop { get; set; } = "";
    public string ExePath { get; set; } = "";

    public bool HasEndpointMetadata => !string.IsNullOrWhiteSpace(EndpointIp) && EndpointIfIndex > 0 && !string.IsNullOrWhiteSpace(EndpointNextHop);
}

public enum LeaseFileStatus { Missing, Valid, CorruptJson, InvalidLease }

public sealed class LeaseReadResult
{
    public LeaseFileStatus Status { get; init; }
    public TunnelLease? Lease { get; init; }
    public string Reason { get; init; } = "";

    public bool IsInvalid => Status == LeaseFileStatus.CorruptJson || Status == LeaseFileStatus.InvalidLease;
}

public sealed class LeaseValidationResult
{
    public LeaseFileStatus Status { get; init; }
    public TunnelLease? Lease { get; init; }
    public string Reason { get; init; } = "";
}

/// <summary>Semantic validation of tunnel-lease.json.</summary>
public static class LeaseValidation
{
    private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };

    public static LeaseValidationResult Validate(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Invalid(LeaseFileStatus.CorruptJson, "invalid JSON: " + Short(ex.Message));
        }
        catch (Exception ex)
        {
            return Invalid(LeaseFileStatus.CorruptJson, "invalid JSON: " + ex.GetType().Name);
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid(LeaseFileStatus.InvalidLease, "root is not a JSON object");
            }
            if (!TryProp(root, "connectionId", out var idEl) || idEl.ValueKind != JsonValueKind.String ||
                !Guid.TryParse(idEl.GetString(), out _))
            {
                return Invalid(LeaseFileStatus.InvalidLease, "missing or invalid required field 'connectionId'");
            }
            if (!TryProp(root, "mode", out var modeEl) || modeEl.ValueKind != JsonValueKind.String)
            {
                return Invalid(LeaseFileStatus.InvalidLease, "missing or non-string required field 'mode'");
            }
            string mode = modeEl.GetString() ?? "";
            if (!LeaseModes.IsKnown(mode))
            {
                return Invalid(LeaseFileStatus.InvalidLease, "unknown mode '" + Short(mode) + "'");
            }
            mode = LeaseModes.Normalize(mode);
            if (!OptionalString(root, "reason", out string reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!RequireIntRange(root, "ownerPid", 0, int.MaxValue, out int ownerPid, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!OptionalTimestamp(root, "ownerProcessStartUtc", true, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!RequireIntRange(root, "ownerSessionId", 0, int.MaxValue, out _, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!OptionalTimestamp(root, "processHeartbeatUtc", false, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!OptionalTimestamp(root, "monitorHeartbeatUtc", true, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!OptionalTimestamp(root, "updatedAtUtc", false, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!RequireFixedName(root, "tunnelServiceName", ServiceManager.TunnelName, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!RequireFixedName(root, "adapterName", ServiceManager.TunnelName, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!OptionalString(root, "endpointIp", out _)) return Invalid(LeaseFileStatus.InvalidLease, "field 'endpointIp' is not a string");
            if (!OptionalString(root, "endpointNextHop", out _)) return Invalid(LeaseFileStatus.InvalidLease, "field 'endpointNextHop' is not a string");
            if (!OptionalIntRange(root, "endpointIfIndex", 0, int.MaxValue, out int endpointIfIndex, out reason)) return Invalid(LeaseFileStatus.InvalidLease, reason);
            if (!TryProp(root, "exePath", out var exeEl) || exeEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(exeEl.GetString()))
            {
                return Invalid(LeaseFileStatus.InvalidLease, "missing or empty required field 'exePath'");
            }

            string endpointIp = GetString(root, "endpointIp").Trim();
            string endpointNextHop = GetString(root, "endpointNextHop").Trim();
            if (endpointIp.Length > 0)
            {
                if (!IsIpv4(endpointIp))
                {
                    return Invalid(LeaseFileStatus.InvalidLease, "field 'endpointIp' is not a valid IPv4 address");
                }
                if (endpointIfIndex <= 0)
                {
                    return Invalid(LeaseFileStatus.InvalidLease, "endpoint metadata requires 'endpointIfIndex' > 0");
                }
                if (!IsIpv4(endpointNextHop))
                {
                    return Invalid(LeaseFileStatus.InvalidLease, "endpoint metadata requires a valid IPv4 'endpointNextHop'");
                }
            }
            else
            {
                if (endpointIfIndex != 0)
                {
                    return Invalid(LeaseFileStatus.InvalidLease, "empty 'endpointIp' requires 'endpointIfIndex' 0");
                }
                if (endpointNextHop.Length > 0)
                {
                    return Invalid(LeaseFileStatus.InvalidLease, "empty 'endpointIp' requires an empty 'endpointNextHop'");
                }
            }

            if (string.Equals(mode, LeaseModes.OwnedActive, StringComparison.Ordinal) ||
                string.Equals(mode, LeaseModes.Connecting, StringComparison.Ordinal))
            {
                if (ownerPid <= 0)
                {
                    return Invalid(LeaseFileStatus.InvalidLease, mode + " lease requires 'ownerPid' > 0");
                }
                if (string.IsNullOrWhiteSpace(GetString(root, "ownerProcessStartUtc")))
                {
                    return Invalid(LeaseFileStatus.InvalidLease, mode + " lease requires 'ownerProcessStartUtc'");
                }
            }
        }

        TunnelLease? lease;
        try
        {
            lease = JsonSerializer.Deserialize<TunnelLease>(json, ReadOpts);
        }
        catch (Exception ex)
        {
            return Invalid(LeaseFileStatus.InvalidLease, "lease could not be deserialized: " + ex.GetType().Name);
        }
        if (lease is null)
        {
            return Invalid(LeaseFileStatus.InvalidLease, "lease is null");
        }
        lease.Mode = LeaseModes.Normalize(lease.Mode);
        lease.Reason ??= "";
        lease.EndpointIp ??= "";
        lease.EndpointNextHop ??= "";
        lease.OwnerProcessStartUtc ??= "";
        lease.MonitorHeartbeatUtc ??= "";
        lease.ExePath ??= "";
        return new LeaseValidationResult { Status = LeaseFileStatus.Valid, Lease = lease };
    }

    private static LeaseValidationResult Invalid(LeaseFileStatus status, string reason)
    {
        return new LeaseValidationResult { Status = status, Reason = reason };
    }

    private static bool TryProp(JsonElement obj, string name, out JsonElement value)
    {
        bool found = false;
        value = default;
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                found = true;
            }
        }
        return found;
    }

    private static string GetString(JsonElement root, string name)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.String) return "";
        return el.GetString() ?? "";
    }

    private static bool OptionalString(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el))
        {
            reason = "";
            return true;
        }
        if (el.ValueKind != JsonValueKind.String)
        {
            reason = "field '" + name + "' is not a string";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool RequireFixedName(JsonElement root, string name, string expected, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.String)
        {
            reason = "missing or non-string required field '" + name + "'";
            return false;
        }
        string value = el.GetString() ?? "";
        if (!string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
        {
            reason = "field '" + name + "' must be '" + expected + "'";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool RequireIntRange(JsonElement root, string name, int min, int max, out int value, out string reason)
    {
        value = 0;
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out value))
        {
            reason = "missing or non-integer required field '" + name + "'";
            return false;
        }
        if (value < min || value > max)
        {
            reason = "field '" + name + "' is out of range";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool OptionalIntRange(JsonElement root, string name, int min, int max, out int value, out string reason)
    {
        value = 0;
        if (!TryProp(root, name, out var el))
        {
            reason = "";
            return true;
        }
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out value))
        {
            reason = "field '" + name + "' is not an integer";
            return false;
        }
        if (value < min || value > max)
        {
            reason = "field '" + name + "' is out of range";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool OptionalTimestamp(JsonElement root, string name, bool allowEmpty, out string reason)
    {
        if (!TryProp(root, name, out var el))
        {
            reason = allowEmpty ? "" : "missing required timestamp field '" + name + "'";
            return allowEmpty;
        }
        if (el.ValueKind != JsonValueKind.String)
        {
            reason = "field '" + name + "' is not a timestamp string";
            return false;
        }
        string value = el.GetString() ?? "";
        if (value.Length == 0)
        {
            reason = allowEmpty ? "" : "required timestamp field '" + name + "' is empty";
            return allowEmpty;
        }
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
        {
            reason = "field '" + name + "' is not a valid timestamp";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool IsIpv4(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!IPAddress.TryParse(value.Trim(), out var ip)) return false;
        return ip.AddressFamily == AddressFamily.InterNetwork;
    }

    private static string Short(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length > 160 ? text.Substring(0, 160) : text;
    }
}

public static class ProcessIdentity
{
    public static string CurrentStartUtcIso()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            return p.StartTime.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }
        catch
        {
            return "";
        }
    }

    public static int CurrentSessionId()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            return p.SessionId;
        }
        catch
        {
            return 0;
        }
    }

    public static bool IsOwnerAlive(TunnelLease lease, out string detail)
    {
        detail = "";
        if (lease.OwnerPid <= 0)
        {
            detail = "no-owner-pid";
            return false;
        }
        Process proc;
        try
        {
            proc = Process.GetProcessById(lease.OwnerPid);
        }
        catch (ArgumentException)
        {
            detail = "pid-not-found";
            return false;
        }
        catch (InvalidOperationException)
        {
            detail = "pid-not-found";
            return false;
        }
        catch (Exception ex)
        {
            detail = "pid-query-failed: " + ex.GetType().Name;
            return false;
        }
        using (proc)
        {
            try
            {
                // Compare session ID even when it is 0: session 0 is a valid Windows session (services/SYSTEM)
                // and skipping the check for 0 would allow a mismatched session owner to be accepted.
                if (proc.SessionId != lease.OwnerSessionId)
                {
                    detail = "session-mismatch";
                    return false;
                }
            }
            catch
            {
                detail = "session-query-failed";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(lease.OwnerProcessStartUtc))
            {
                if (!DateTimeOffset.TryParse(lease.OwnerProcessStartUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expected))
                {
                    detail = "invalid-owner-start";
                    return false;
                }
                try
                {
                    var actual = new DateTimeOffset(proc.StartTime.ToUniversalTime());
                    if (Math.Abs((actual - expected).TotalSeconds) > 2.0)
                    {
                        detail = "process-start-mismatch";
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    detail = "process-start-query-failed: " + ex.GetType().Name;
                    return false;
                }
            }
        }
        return true;
    }
}

public static class LeaseStore
{
    public const string QuarantinePrefix = "tunnel-lease.corrupt-";
    public const string QuarantineSuffix = ".json";
    public const int MaxQuarantineFiles = 5;

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string NowIso() => DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);

    public static TunnelLease NewLease(string mode, string reason)
    {
        var now = NowIso();
        return new TunnelLease
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            Mode = mode,
            Reason = reason,
            OwnerPid = Environment.ProcessId,
            OwnerProcessStartUtc = ProcessIdentity.CurrentStartUtcIso(),
            OwnerSessionId = ProcessIdentity.CurrentSessionId(),
            ProcessHeartbeatUtc = now,
            MonitorHeartbeatUtc = now,
            UpdatedAtUtc = now,
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = AppPaths.ExePath,
        };
    }

    private static string ReadAllTextShared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static LeaseReadResult InspectUnlocked(string? path = null)
    {
        var file = path ?? AppPaths.LeaseFile;
        if (!File.Exists(file)) return new LeaseReadResult { Status = LeaseFileStatus.Missing };
        string text;
        try
        {
            text = ReadAllTextShared(file);
        }
        catch (Exception ex)
        {
            return new LeaseReadResult { Status = LeaseFileStatus.CorruptJson, Reason = "unreadable: " + ex.GetType().Name };
        }
        var validated = LeaseValidation.Validate(text);
        return new LeaseReadResult
        {
            Status = validated.Status,
            Lease = validated.Lease,
            Reason = validated.Reason,
        };
    }

    public static LeaseReadResult Inspect(string? path = null)
    {
        return InspectUnlocked(path);
    }

    public static TunnelLease? Load(string? path = null)
    {
        return Inspect(path).Lease;
    }

    public static void SaveUnlocked(TunnelLease lease, string? path = null)
    {
        var file = path ?? AppPaths.LeaseFile;
        if (path is null) AppPaths.EnsureDataDir();
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        lease.UpdatedAtUtc = NowIso();
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(lease, WriteOpts), new UTF8Encoding(false));
        File.Move(tmp, file, true);
    }

    private static NamedMutexGuard? AcquireLeaseMutex(int timeoutMs, out string? error)
    {
        int waitMs = Math.Max(0, timeoutMs);
        var guard = NamedMutexGuard.TryAcquire(NamedMutexGuard.LeaseMutexName, waitMs, out bool timedOut, out var mutexError);
        if (guard is not null)
        {
            error = null;
            return guard;
        }
        if (!string.IsNullOrEmpty(mutexError))
        {
            error = "lease mutex error: " + mutexError;
        }
        else if (timedOut)
        {
            error = "lease mutex timeout after " + waitMs.ToString(CultureInfo.InvariantCulture) + " ms";
        }
        else
        {
            error = "lease mutex unavailable";
        }
        return null;
    }

    public static bool Save(TunnelLease lease, string? path = null, int timeoutMs = 3000)
    {
        return Save(lease, path, timeoutMs, out _);
    }

    public static bool Save(TunnelLease lease, string? path, int timeoutMs, out string? error)
    {
        error = null;
        using var guard = AcquireLeaseMutex(timeoutMs, out error);
        if (guard is null) return false;
        try
        {
            SaveUnlocked(lease, path);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    public static bool Update(Func<TunnelLease, bool> mutate, string? path = null, int timeoutMs = 1500)
    {
        return Update(mutate, path, timeoutMs, out _);
    }

    public static bool Update(Func<TunnelLease, bool> mutate, string? path, int timeoutMs, out string? error)
    {
        error = null;
        using var guard = AcquireLeaseMutex(timeoutMs, out error);
        if (guard is null) return false;
        try
        {
            var read = InspectUnlocked(path);
            if (read.Status != LeaseFileStatus.Valid || read.Lease is null) return false;
            if (!mutate(read.Lease)) return true;
            SaveUnlocked(read.Lease, path);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    public static bool Delete(string? path = null, int timeoutMs = 3000)
    {
        return Delete(path, timeoutMs, out _);
    }

    public static bool Delete(string? path, int timeoutMs, out string? error)
    {
        error = null;
        using var guard = AcquireLeaseMutex(timeoutMs, out error);
        if (guard is null) return false;
        var file = path ?? AppPaths.LeaseFile;
        try
        {
            if (File.Exists(file)) File.Delete(file);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    public static bool TryQuarantineCorrupt(out string? quarantinedPath, out string? error, string? leasePath = null, int maxFiles = MaxQuarantineFiles, string? reason = null, int timeoutMs = 3000)
    {
        quarantinedPath = null;
        using var guard = AcquireLeaseMutex(timeoutMs, out error);
        if (guard is null) return false;
        var source = leasePath ?? AppPaths.LeaseFile;
        return TryQuarantineCorruptUnlocked(out quarantinedPath, out error, source, maxFiles, reason, leasePath is null);
    }

    public static bool QuarantineIfInvalid(out string? quarantinedPath, out string? error, string? leasePath = null, int maxFiles = MaxQuarantineFiles, int timeoutMs = 3000)
    {
        quarantinedPath = null;
        using var guard = AcquireLeaseMutex(timeoutMs, out error);
        if (guard is null) return false;
        var source = leasePath ?? AppPaths.LeaseFile;
        var read = InspectUnlocked(source);
        if (!read.IsInvalid) return true;
        return TryQuarantineCorruptUnlocked(out quarantinedPath, out error, source, maxFiles, read.Reason, leasePath is null);
    }

    private static bool TryQuarantineCorruptUnlocked(out string? quarantinedPath, out string? error, string source, int maxFiles, string? reason, bool isDefaultPath)
    {
        quarantinedPath = null;
        error = null;
        string reasonText = string.IsNullOrWhiteSpace(reason) ? "" : " (reason: " + reason.Trim() + ")";
        try
        {
            if (!File.Exists(source)) return true;
            var dir = Path.GetDirectoryName(source);
            if (string.IsNullOrEmpty(dir))
            {
                error = "lease file directory is missing";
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
            quarantinedPath = destination;
            AppLog.Warn("PC-8202", "tunnel lease quarantined as " + Path.GetFileName(destination) + reasonText);
            if (isDefaultPath)
            {
                try { AppPaths.RestrictAcl(destination, directory: false); } catch { }
            }
            PruneQuarantine(dir, maxFiles);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            AppLog.Warn("PC-8202", "could not quarantine tunnel lease: " + error + reasonText);
            return false;
        }
    }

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

    /// <summary>
    /// Adopts the active tunnel for this process. Keeps an existing valid connectionId and endpoint
    /// metadata, quarantines an invalid lease, or creates a fresh lease when missing.
    /// </summary>
    public static TunnelLease? AdoptForCurrentProcess(PiaState? state, string reason, out bool adoptedExisting, out string? error, int mutexTimeoutMs = 3000, string? leasePath = null)
    {
        adoptedExisting = false;
        error = null;
        using var guard = AcquireLeaseMutex(mutexTimeoutMs, out var mutexError);
        if (guard is null)
        {
            error = mutexError ?? "lease mutex unavailable";
            return null;
        }
        try
        {
            var read = InspectUnlocked(leasePath);
            TunnelLease? lease = read.Lease;
            if (read.IsInvalid)
            {
                if (!TryQuarantineCorruptUnlocked(out _, out var qErr, leasePath ?? AppPaths.LeaseFile, MaxQuarantineFiles, read.Reason, isDefaultPath: leasePath is null))
                {
                    error = "invalid lease could not be quarantined: " + qErr;
                    return null;
                }
                lease = null;
            }
            var now = NowIso();
            if (lease is null)
            {
                lease = NewLease(LeaseModes.OwnedActive, reason);
                if (state is not null && !string.IsNullOrWhiteSpace(state.EndpointIp) && state.EndpointIfIndex > 0 &&
                    !string.IsNullOrWhiteSpace(state.EndpointNextHop))
                {
                    lease.EndpointIp = state.EndpointIp;
                    lease.EndpointIfIndex = state.EndpointIfIndex;
                    lease.EndpointNextHop = state.EndpointNextHop;
                }
            }
            else
            {
                adoptedExisting = true;
                lease.Mode = LeaseModes.OwnedActive;
                lease.Reason = reason;
                lease.OwnerPid = Environment.ProcessId;
                lease.OwnerProcessStartUtc = ProcessIdentity.CurrentStartUtcIso();
                lease.OwnerSessionId = ProcessIdentity.CurrentSessionId();
                lease.ProcessHeartbeatUtc = now;
                lease.MonitorHeartbeatUtc = now;
                lease.ExePath = AppPaths.ExePath;
                if (!lease.HasEndpointMetadata && state is not null &&
                    !string.IsNullOrWhiteSpace(state.EndpointIp) && state.EndpointIfIndex > 0 &&
                    !string.IsNullOrWhiteSpace(state.EndpointNextHop))
                {
                    lease.EndpointIp = state.EndpointIp;
                    lease.EndpointIfIndex = state.EndpointIfIndex;
                    lease.EndpointNextHop = state.EndpointNextHop;
                }
            }
            SaveUnlocked(lease, leasePath);
            return lease;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Persists DetachedIntentional before an intentional application exit that keeps the tunnel.
    /// </summary>
    public static bool MarkDetachedIntentional(string reason, PiaState? state, int mutexTimeoutMs = 3000, string? leasePath = null)
    {
        return MarkDetachedIntentional(reason, state, out _, mutexTimeoutMs, leasePath);
    }

    public static bool MarkDetachedIntentional(string reason, PiaState? state, out string? error, int mutexTimeoutMs = 3000, string? leasePath = null)
    {
        error = null;
        using var guard = AcquireLeaseMutex(mutexTimeoutMs, out var mutexError);
        if (guard is null)
        {
            error = mutexError ?? "lease mutex unavailable";
            AppLog.Warn("PC-8235", "could not persist DetachedIntentional lease: " + error);
            return false;
        }
        try
        {
            var read = InspectUnlocked(leasePath);
            TunnelLease? lease = read.Lease;
            if (read.IsInvalid)
            {
                if (!TryQuarantineCorruptUnlocked(out _, out var qErr, leasePath ?? AppPaths.LeaseFile, MaxQuarantineFiles, read.Reason, isDefaultPath: leasePath is null))
                {
                    error = "invalid lease could not be quarantined: " + qErr;
                    AppLog.Warn("PC-8235", "could not quarantine invalid lease before intentional exit: " + qErr);
                    return false;
                }
                lease = null;
            }
            var now = NowIso();
            if (lease is null)
            {
                lease = NewLease(LeaseModes.DetachedIntentional, reason);
                if (state is not null && !string.IsNullOrWhiteSpace(state.EndpointIp) && state.EndpointIfIndex > 0 &&
                    !string.IsNullOrWhiteSpace(state.EndpointNextHop))
                {
                    lease.EndpointIp = state.EndpointIp;
                    lease.EndpointIfIndex = state.EndpointIfIndex;
                    lease.EndpointNextHop = state.EndpointNextHop;
                }
            }
            else
            {
                lease.Mode = LeaseModes.DetachedIntentional;
                lease.Reason = reason;
                lease.UpdatedAtUtc = now;
            }
            SaveUnlocked(lease, leasePath);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            AppLog.Warn("PC-8235", "could not persist DetachedIntentional lease: " + error);
            return false;
        }
    }
}

public sealed class WatchdogState
{
    public string ConnectionId { get; set; } = "";
    public int UnhealthyChecks { get; set; }
    public int DeadServerChecks { get; set; }
    public long? LastRxBytes { get; set; }
    public string LastHandshakeUtc { get; set; } = "";
    public string LastLivenessTickUtc { get; set; } = "";
    public string UpdatedAtUtc { get; set; } = "";
}

public static class WatchdogStateStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static WatchdogState? Load(string? path = null)
    {
        var file = path ?? AppPaths.WatchdogStateFile;
        try
        {
            if (!File.Exists(file)) return null;
            return JsonSerializer.Deserialize<WatchdogState>(File.ReadAllText(file), JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(WatchdogState state, string? path = null)
    {
        var file = path ?? AppPaths.WatchdogStateFile;
        try
        {
            state.UpdatedAtUtc = LeaseStore.NowIso();
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            }), new UTF8Encoding(false));
            File.Move(tmp, file, true);
        }
        catch
        {
        }
    }

    public static void Delete(string? path = null)
    {
        var file = path ?? AppPaths.WatchdogStateFile;
        try
        {
            if (File.Exists(file)) File.Delete(file);
        }
        catch
        {
        }
    }
}
