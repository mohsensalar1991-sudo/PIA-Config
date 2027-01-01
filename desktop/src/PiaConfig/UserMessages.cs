using System.Text.RegularExpressions;

namespace PiaConfig;

/// <summary>Short Persian wording for user-facing messages (no Arabic letter forms or diacritics).</summary>
public static class UserMessages
{
    private static readonly Regex CodeRegex = new(@"PC-\d{4}", RegexOptions.Compiled);

    public static string CodeOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var m = CodeRegex.Match(text);
        return m.Success ? m.Value : "";
    }

    public static string PersianError(string? text)
    {
        var raw = text ?? "";
        if (raw.Contains("PC-4020", StringComparison.OrdinalIgnoreCase))
        {
            return "قطع اتصال کامل انجام نشد و آثاری از اتصال قبلی باقی مانده است.";
        }
        var code = CodeOf(raw);
        switch (code)
        {
            case "PC-1001": return "برای اتصال ابتدا وارد حساب کاربری شوید.";
            case "PC-1002": return "اطلاعات ورود یا نشست ذخیره شده معتبر نیست؛ دوباره وارد شوید.";
            case "PC-1005": return "برنامه باید با دسترسی مدیر اجرا شود.";
            case "PC-2002": return "منطقه یا فهرست سرورها در دسترس نیست.";
            case "PC-2003": return "ورود به سرور PIA ناموفق بود؛ چند لحظه بعد دوباره تلاش کنید.";
            case "PC-2004": return "اتصال به سرور برقرار نشد.";
            case "PC-2005": return "تایید گواهی امنیتی سرور ناموفق بود.";
            case "PC-2006": return "درخواست اتصال به سرور ناموفق بود.";
            case "PC-3001": return "اجرای سرویس تونل ناموفق بود.";
            case "PC-3002": return "آماده سازی آداپتور تونل ناموفق بود.";
            case "PC-3004": return "مسیر شبکه لازم برای اتصال پیدا نشد.";
            case "PC-3006": return "تایید اتصال تونل ناموفق بود و پاسخی از تونل دریافت نشد. اگر VPN دیگری روشن است، مطمئن شوید در حالت TUN وصل است و دوباره تلاش کنید.";
            case "PC-3010": return "اتصال به همه سرورهای پیشنهادی ناموفق بود.";
            case "PC-4001": return "پاکسازی اتصال قبلی کامل نشد.";
            case "PC-4012": return "پاکسازی بعد از اتصال ناموفق کامل نشد.";
            case "PC-6001": return "ابزار تست سلامت سرورها پیدا نشد.";
            case "PC-6004": return "پورت خالی برای تست سلامت سرورها پیدا نشد.";
            case "PC-6010": return "تست سلامت سرورها ناموفق بود.";
            case "PC-6011": return TemporaryRouteManager.GatewayMissingMessage;
            case "PC-6012": return TemporaryRouteManager.RouteSetupFailedMessage;
            case "PC-7000":
            case "PC-7001": return "خطا در خواندن وضعیت شبکه ویندوز.";
            case "PC-8101": return "ذخیره نشست کلاینت PIA ناموفق بود.";
            case "PC-8100": return "خطا در ورود به حساب کاربری.";
            default:
                return code.Length > 0
                    ? "خطای برنامه (کد " + MainLogic.Ltr(code) + ")"
                    : "خطای نامشخص در برنامه";
        }
    }

    public static string LoginFailure(PiaStepException ex)
    {
        if (string.Equals(ex.Message, "invalid username or password", StringComparison.OrdinalIgnoreCase))
        {
            return "ورود ناموفق بود: نام کاربری یا رمز عبور نادرست است.";
        }
        if (ex.RateLimited)
        {
            return "ورود ناموفق بود: سرور ورود PIA موقتا درخواست ها را محدود کرده است. چند دقیقه بعد دوباره تلاش کنید.";
        }
        if (ex.Message.StartsWith("token request failed", StringComparison.OrdinalIgnoreCase))
        {
            return "ورود ناموفق بود: اتصال به سرورهای ورود PIA برقرار نشد. چند لحظه بعد دوباره تلاش کنید. جزییات در بخش رویدادها ثبت شد.";
        }
        if (string.Equals(ex.Message, "token request cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return "ورود لغو شد.";
        }
        return "ورود ناموفق بود: " + PersianError(ex.Code);
    }

    public static string SessionImportError(string? error)
    {
        var e = error ?? "";
        if (e.Contains("not found", StringComparison.OrdinalIgnoreCase))
            return "فایل حساب کاربری کلاینت رسمی PIA پیدا نشد. مطمین شوید کلاینت PIA نصب است.";
        if (e.Contains("not logged in", StringComparison.OrdinalIgnoreCase))
            return "در کلاینت رسمی PIA وارد حساب کاربری نشده اید.";
        if (e.Contains("no username or token", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("not a JSON object", StringComparison.OrdinalIgnoreCase))
            return "اطلاعات حساب کاربری در فایل کلاینت PIA کامل نیست.";
        if (e.Contains("valid JSON", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("could not read", StringComparison.OrdinalIgnoreCase))
            return "خواندن اطلاعات حساب کاربری کلاینت PIA ممکن نشد.";
        return "خواندن نشست کلاینت PIA ممکن نشد.";
    }
}
