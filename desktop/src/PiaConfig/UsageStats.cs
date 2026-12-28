using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PiaConfig;

public sealed class UsageDayRecord
{
    public long RxBytes { get; set; }
    public long TxBytes { get; set; }

    [JsonIgnore]
    public long TotalBytes => RxBytes + TxBytes;
}

public sealed class UsageStatsFile
{
    public int Version { get; set; } = 1;
    public Dictionary<string, UsageDayRecord> Days { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string LastSessionStartedUtc { get; set; } = "";
    public long LastRxBytes { get; set; }
    public long LastTxBytes { get; set; }
}

public enum UsageReportRange
{
    Day = 0,
    Week = 1,
    Month = 2,
}

public sealed class UsageReportRow
{
    public string Label { get; init; } = "";
    public long Bytes { get; init; }
    public string ValueText { get; init; } = "";
    public double Percent { get; init; }
    public string ShareText { get; init; } = "";
}

public sealed class UsageReport
{
    public UsageReportRange Range { get; init; }
    public long TodayBytes { get; init; }
    public long WeekBytes { get; init; }
    public long MonthBytes { get; init; }
    public string TodayText { get; init; } = "";
    public string WeekText { get; init; } = "";
    public string MonthText { get; init; } = "";
    public IReadOnlyList<UsageReportRow> Rows { get; init; } = Array.Empty<UsageReportRow>();
    public string TotalText { get; init; } = "";
    public string AverageText { get; init; } = "";
    public string PeakLabel { get; init; } = "";
    public string PeakText { get; init; } = "";
}

/// <summary>Pure daily traffic aggregation and day/week/month reports for the Usage tab.</summary>
public static class UsageStatsLogic
{
    public const int RetentionDays = 400;

    public static string DayKey(DateTimeOffset nowUtc)
    {
        return nowUtc.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static bool TryParseDayKey(string? key, out DateTime dayUtc)
    {
        dayUtc = default;
        if (string.IsNullOrWhiteSpace(key)) return false;
        if (!DateTime.TryParseExact(key.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
        {
            return false;
        }
        dayUtc = DateTime.SpecifyKind(parsed.Date, DateTimeKind.Utc);
        return true;
    }

    public static Dictionary<string, UsageDayRecord> EnsureDays(UsageStatsFile? file)
    {
        if (file is null) return new Dictionary<string, UsageDayRecord>(StringComparer.OrdinalIgnoreCase);
        if (file.Days is null)
        {
            file.Days = new Dictionary<string, UsageDayRecord>(StringComparer.OrdinalIgnoreCase);
            return file.Days;
        }
        if (!ReferenceEquals(file.Days.Comparer, StringComparer.OrdinalIgnoreCase))
        {
            var copy = new Dictionary<string, UsageDayRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in file.Days)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null) continue;
                if (TryParseDayKey(pair.Key, out var day))
                {
                    copy[DayKey(new DateTimeOffset(day, TimeSpan.Zero))] = pair.Value;
                }
            }
            file.Days = copy;
        }
        return file.Days;
    }

    public static void RecordBytes(UsageStatsFile file, DateTimeOffset nowUtc, long deltaRx, long deltaTx)
    {
        if (file is null) return;
        long rx = Math.Max(0, deltaRx);
        long tx = Math.Max(0, deltaTx);
        if (rx == 0 && tx == 0) return;
        file.Version = 1;
        var days = EnsureDays(file);
        string key = DayKey(nowUtc);
        if (!days.TryGetValue(key, out var record) || record is null)
        {
            record = new UsageDayRecord();
            days[key] = record;
        }
        record.RxBytes = Math.Max(0, record.RxBytes) + rx;
        record.TxBytes = Math.Max(0, record.TxBytes) + tx;
        Prune(file, nowUtc);
    }

    public static void Prune(UsageStatsFile file, DateTimeOffset nowUtc)
    {
        if (file?.Days is null || file.Days.Count == 0) return;
        DateTime reference = nowUtc.UtcDateTime.Date;
        foreach (var key in file.Days.Keys)
        {
            if (TryParseDayKey(key, out var day) && day > reference) reference = day;
        }
        var cutoff = reference.AddDays(-RetentionDays);
        var remove = new List<string>();
        foreach (var pair in file.Days)
        {
            if (!TryParseDayKey(pair.Key, out var day) || day < cutoff) remove.Add(pair.Key);
        }
        foreach (var key in remove) file.Days.Remove(key);
    }

