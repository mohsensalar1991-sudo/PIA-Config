using System.IO;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

public enum HealthStatus { Untested, Healthy, Failed }

public sealed class ServerTarget
{
    public RegionInfo Region { get; init; } = new();
    public ServerEntry Server { get; init; } = new("", "", 1338);
    public string RegionId => Region.Id;
    public string RegionName => Region.Name;
    public string Country => Region.Country;
    public string Key => ServerHealthLogic.ServerKey(RegionId, Server);
}

public sealed class ServerHealthRecord
{
    public string ServerKey { get; set; } = "";
    public bool Healthy { get; set; }
    public long LatencyMs { get; set; }
    public DateTimeOffset TestedAtUtc { get; set; }
    public string Error { get; set; } = "";
    public double DownloadMbps { get; set; }
    public DateTimeOffset? SpeedTestedAtUtc { get; set; }
}

public enum ServerSortMode { Default, Latency, Speed, Country, Region, Favorites, Server, LastTest }

public sealed class ServerHealthFile
{
    public Dictionary<string, ServerHealthRecord> Records { get; set; } = new();
}

public sealed class ServerHealthStore
{
    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "server-health.json");

    private readonly string _path;
    private readonly bool _isDefaultPath;
    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public Dictionary<string, ServerHealthRecord> Records { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public ServerHealthStore(string? path = null)
    {
        _isDefaultPath = path is null;
        _path = path ?? DefaultPath;
    }

    public static ServerHealthStore Load(string? path = null)
    {
        var store = new ServerHealthStore(path);
        store.LoadInPlace();
        return store;
    }

    public void LoadInPlace()
    {
        var loaded = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(_path))
            {
                var data = JsonSerializer.Deserialize<ServerHealthFile>(File.ReadAllText(_path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (data?.Records != null)
                {
                    foreach (var kv in data.Records)
                    {
                        if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value is null) continue;
                        kv.Value.ServerKey = kv.Key;
                        loaded[kv.Key] = kv.Value;
                    }
                }
            }
        }
        catch
        {
            // corrupt health file starts fresh
        }
        Records = loaded;
    }

    public void Save()
    {
        try
        {
            if (_isDefaultPath)
            {
                AppPaths.EnsureDataDir();
            }
            else
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            var tmp = _path + ".tmp";
            var file = new ServerHealthFile { Records = new Dictionary<string, ServerHealthRecord>(Records) };
            File.WriteAllText(tmp, JsonSerializer.Serialize(file, WriteOpts), new UTF8Encoding(false));
            File.Move(tmp, _path, true);
        }
        catch
        {
            // health data is best effort; failures never break the app
        }
    }
}

public static class ServerHealthLogic
{
    public static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(30);

    public static string ServerKey(string regionId, ServerEntry server)
    {
        return regionId + "|" + server.Ip + "|" + server.Cn;
    }

    public static HealthStatus GetStatus(ServerHealthRecord? record, DateTimeOffset now, TimeSpan cooldown)
    {
        if (record is null) return HealthStatus.Untested;
        if (record.Healthy) return HealthStatus.Healthy;
        if (now - record.TestedAtUtc >= cooldown) return HealthStatus.Untested;
        return HealthStatus.Failed;
    }

    public static int StatusRank(HealthStatus status)
    {
        return status switch
        {
            HealthStatus.Healthy => 0,
            HealthStatus.Untested => 1,
            _ => 2,
        };
    }

    public static List<ServerTarget> Flatten(IEnumerable<RegionInfo> regions)
    {
        var list = new List<ServerTarget>();
        foreach (var region in regions)
        {
            if (region.AwgServers.Count == 0) continue;
            foreach (var server in region.AwgServers)
            {
                list.Add(new ServerTarget { Region = region, Server = server });
            }
        }
        return list;
    }

