using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

/// <summary>One temporary /32 route created by the outside-tunnel test feature.</summary>
public sealed class TemporaryRouteRecord
{
    public string Ip { get; set; } = "";
    public int PrefixLength { get; set; } = 32;
    public string NextHop { get; set; } = "";
    public int IfIndex { get; set; }
    public int RefCount { get; set; } = 1;
    public int OwnerPid { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class TemporaryRouteFile
{
    public int Version { get; set; } = 1;
    public List<TemporaryRouteRecord> Routes { get; set; } = new();
}

public sealed class TemporaryRouteHandle : IDisposable
{
    private readonly TemporaryRouteManager _manager;
    private bool _disposed;

    public string Ip { get; }
    public bool Owned { get; }
    public bool IsDisposed => _disposed;

    internal TemporaryRouteHandle(TemporaryRouteManager manager, string ip, bool owned)
    {
        _manager = manager;
        Ip = ip;
        Owned = owned;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _manager.Release(this);
    }
}

/// <summary>
/// Owns temporary IPv4 /32 routes used to run server tests outside the active tunnel. Routes are
/// reference counted in-process, recorded in a small registry file for crash/abrupt-close cleanup,
/// and only routes created here are ever removed (pre-existing routes are left untouched).
/// </summary>
public sealed class TemporaryRouteManager
{
    public const string GatewayMissingCode = "PC-6011";
    public const string RouteSetupFailedCode = "PC-6012";
    public const string GatewayMissingMessage = "دروازه مسیر پیش فرض سیستم پیدا نشد؛ تست سرورها از مسیر پیش فرض سیستم انجام نشد.";
    public const string RouteSetupFailedMessage = "ساخت یا ثبت مسیر موقت برای تست سرور از مسیر پیش فرض سیستم ممکن نشد.";

    public static string DefaultRouteFile => Path.Combine(AppPaths.DataDir, "temporary-routes.json");

    private static readonly object FileLock = new();
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private sealed class ActiveRoute
    {
        public string Ip { get; init; } = "";
        public string NextHop { get; init; } = "";
        public int IfIndex { get; init; }
        public int RefCount { get; set; }
        public bool Owned { get; init; }
    }

    private readonly object _sync = new();
    private readonly string _routeFile;
    private readonly Func<SystemState> _captureState;
    private readonly Action<PlannedRouteCreate> _createRoute;
    private readonly Action<PlannedRouteDelete> _deleteRoute;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Dictionary<string, ActiveRoute> _active = new(StringComparer.OrdinalIgnoreCase);

    public TemporaryRouteManager()
        : this(DefaultRouteFile, NetworkOps.CaptureState, NativeNetwork.CreateRouteRequired,
            NativeNetwork.DeleteMatchingRoutesBestEffort, () => DateTimeOffset.UtcNow)
    {
    }

    internal TemporaryRouteManager(
        string routeFile,
        Func<SystemState> captureState,
        Action<PlannedRouteCreate> createRoute,
        Action<PlannedRouteDelete> deleteRoute,
        Func<DateTimeOffset>? utcNow = null)
    {
        _routeFile = routeFile;
        _captureState = captureState;
        _createRoute = createRoute;
        _deleteRoute = deleteRoute;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public string RouteFile => _routeFile;

    public int ActiveCount
    {
        get
        {
            lock (_sync)
            {
                return _active.Count;
            }
        }
    }

    /// <summary>Throws PC-6011 when the physical IPv4 default gateway cannot be discovered.</summary>
    public void EnsureGatewayAvailable()
    {
        var state = _captureState();
        _ = ResolveGateway(state);
    }

    public TemporaryRouteHandle Acquire(string? serverIp)
    {
        string ip = (serverIp ?? "").Trim();
        if (!IPAddress.TryParse(ip, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new PiaStepException(RouteSetupFailedCode, "invalid IPv4 server address for temporary route");
        }
        lock (_sync)
        {
            if (_active.TryGetValue(ip, out var existing))
            {
                existing.RefCount++;
                if (existing.Owned) UpdateFileRecord(existing, existing.RefCount);
                return new TemporaryRouteHandle(this, ip, existing.Owned);
            }

            var state = _captureState();
            var gateway = ResolveGateway(state);
            string nextHop = gateway.NextHop.Trim();
            var routeEntries = FindRoutes(state.Routes, ip);
            var records = ReadRecords();
            if (routeEntries.Count > 0)
            {
                bool exactOwned = routeEntries.Any(e => IsExactTuple(e, ip, gateway.IfIndex, nextHop)) &&
                                  records.Any(r => MatchesRecord(r, ip, gateway.IfIndex, nextHop));
                var adopted = new ActiveRoute
                {
                    Ip = ip,
                    NextHop = nextHop,
                    IfIndex = gateway.IfIndex,
                    RefCount = 1,
                    Owned = exactOwned,
                };
                if (exactOwned)
                {
                    int recordIndex = records.FindIndex(r => MatchesRecord(r, ip, gateway.IfIndex, nextHop));
                    if (recordIndex >= 0)
                    {
                        records[recordIndex].RefCount = 1;
                        TryWriteRecords(records, out _);
                    }
                }
                _active[ip] = adopted;
                if (!exactOwned)
                {
                    AppLog.Info("PC-6013", $"temporary test route already exists; leaving it untouched ip={ip} ifIndex={gateway.IfIndex}");
                }
                return new TemporaryRouteHandle(this, ip, exactOwned);
            }

            var create = new PlannedRouteCreate
            {
                Ipv6 = false,
                Prefix = ip,
                PrefixLength = 32,
                IfIndex = gateway.IfIndex,
                NextHop = nextHop,
                Metric = 1,
            };
            try
            {
                _createRoute(create);
            }
            catch (Exception ex)
            {
                string detail = ex is PiaStepException p ? p.Message : ex.GetType().Name + ": " + ex.Message;
                throw new PiaStepException(RouteSetupFailedCode, "creating temporary route failed: " + detail, ex);
            }

            records.RemoveAll(r => MatchesRecord(r, ip, gateway.IfIndex, nextHop));
            records.Add(new TemporaryRouteRecord
            {
                Ip = ip,
                PrefixLength = 32,
                NextHop = nextHop,
                IfIndex = gateway.IfIndex,
                RefCount = 1,
                OwnerPid = Environment.ProcessId,
                CreatedAtUtc = _utcNow(),
            });
            if (!TryWriteRecords(records, out var writeError))
            {
                try
                {
                    _deleteRoute(DeleteFor(ip, gateway.IfIndex, nextHop));
                }
                catch
                {
                }
                throw new PiaStepException(RouteSetupFailedCode, "recording temporary route failed: " + writeError);
            }
            _active[ip] = new ActiveRoute
            {
                Ip = ip,
                NextHop = nextHop,
                IfIndex = gateway.IfIndex,
                RefCount = 1,
                Owned = true,
            };
            AppLog.Info("PC-6013", $"temporary test route added ip={ip} ifIndex={gateway.IfIndex} gateway={nextHop}");
            return new TemporaryRouteHandle(this, ip, true);
        }
    }

    internal void Release(TemporaryRouteHandle handle)
    {
        if (handle is null) return;
        string ip = handle.Ip;
        lock (_sync)
        {
            if (!_active.TryGetValue(ip, out var active)) return;
            active.RefCount = Math.Max(0, active.RefCount - 1);
            if (active.RefCount > 0)
            {
                if (active.Owned) UpdateFileRecord(active, active.RefCount);
                return;
            }
            _active.Remove(ip);
            if (!active.Owned) return;

            try
            {
                _deleteRoute(DeleteFor(ip, active.IfIndex, active.NextHop));
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-6014", "temporary test route delete failed ip=" + ip + ": " + ex.GetType().Name + ": " + ex.Message);
            }
            bool stillPresent = true;
            try
            {
                var state = _captureState();
                stillPresent = FindRoutes(state.Routes, ip)
                    .Any(e => IsExactTuple(e, ip, active.IfIndex, active.NextHop));
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-6014", "temporary test route verification failed ip=" + ip + ": " + ex.GetType().Name);
            }
            var records = ReadRecords();
            int idx = records.FindIndex(r => MatchesRecord(r, ip, active.IfIndex, active.NextHop));
            if (idx >= 0)
            {
                if (!stillPresent) records.RemoveAt(idx);
                else records[idx].RefCount = 0;
                TryWriteRecords(records, out _);
            }
            else if (!stillPresent)
            {
                TryWriteRecords(records, out _);
            }
            if (!stillPresent)
            {
                AppLog.Info("PC-6014", $"temporary test route released ip={ip}");
            }
        }
    }

    /// <summary>Removes any temporary routes recorded by a previous run (crash/abrupt close).</summary>
    public static int CleanupStaleRoutes()
    {
        try
        {
            return new TemporaryRouteManager().CleanupStale();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-6013", "temporary route cleanup failed: " + ex.GetType().Name + ": " + ex.Message);
            return 0;
        }
    }

    public int CleanupStale()
    {
        lock (_sync)
        {
            var records = ReadRecords();
            if (records.Count == 0)
            {
                TryWriteRecords(records, out _);
                return 0;
            }
            int removed = 0;
            var remaining = new List<TemporaryRouteRecord>();
            foreach (var record in records)
            {
                if (!IsValidRecord(record))
                {
                    removed++;
                    continue;
                }
                SystemState? state;
                try
                {
                    state = _captureState();
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-6013", "temporary route cleanup capture failed: " + ex.GetType().Name);
                    remaining.Add(record);
                    continue;
                }
                bool exists = FindRoutes(state.Routes, record.Ip)
                    .Any(e => IsExactTuple(e, record.Ip, record.IfIndex, record.NextHop));
                if (!exists)
                {
                    removed++;
                    continue;
                }
                try
                {
                    _deleteRoute(DeleteFor(record.Ip, record.IfIndex, record.NextHop));
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-6013", "temporary route cleanup delete failed ip=" + record.Ip + ": " + ex.GetType().Name);
                }
                bool stillPresent;
                try
                {
                    var after = _captureState();
                    stillPresent = FindRoutes(after.Routes, record.Ip)
                        .Any(e => IsExactTuple(e, record.Ip, record.IfIndex, record.NextHop));
                }
                catch
                {
                    stillPresent = true;
                }
                if (stillPresent)
                {
                    remaining.Add(record);
                }
                else
                {
                    removed++;
                }
            }
            TryWriteRecords(remaining, out _);
            AppLog.Info("PC-6013", $"temporary test route cleanup removed={removed} remaining={remaining.Count}");
            return removed;
        }
    }

    private static PhysicalDefaultRoute ResolveGateway(SystemState state)
    {
        var route = state.DefaultRoute;
        if (route is null || route.IfIndex <= 0 || string.IsNullOrWhiteSpace(route.NextHop))
        {
            throw new PiaStepException(GatewayMissingCode, "physical default gateway was not found");
        }
        if (!IPAddress.TryParse(route.NextHop.Trim(), out var hop) ||
            hop.AddressFamily != AddressFamily.InterNetwork || hop.Equals(IPAddress.Any))
        {
            throw new PiaStepException(GatewayMissingCode, "physical default gateway was not found");
        }
        return route;
    }

    private static List<string> FindRoutes(IEnumerable<string> routes, string ip)
    {
        var list = new List<string>();
        string prefix = ip + "/32";
        foreach (var entry in routes)
        {
            if (string.IsNullOrEmpty(entry)) continue;
            int sep = entry.IndexOf('|');
            string destination = sep >= 0 ? entry.Substring(0, sep) : entry;
            if (string.Equals(destination, prefix, StringComparison.OrdinalIgnoreCase)) list.Add(entry);
        }
        return list;
    }

    private static bool IsExactTuple(string entry, string ip, int ifIndex, string nextHop)
    {
        var parts = entry.Split('|');
        if (parts.Length < 3) return false;
        if (!string.Equals(parts[0], ip + "/32", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(parts[1], nextHop, StringComparison.OrdinalIgnoreCase)) return false;
        return int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) && idx == ifIndex;
    }

    private static bool MatchesRecord(TemporaryRouteRecord record, string ip, int ifIndex, string nextHop)
    {
        return string.Equals(record.Ip, ip, StringComparison.OrdinalIgnoreCase) &&
               record.PrefixLength == 32 &&
               record.IfIndex == ifIndex &&
               string.Equals(record.NextHop, nextHop, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidRecord(TemporaryRouteRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.Ip) || record.PrefixLength != 32 || record.IfIndex <= 0) return false;
        if (!IPAddress.TryParse(record.Ip, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        if (!IPAddress.TryParse(record.NextHop, out var hop) || hop.AddressFamily != AddressFamily.InterNetwork ||
            hop.Equals(IPAddress.Any))
        {
            return false;
        }
        return true;
    }

    private static PlannedRouteDelete DeleteFor(string ip, int ifIndex, string nextHop)
    {
        return new PlannedRouteDelete
        {
            Ipv6 = false,
            Prefix = ip,
            PrefixLength = 32,
            IfIndex = ifIndex,
            NextHop = nextHop,
        };
    }

    private void UpdateFileRecord(ActiveRoute active, int refCount)
    {
        var records = ReadRecords();
        int idx = records.FindIndex(r => MatchesRecord(r, active.Ip, active.IfIndex, active.NextHop));
        if (idx < 0) return;
        records[idx].RefCount = refCount;
        TryWriteRecords(records, out _);
    }

    private List<TemporaryRouteRecord> ReadRecords()
    {
        lock (FileLock)
        {
            try
            {
                if (!File.Exists(_routeFile)) return new List<TemporaryRouteRecord>();
                var text = File.ReadAllText(_routeFile, Encoding.UTF8);
                var file = JsonSerializer.Deserialize<TemporaryRouteFile>(text, JsonOpts);
                return file?.Routes?
                    .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Ip) && !string.IsNullOrWhiteSpace(r.NextHop))
                    .ToList() ?? new List<TemporaryRouteRecord>();
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-6013", "temporary route registry read failed: " + ex.GetType().Name);
                return new List<TemporaryRouteRecord>();
            }
        }
    }

    private bool TryWriteRecords(List<TemporaryRouteRecord> records, out string error)
    {
        lock (FileLock)
        {
            try
            {
                if (records.Count == 0)
                {
                    if (File.Exists(_routeFile)) File.Delete(_routeFile);
                    error = "";
                    return true;
                }
                var dir = Path.GetDirectoryName(_routeFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var json = JsonSerializer.Serialize(new TemporaryRouteFile { Routes = records }, JsonOpts);
                var tmp = _routeFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, _routeFile, true);
                error = "";
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }
    }
}
