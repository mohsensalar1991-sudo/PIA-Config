using System.Globalization;

namespace PiaConfig;

public sealed record ServerComparisonRow(
    string Key,
    string DisplayName,
    string ServerIp,
    string CountryCode,
    bool Healthy,
    long LatencyMs,
    double DownloadMbps,
    string LatencyText,
    string SpeedText,
    string StatusText);

public enum ServerComparisonAction { None, ConnectBest, RunDefaultTest }

/// <summary>Pure model for the B7 multi-server comparison dialog (test results side by side).</summary>
public static class ServerComparisonLogic
{
    public const int MaxRows = 8;
    public const string DialogTitle = "مقایسه سرورها";
    public const string EmptyMessage = "اول تست سلامت را اجرا کنید.";
    public const string ConnectBestText = "اتصال به بهترین";
    public const string RunDefaultTestText = "تست پیش فرض";
    public const string CloseText = "بستن";
    public const string NoBestText = "کمترین تاخیر: —";

    public static List<ServerComparisonRow> BuildRows(
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        Func<ServerTarget, string>? displayName,
        int maxRows = MaxRows)
    {
        var result = new List<ServerComparisonRow>();
        if (targets is null || records is null || maxRows <= 0) return result;
        foreach (var target in targets)
        {
            if (target is null) continue;
            if (!records.TryGetValue(target.Key, out var record) || record is null) continue;
            if (record.TestedAtUtc <= DateTimeOffset.MinValue) continue;
            string name = displayName is not null ? (displayName(target) ?? "").Trim() : "";
            if (name.Length == 0) name = ServerNaming.SingleName(target);
            if (name.Length == 0) name = target.Server.Cn.Length > 0 ? target.Server.Cn : target.Server.Ip;
            bool healthy = record.Healthy;
            long latency = healthy ? Math.Max(0, record.LatencyMs) : 0;
            string latencyText = healthy
                ? MainLogic.Ltr(latency.ToString(CultureInfo.InvariantCulture)) + " ms"
                : "خطا";
            string speedText = record.DownloadMbps > 0
                ? MainLogic.Ltr(record.DownloadMbps.ToString("0.#", CultureInfo.InvariantCulture))
                : "—";
            result.Add(new ServerComparisonRow(
                target.Key,
                name,
                target.Server.Ip,
                (target.Country ?? "").Trim().ToUpperInvariant(),
                healthy,
                latency,
                record.DownloadMbps,
                latencyText,
                speedText,
                healthy ? "سالم" : "ناموفق"));
        }
        return result
            .OrderBy(r => r.Healthy ? 0 : 1)
            .ThenBy(r => r.Healthy ? r.LatencyMs : long.MaxValue)
            .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .Take(maxRows)
            .ToList();
    }

    public static bool HasConnectableBest(IReadOnlyList<ServerComparisonRow>? rows)
    {
        return rows is not null && rows.Any(r => r.Healthy && r.LatencyMs > 0);
    }

    public static ServerComparisonRow? Best(IReadOnlyList<ServerComparisonRow>? rows)
    {
        if (rows is null) return null;
        return rows.FirstOrDefault(r => r.Healthy && r.LatencyMs > 0);
    }

    public static string BestSummary(IReadOnlyList<ServerComparisonRow>? rows)
    {
        var best = Best(rows);
        return best is null ? NoBestText : "کمترین تاخیر: " + MainLogic.Ltr(best.DisplayName);
    }
}