    /// <summary>Sort rule: handshake success (healthy) first by in-tunnel request latency, then untested, then failed.</summary>
    public static List<ServerTarget> SortForDisplay(
        IEnumerable<ServerTarget> targets,
        IReadOnlyDictionary<string, ServerHealthRecord> records,
        DateTimeOffset now,
        TimeSpan cooldown,
        ServerSortMode mode = ServerSortMode.Default,
        IReadOnlyCollection<string>? favorites = null,
        bool descending = false)
    {
        switch (mode)
        {
            case ServerSortMode.Latency:
                return targets
                    .OrderBy(t => LatencyKey(t, records, now, cooldown) == long.MaxValue ? 1 : 0)
                    .ThenBy(t => descending ? 0 : LatencyKey(t, records, now, cooldown))
                    .ThenByDescending(t => descending ? LatencyKey(t, records, now, cooldown) : 0)
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.Speed:
                return targets
                    .OrderBy(t => SpeedTested(t, records) ? 0 : 1)
                    .ThenBy(t => descending && SpeedTested(t, records) ? 0 : 1)
                    .ThenByDescending(t => descending ? SpeedValue(t, records) : 0)
                    .ThenBy(t => descending ? 0 : SpeedValue(t, records))
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => LatencyKey(t, records, now, cooldown))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.Country:
                return (descending
                        ? targets.OrderByDescending(t => string.IsNullOrWhiteSpace(t.Country) ? "" : t.Country, StringComparer.OrdinalIgnoreCase)
                        : targets.OrderBy(t => string.IsNullOrWhiteSpace(t.Country) ? "zz" : t.Country, StringComparer.OrdinalIgnoreCase))
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => LatencyKey(t, records, now, cooldown))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.Region:
                return (descending
                        ? targets.OrderByDescending(t => string.IsNullOrWhiteSpace(t.RegionName) ? t.RegionId : t.RegionName, StringComparer.OrdinalIgnoreCase)
                        : targets.OrderBy(t => string.IsNullOrWhiteSpace(t.RegionName) ? t.RegionId : t.RegionName, StringComparer.OrdinalIgnoreCase))
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => LatencyKey(t, records, now, cooldown))
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.Favorites:
                return (descending
                        ? targets.OrderBy(t => MainLogic.IsFavoriteTarget(favorites, t) ? 1 : 0)
                        : targets.OrderBy(t => MainLogic.IsFavoriteTarget(favorites, t) ? 0 : 1))
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => LatencyKey(t, records, now, cooldown))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.Server:
                return (descending
                        ? targets.OrderByDescending(IpSortKey).ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                        : targets.OrderBy(IpSortKey).ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            case ServerSortMode.LastTest:
                return targets
                    .OrderBy(t => HasTestTime(t, records) ? 0 : 1)
                    .ThenByDescending(t => descending ? TestTimeKey(t, records) : 0)
                    .ThenBy(t => descending ? 0 : TestTimeKey(t, records))
                    .ThenBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            default:
                return (descending
                        ? targets.OrderByDescending(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown)))
                        : targets.OrderBy(t => StatusRank(GetStatus(GetRecord(records, t.Key), now, cooldown))))
                    .ThenBy(t => LatencyKey(t, records, now, cooldown))
                    .ThenBy(t => t.RegionId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Server.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
        }
    }

    private static long IpSortKey(ServerTarget target)
    {
        if (!System.Net.IPAddress.TryParse(target.Server.Ip, out var ip)) return long.MaxValue;
        var bytes = ip.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return ((long)bytes[0] << 24) | ((long)bytes[1] << 16) | ((long)bytes[2] << 8) | bytes[3];
        }
        return long.MaxValue - 1;
    }

    private static bool HasTestTime(ServerTarget target, IReadOnlyDictionary<string, ServerHealthRecord> records)
    {
        var record = GetRecord(records, target.Key);
        return record != null && record.TestedAtUtc > DateTimeOffset.MinValue;
    }

    private static long TestTimeKey(ServerTarget target, IReadOnlyDictionary<string, ServerHealthRecord> records)
    {
        var record = GetRecord(records, target.Key);
        return record != null ? record.TestedAtUtc.UtcTicks : 0;
    }

    private static bool SpeedTested(ServerTarget target, IReadOnlyDictionary<string, ServerHealthRecord> records)
    {
        var record = GetRecord(records, target.Key);
        return record != null && record.DownloadMbps > 0;
    }

    private static double SpeedValue(ServerTarget target, IReadOnlyDictionary<string, ServerHealthRecord> records)
    {
        var record = GetRecord(records, target.Key);
        return record != null ? record.DownloadMbps : 0;
    }

    /// <summary>Default test set: all testable favorite servers, then one testable server per country.</summary>
    public static List<ServerTarget> BuildDefaultTestSet(
        IEnumerable<ServerTarget> all,
        IReadOnlyCollection<string> favorites,
        IReadOnlyDictionary<string, ServerHealthRecord> records,
        DateTimeOffset now,
        TimeSpan cooldown)
    {
        var list = all.ToList();
        var selected = new List<ServerTarget>();
        var selectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var coveredCountries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var target in list)
        {
            if (!MainLogic.IsFavoriteTarget(favorites, target)) continue;
            if (GetStatus(GetRecord(records, target.Key), now, cooldown) == HealthStatus.Failed) continue;
            if (selectedKeys.Add(target.Key))
            {
                selected.Add(target);
                coveredCountries.Add(CountryKey(target));
            }
        }
        foreach (var target in list)
        {
            if (selectedKeys.Contains(target.Key)) continue;
            if (GetStatus(GetRecord(records, target.Key), now, cooldown) == HealthStatus.Failed) continue;
            var country = CountryKey(target);
            if (coveredCountries.Contains(country)) continue;
            if (selectedKeys.Add(target.Key))
            {
                selected.Add(target);
                coveredCountries.Add(country);
            }
        }
        return selected;
    }

    public static List<ServerTarget> BuildFullTestSet(IEnumerable<ServerTarget> all)
    {
        return all.ToList();
    }

    /// <summary>All resolvable favorite servers in favorite order (C4 quick favorites health test).</summary>
    public static List<ServerTarget> SelectFavoriteTargets(IEnumerable<ServerTarget> all, IEnumerable<string>? favorites)
    {
        return MainLogic.ResolveHomeFavoriteTargets(all, favorites, int.MaxValue);
    }

    private static ServerHealthRecord? GetRecord(IReadOnlyDictionary<string, ServerHealthRecord> records, string key)
    {
        return records.TryGetValue(key, out var record) ? record : null;
    }

    private static long LatencyKey(ServerTarget target, IReadOnlyDictionary<string, ServerHealthRecord> records, DateTimeOffset now, TimeSpan cooldown)
    {
        var record = GetRecord(records, target.Key);
        if (record != null && GetStatus(record, now, cooldown) == HealthStatus.Healthy) return record.LatencyMs;
        return long.MaxValue;
    }

    private static string CountryKey(ServerTarget target)
    {
        return string.IsNullOrWhiteSpace(target.Country) ? "region:" + target.RegionId : target.Country.Trim().ToUpperInvariant();
    }
}