    public static DateTime StartOfWeekUtc(DateTime dateUtc)
    {
        var day = DateTime.SpecifyKind(dateUtc.Date, DateTimeKind.Utc);
        int diff = ((int)day.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        return day.AddDays(-diff);
    }

    public static DateTime StartOfMonthUtc(DateTime dateUtc)
    {
        var day = DateTime.SpecifyKind(dateUtc.Date, DateTimeKind.Utc);
        return new DateTime(day.Year, day.Month, 1, 0, 0, 0, DateTimeKind.Utc);
    }

    public static long SumRange(UsageStatsFile? file, DateTime startInclusiveUtc, DateTime endExclusiveUtc)
    {
        if (file?.Days is null || file.Days.Count == 0) return 0;
        long total = 0;
        foreach (var pair in file.Days)
        {
            if (pair.Value is null) continue;
            if (!TryParseDayKey(pair.Key, out var day)) continue;
            if (day < startInclusiveUtc || day >= endExclusiveUtc) continue;
            total += Math.Max(0, pair.Value.RxBytes) + Math.Max(0, pair.Value.TxBytes);
        }
        return total;
    }

    public static UsageReport BuildReport(UsageStatsFile? file, DateTimeOffset nowUtc, UsageReportRange range)
    {
        _ = EnsureDays(file);
        DateTime today = nowUtc.UtcDateTime.Date;
        DateTime weekStart = StartOfWeekUtc(today);
        DateTime monthStart = StartOfMonthUtc(today);

        long todayBytes = SumRange(file, today, today.AddDays(1));
        long weekBytes = SumRange(file, weekStart, weekStart.AddDays(7));
        long monthBytes = SumRange(file, monthStart, monthStart.AddMonths(1));

        var rawRows = new List<(string Label, long Bytes)>();
        switch (range)
        {
            case UsageReportRange.Week:
                for (int i = 0; i < 7; i++)
                {
                    var start = weekStart.AddDays(-7 * i);
                    string label = i == 0 ? "هفته جاری"
                        : i == 1 ? "هفته قبل"
                        : MainLogic.Ltr(i.ToString(CultureInfo.InvariantCulture)) + " هفته قبل";
                    rawRows.Add((label, SumRange(file, start, start.AddDays(7))));
                }
                break;
            case UsageReportRange.Month:
                for (int i = 0; i < 6; i++)
                {
                    var start = monthStart.AddMonths(-i);
                    string label = i == 0 ? "این ماه"
                        : i == 1 ? "ماه قبل"
                        : MainLogic.Ltr(i.ToString(CultureInfo.InvariantCulture)) + " ماه قبل";
                    rawRows.Add((label, SumRange(file, start, start.AddMonths(1))));
                }
                break;
            default:
                for (int i = 0; i < 7; i++)
                {
                    var day = today.AddDays(-i);
                    string label = i == 0 ? "امروز"
                        : i == 1 ? "دیروز"
                        : MainLogic.Ltr(i.ToString(CultureInfo.InvariantCulture)) + " روز قبل";
                    rawRows.Add((label, SumRange(file, day, day.AddDays(1))));
                }
                break;
        }

        long total = rawRows.Sum(r => r.Bytes);
        long max = rawRows.Count == 0 ? 0 : rawRows.Max(r => r.Bytes);
        long peakBytes = max;
        string peakLabel = max > 0 ? rawRows.First(r => r.Bytes == max).Label : "—";
        var rows = rawRows.Select(r => new UsageReportRow
        {
            Label = r.Label,
            Bytes = r.Bytes,
            ValueText = FormatBytes(r.Bytes),
            Percent = max > 0 ? Math.Round(r.Bytes * 100.0 / max, 2) : 0,
            ShareText = MainLogic.Ltr(total > 0
                ? Math.Round(r.Bytes * 100.0 / total, 0).ToString("0", CultureInfo.InvariantCulture) + "%"
                : "0%"),
        }).ToList();

        return new UsageReport
        {
            Range = range,
            TodayBytes = todayBytes,
            WeekBytes = weekBytes,
            MonthBytes = monthBytes,
            TodayText = FormatBytes(todayBytes),
            WeekText = FormatBytes(weekBytes),
            MonthText = FormatBytes(monthBytes),
            Rows = rows,
            TotalText = FormatBytes(total),
            AverageText = FormatBytes(rows.Count > 0 ? total / rows.Count : 0),
            PeakLabel = peakLabel,
            PeakText = peakBytes > 0 ? FormatBytes(peakBytes) : "—",
        };
    }

    public static string FormatBytes(long bytes)
    {
        return MainLogic.Ltr(MainLogic.FormatBytes(Math.Max(0, bytes)));
    }
}

public static class UsageStatsStore
{
    public static string DefaultPath => AppPaths.UsageFile;

    private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static UsageStatsFile Load(string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (!File.Exists(p)) return new UsageStatsFile();
            var loaded = JsonSerializer.Deserialize<UsageStatsFile>(File.ReadAllText(p), ReadOpts);
            if (loaded is null) return new UsageStatsFile();
            if (loaded.Version <= 0) loaded.Version = 1;
            UsageStatsLogic.EnsureDays(loaded);
            return loaded;
        }
        catch
        {
            return new UsageStatsFile();
        }
    }

