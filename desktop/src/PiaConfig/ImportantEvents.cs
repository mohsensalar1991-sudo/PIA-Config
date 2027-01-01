using System.Globalization;
using System.IO;

namespace PiaConfig;

public sealed record ImportantEvent(DateTimeOffset TimeUtc, string Level, string Code, string Text);

/// <summary>
/// Picks only the significant rows from the app log (key lifecycle events plus warnings/errors)
/// and turns them into short Persian descriptions for the "رویدادها" tab.
/// </summary>
public static class ImportantEvents
{
    private static readonly HashSet<string> InfoCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PC-1000", "PC-1010", "PC-1021", "PC-2003", "PC-2010", "PC-3100", "PC-4000", "PC-8122", "PC-8128", "PC-8141",
        "PC-4100", "PC-4101", "PC-4104", "PC-4105", "PC-4131", "PC-4141", "PC-4144",
    };

    private static readonly HashSet<string> WarnCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PC-2002", "PC-3006", "PC-3101", "PC-3102", "PC-3103", "PC-3104", "PC-8115", "PC-8120", "PC-8124", "PC-8126", "PC-8127", "PC-8140", "PC-8142", "PC-8242",
        "PC-4103", "PC-4134", "PC-4136", "PC-4142", "PC-4145",
    };

    public static List<ImportantEvent> LoadRecent(string? path = null, int max = 120)
    {
        try
        {
            var p = path ?? AppPaths.LogFile;
            if (!File.Exists(p)) return new List<ImportantEvent>();
            var lines = File.ReadAllLines(p);
            return SelectImportant(lines, max);
        }
        catch
        {
            return new List<ImportantEvent>();
        }
    }

    /// <summary>Deletes the given important events from the log, leaving other important and diagnostic lines intact.</summary>
    public static int Delete(string? path, IEnumerable<ImportantEvent>? events)
    {
        var remaining = events?.ToList() ?? new List<ImportantEvent>();
        if (remaining.Count == 0) return 0;
        int removed = 0;
        bool ok = AppLog.Rewrite(lines =>
        {
            var keep = new List<string>(lines.Count);
            foreach (var line in lines)
            {
                var item = ParseLine(line);
                if (item is not null)
                {
                    int index = remaining.FindIndex(candidate => SameEvent(candidate, item));
                    if (index >= 0)
                    {
                        remaining.RemoveAt(index);
                        removed++;
                        continue;
                    }
                }
                keep.Add(line);
            }
            return keep;
        }, path);
        return ok ? removed : 0;
    }

    /// <summary>Deletes important events older than the cutoff, preserving every other log line.</summary>
    public static int CleanOlderThan(string? path, DateTimeOffset cutoffUtc)
    {
        int removed = 0;
        bool ok = AppLog.Rewrite(lines =>
        {
            var keep = new List<string>(lines.Count);
            foreach (var line in lines)
            {
                var item = ParseLine(line);
                if (item is not null && item.TimeUtc < cutoffUtc)
                {
                    removed++;
                    continue;
                }
                keep.Add(line);
            }
            return keep;
        }, path);
        return ok ? removed : 0;
    }

    /// <summary>Deletes all important events from the log, preserving diagnostic and other log lines.</summary>
    public static int Clear(string? path)
    {
        int removed = 0;
        bool ok = AppLog.Rewrite(lines =>
        {
            var keep = new List<string>(lines.Count);
            foreach (var line in lines)
            {
                if (ParseLine(line) is not null)
                {
                    removed++;
                    continue;
                }
                keep.Add(line);
            }
            return keep;
        }, path);
        return ok ? removed : 0;
    }

    private static bool SameEvent(ImportantEvent a, ImportantEvent b)
    {
        return a.TimeUtc == b.TimeUtc &&
               string.Equals(a.Level, b.Level, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.Code, b.Code, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.Text, b.Text, StringComparison.Ordinal);
    }

    public static List<ImportantEvent> SelectImportant(IEnumerable<string> lines, int max = 120)
    {
        var result = new List<ImportantEvent>();
        foreach (var line in lines)
        {
            var item = ParseLine(line);
            if (item is null) continue;
            result.Add(item);
        }
        if (result.Count > 0)
        {
            result = result.OrderBy(e => e.TimeUtc).ToList();
        }
        if (max > 0 && result.Count > max)
        {
            result = result.GetRange(result.Count - max, max);
        }
        result.Reverse();
        return result;
    }

    public static ImportantEvent? ParseLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int tsEnd = line.IndexOf(' ');
        if (tsEnd <= 0) return null;
        var tsText = line.Substring(0, tsEnd);
        if (!DateTimeOffset.TryParse(tsText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
            return null;
        int levelStart = line.IndexOf('[', tsEnd);
        int levelEnd = levelStart >= 0 ? line.IndexOf(']', levelStart + 1) : -1;
        if (levelStart < 0 || levelEnd < 0) return null;
        var level = line.Substring(levelStart + 1, levelEnd - levelStart - 1).Trim().ToUpperInvariant();
        int codeStart = line.IndexOf('[', levelEnd + 1);
        int codeEnd = codeStart >= 0 ? line.IndexOf(']', codeStart + 1) : -1;
        if (codeStart < 0 || codeEnd < 0) return null;
        var code = line.Substring(codeStart + 1, codeEnd - codeStart - 1).Trim().ToUpperInvariant();
        var message = codeEnd + 1 < line.Length ? line.Substring(codeEnd + 1).Trim() : "";

        bool important;
        if (level == "ERR") important = true;
        else if (level == "INFO") important = InfoCodes.Contains(code);
        else if (level == "WARN") important = WarnCodes.Contains(code);
        else important = false;
        if (!important) return null;

        return new ImportantEvent(time, level, code, Describe(code, level, message));
    }

    private static string Describe(string code, string level, string message)
    {
        switch (code.ToUpperInvariant())
        {
            case "PC-1000":
                if (message.Contains("logged out", StringComparison.OrdinalIgnoreCase)) return "خروج از حساب کاربری";
                if (message.Contains("session imported", StringComparison.OrdinalIgnoreCase)) return "ورود با نشست کلاینت PIA";
                if (message.Contains("login succeeded", StringComparison.OrdinalIgnoreCase)) return "ورود موفق به حساب کاربری";
                return "به روزرسانی وضعیت حساب کاربری";
            case "PC-1010":
            {
                var region = Field(message, "region");
                var server = ServerLabel(region);
                return server.Length > 0 ? "درخواست اتصال به سرور " + server : "درخواست اتصال به سرور";
            }
            case "PC-1021":
            {
                var upstream = UpstreamAdapterName(message);
                return upstream.Length > 0 ? "اتصال از داخل VPN دیگر (" + Ltr(upstream) + ")" : "اتصال از داخل VPN دیگر";
            }
            case "PC-2010":
                return "توکن ورود PIA دریافت شد";
            case "PC-2003":
                if (level == "INFO")
                {
                    var via = After(message, "via ");
                    if (via.Length > 0) return "ورود به سرور PIA از مسیر " + Ltr(via) + " انجام شد";
                    return "ورود به سرور PIA انجام شد";
                }
                return "ورود به سرور PIA ناموفق بود";
            case "PC-3100":
            {
                var ip = Field(message, "exit_ip");
                return ip.Length > 0 ? "اتصال برقرار شد — IP خروج: " + Ltr(ip) : "اتصال برقرار شد";
            }
            case "PC-4000":
                return "اتصال قطع شد و تنظیمات اینترنت به حالت عادی برگشت";
            case "PC-8120":
            {
                var region = Field(message, "region");
                var server = ServerLabel(region);
                return server.Length > 0
                    ? "اتصال قطع شد؛ تلاش برای اتصال مجدد به سرور " + server
                    : "اتصال قطع شد؛ تلاش برای اتصال مجدد";
            }
            case "PC-8115":
            case "PC-8242":
            {
                var reason = Field(message, "reason");
                var server = ServerLabel(Field(message, "region"));
                if (server.Length > 0)
                {
                    return reason.Length > 0
                        ? "اتصال قطع شد؛ سرور: " + server + "؛ دلیل ثبت شده: " + Ltr(reason)
                        : "اتصال قطع شد؛ سرور: " + server;
                }
                return reason.Length > 0
                    ? "اتصال قطع شد؛ دلیل ثبت شده: " + Ltr(reason)
                    : "اتصال قطع شد؛ دلیل در گزارش تشخیصی ثبت شد";
            }
            case "PC-8122":
                return "اتصال مجدد برقرار شد";
            case "PC-8124":
                return "اتصال مجدد ناموفق بود؛ اینترنت عادی برگردانده شد";
            case "PC-8126":
                return "پاک سازی ناقص بعد از اتصال مجدد؛ تلاش خودکار برای پاک سازی ادامه دارد";
            case "PC-8127":
                return "تلاش خودکار پاک سازی ناقص ناموفق بود؛ تلاش بعدی ادامه دارد";
            case "PC-8128":
                return "پاک سازی ناقص با تلاش خودکار کامل شد";
            case "PC-4100":
                return "اتصال به طور موقت متوقف شد";
            case "PC-4101":
                return "اتصال بعد از توقف موقت برقرار شد";
            case "PC-4103":
                return "اتصال دوباره بعد از توقف موقت ناموفق بود";
            case "PC-4104":
                return "توقف موقت پس از اجرای برنامه بازیابی شد";
            case "PC-4105":
                return "زمان توقف موقت گذشته بود؛ اتصال دوباره شروع شد";
            case "PC-4131":
                return "اتصال خودکار هنگام اجرا برقرار شد";
            case "PC-4134":
                return "اتصال خودکار هنگام اجرا ناموفق بود";
            case "PC-4136":
                return "اتصال خودکار هنگام اجرا انجام نشد";
            case "PC-4141":
                return "بروزرسانی خودکار فهرست سرورها انجام شد";
            case "PC-4142":
                return "بروزرسانی خودکار فهرست سرورها ناموفق بود";
            case "PC-4144":
                return "تست خودکار سلامت علاقه مندی ها انجام شد";
            case "PC-4145":
                return "تست خودکار سلامت علاقه مندی ها ناموفق بود";
            case "PC-8140":
                return "در شروع برنامه باقیمانده اتصال قبلی پیدا شد و پاکسازی شروع شد";
            case "PC-8141":
                return "باقیمانده اتصال قبلی پاک شد";
            case "PC-8142":
                return "پاک کردن باقیمانده اتصال قبلی کامل نشد";
            case "PC-2002":
                return level == "ERR" ? "دریافت فهرست سرورها ناموفق بود" : "بروزرسانی فهرست سرورها ناموفق بود";
            case "PC-3006":
                return level == "ERR" ? "تایید اتصال تونل در زمان مقرر انجام نشد" : "IP عمومی قبل از اتصال مشخص نشد؛ اتصال ادامه پیدا کرد";
            case "PC-3101":
                return "مسیر اینترنت " + Ltr("IPv6") + " خارج از تونل فعال است و ممکن است نشت کند";
            case "PC-3102":
                return "تنظیمات " + Ltr("DNS") + " ممکن است از تونل عبور نکند و نشت کند";
            case "PC-3103":
                return "بررسی وب پس از اتصال ناموفق بود؛ اتصال با IP خروج تایید شد";
            case "PC-3104":
                return "بررسی اتصال پس از برقراری با هشدار انجام شد";
            case "PC-3004":
                return "مسیر پیش فرض اینترنت پیدا نشد";
            case "PC-3010":
                return "اتصال به همه سرورهای پیشنهادی ناموفق بود";
            case "PC-4001":
                return "پاکسازی اتصال قبلی کامل نشد";
            case "PC-2005":
                return "تایید گواهی امنیتی سرور ناموفق بود";
            case "PC-2006":
                return "درخواست اتصال به سرور ناموفق بود";
            case "PC-6010":
                return "تست سلامت سرورها ناموفق بود";
            case "PC-8123":
                return "اتصال مجدد خودکار با خطا مواجه شد";
            case "PC-8125":
                return "پاکسازی بعد از اتصال مجدد با خطا مواجه شد";
            case "PC-8030":
                return "خروج از برنامه با خطا مواجه شد";
            case "PC-1002":
                return "ورود یا نشست ذخیره شده معتبر نیست";
            case "PC-1001":
                return "برای اتصال باید وارد حساب کاربری شوید";
            case "PC-3001":
                return "سرویس تونل اجرا شد";
            case "PC-3002":
                return "آداپتور تونل آماده شد";
            default:
                return (level == "ERR" ? "خطای برنامه" : "هشدار برنامه") + " (کد " + Ltr(code) + ")";
        }
    }

    private static string Field(string message, string name)
    {
        int idx = message.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "";
        int start = idx + name.Length + 1;
        int end = start;
        while (end < message.Length && !char.IsWhiteSpace(message[end]) && message[end] != ';' && message[end] != ',') end++;
        return message.Substring(start, end - start).Trim();
    }

    private static string UpstreamAdapterName(string message)
    {
        const string startMarker = "adapter=";
        const string endMarker = " ifIndex=";
        int start = message.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return "";
        start += startMarker.Length;
        int end = message.IndexOf(endMarker, start, StringComparison.OrdinalIgnoreCase);
        if (end < 0) end = message.Length;
        return message.Substring(start, end - start).Trim();
    }

    private static string After(string message, string marker)
    {
        int idx = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "";
        return message.Substring(idx + marker.Length).Trim();
    }

    private const string StreamingSuffix = " - Stream+";

    private static string ServerLabel(string region)
    {
        var value = (region ?? "").Trim();
        if (value.Length == 0) return "";
        var name = ServerNaming.ResolveRegionName(value);
        if (name.Length == 0) name = MainLogic.CleanRegionName(value);
        return FormatServerLabel(name);
    }

    internal static string FormatServerLabel(string? name)
    {
        var text = (name ?? "").Trim();
        if (text.Length == 0) return "";
        if (text.EndsWith(StreamingSuffix, StringComparison.OrdinalIgnoreCase))
        {
            string baseName = ServerNaming.StripStreamingSuffix(text);
            if (baseName.Length > 0) return Ltr(baseName) + " - " + Ltr("Stream+");
        }
        return Ltr(text);
    }

    public static string Ltr(string value) => MainLogic.Ltr(value);
}