    public static void Save(UsageStatsFile file, string? path = null)
    {
        try
        {
            if (file is null) return;
            var p = path ?? DefaultPath;
            if (path is null) AppPaths.EnsureDataDir();
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(file, WriteOpts), new UTF8Encoding(false));
            File.Move(tmp, p, true);
            if (path is null) AppPaths.RestrictAcl(p, directory: false);
        }
        catch
        {
            // usage stats are best effort; failures never break the app
        }
    }

    public static bool Reset(string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (!File.Exists(p)) return false;
            File.Delete(p);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Shared traffic tracker: adds only the byte delta since the previous sample (and handles counter
/// resets and new sessions) so the window, tray and old window never count the same bytes twice.
/// </summary>
public sealed class UsageStatsTracker
{
    public static UsageStatsTracker Default { get; } = new(null);
    public static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);

    private readonly string _path;
    private readonly object _gate = new();
    private UsageStatsFile? _file;
    private bool _baselineLoaded;
    private string _lastSessionKey = "";
    private long _lastRx;
    private long _lastTx;
    private DateTimeOffset _lastSaveUtc = DateTimeOffset.MinValue;

    public UsageStatsTracker(string? path = null)
    {
        _path = path ?? UsageStatsStore.DefaultPath;
    }

    public string Path => _path;

    public void RecordSample(
        TunnelStats? stats,
        DateTimeOffset? sessionStartedUtc,
        DateTimeOffset nowUtc,
        bool forceSave = false)
    {
        if (stats is null || !stats.Available) return;
        long rx = Math.Max(0, stats.RxBytes);
        long tx = Math.Max(0, stats.TxBytes);
        string sessionKey = sessionStartedUtc.HasValue
            ? sessionStartedUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            : "";
        lock (_gate)
        {
            EnsureBaselineLocked();
            long deltaRx;
            long deltaTx;
            if (!_baselineLoaded || !string.Equals(_lastSessionKey, sessionKey, StringComparison.Ordinal))
            {
                deltaRx = rx;
                deltaTx = tx;
            }
            else
            {
                deltaRx = rx >= _lastRx ? rx - _lastRx : rx;
                deltaTx = tx >= _lastTx ? tx - _lastTx : tx;
            }
            _lastSessionKey = sessionKey;
            _lastRx = rx;
            _lastTx = tx;
            _baselineLoaded = true;
            if (deltaRx <= 0 && deltaTx <= 0)
            {
                if (forceSave) FlushLocked();
                return;
            }
            RecordBytesLocked(deltaRx, deltaTx, nowUtc, forceSave);
        }
    }

    public void RecordBytes(long deltaRx, long deltaTx, DateTimeOffset nowUtc, bool forceSave = true)
    {
        if (deltaRx <= 0 && deltaTx <= 0) return;
        lock (_gate)
        {
            RecordBytesLocked(deltaRx, deltaTx, nowUtc, forceSave);
        }
    }

    public void Flush()
    {
        lock (_gate)
        {
            FlushLocked();
        }
    }

    public void ResetBaseline()
    {
        lock (_gate)
        {
            _baselineLoaded = true;
            _lastSessionKey = "";
            _lastRx = 0;
            _lastTx = 0;
        }
    }

    private void RecordBytesLocked(long deltaRx, long deltaTx, DateTimeOffset nowUtc, bool forceSave)
    {
        if (_file is null)
        {
            _file = UsageStatsStore.Load(_path);
            UsageStatsLogic.EnsureDays(_file);
        }
        UsageStatsLogic.RecordBytes(_file, nowUtc, deltaRx, deltaTx);
        _file.LastSessionStartedUtc = _lastSessionKey;
        _file.LastRxBytes = _lastRx;
        _file.LastTxBytes = _lastTx;
        if (forceSave || nowUtc < _lastSaveUtc || nowUtc - _lastSaveUtc >= SaveInterval)
        {
            UsageStatsStore.Save(_file, _path);
            _lastSaveUtc = nowUtc;
        }
    }

    private void EnsureBaselineLocked()
    {
        if (_baselineLoaded) return;
        _file ??= UsageStatsStore.Load(_path);
        UsageStatsLogic.EnsureDays(_file);
        string storedSession = _file.LastSessionStartedUtc ?? "";
        if (storedSession.Length > 0 || _file.LastRxBytes > 0 || _file.LastTxBytes > 0)
        {
            _lastSessionKey = storedSession;
            _lastRx = Math.Max(0, _file.LastRxBytes);
            _lastTx = Math.Max(0, _file.LastTxBytes);
            _baselineLoaded = true;
        }
    }

    private void FlushLocked()
    {
        if (_file is null) return;
        UsageStatsStore.Save(_file, _path);
    }
}
