using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace PiaConfig;

public enum UpdateCheckStatus
{
    UpToDate = 0,
    UpdateAvailable = 1,
    NoRelease = 2,
    Failed = 3,
}

public sealed record UpdateReleaseInfo(string TagName, string Version, string HtmlUrl);

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string CurrentVersion,
    string LatestVersion,
    string HtmlUrl,
    string Message);

/// <summary>
/// Checks the latest published release through GitHub's numeric repository endpoint, which keeps
/// the account name out of the installed binary.
/// </summary>
public static class UpdateChecker
{
    public const string LatestReleaseUrl = "https://api.github.com/repositories/1509933922/releases/latest";
    private const string UserAgent = "PiaConfig-Desktop/0.1";

    public static string NormalizeVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string value = text.Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value.Substring(1);
        int cut = value.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) value = value.Substring(0, cut);
        var parts = value.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Length > 4) return "";
        var normalized = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 0)
            {
                return "";
            }
            normalized.Add(number.ToString(CultureInfo.InvariantCulture));
        }
        return string.Join(".", normalized);
    }

    public static int CompareVersions(string? left, string? right)
    {
        var l = ParseParts(left);
        var r = ParseParts(right);
        if (l is null || r is null) return 0;
        for (int i = 0; i < 4; i++)
        {
            int a = i < l.Length ? l[i] : 0;
            int b = i < r.Length ? r[i] : 0;
            if (a < b) return -1;
            if (a > b) return 1;
        }
        return 0;
    }

    public static UpdateCheckResult Evaluate(
        string? currentVersion,
        string? latestTag,
        string? htmlUrl,
        bool noRelease = false)
    {
        string current = NormalizeVersion(currentVersion);
        if (current.Length == 0)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, "", "", "", "نسخه فعلی برنامه برای بررسی بروزرسانی معتبر نیست.");
        }
        if (noRelease)
        {
            return new UpdateCheckResult(UpdateCheckStatus.NoRelease, current, "", "",
                "هنوز نسخه منتشر شده ای برای بررسی وجود ندارد.");
        }
        string latest = NormalizeVersion(latestTag);
        if (latest.Length == 0)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, "", "",
                "پاسخ بررسی بروزرسانی معتبر نیست.");
        }
        if (CompareVersions(latest, current) > 0)
        {
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, current, latest, htmlUrl ?? "",
                "نسخه تازه " + MainLogic.Ltr("v" + latest) + " موجود است.");
        }
        return new UpdateCheckResult(UpdateCheckStatus.UpToDate, current, latest, "",
            "برنامه بروز است (" + MainLogic.Ltr("v" + current) + ").");
    }

    public static async Task<UpdateCheckResult> CheckAsync(
        string? currentVersion,
        Func<CancellationToken, Task<UpdateReleaseInfo?>>? fetch = null,
        CancellationToken ct = default)
    {
        try
        {
            UpdateReleaseInfo? info;
            if (fetch is not null)
            {
                info = await fetch(ct);
            }
            else
            {
                info = await FetchLatestAsync(ct);
            }
            if (info is null) return Evaluate(currentVersion, null, null, noRelease: true);
            return Evaluate(currentVersion, info.TagName, info.HtmlUrl);
        }
        catch (OperationCanceledException)
        {
            string current = NormalizeVersion(currentVersion);
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, "", "",
                "بررسی بروزرسانی لغو شد.");
        }
        catch (Exception ex)
        {
            string current = NormalizeVersion(currentVersion);
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, "", "",
                "بررسی بروزرسانی ناموفق بود: " + ex.GetType().Name);
        }
    }

    private static async Task<UpdateReleaseInfo?> FetchLatestAsync(CancellationToken ct)
    {
        var handler = HttpFactory.CreateHandler(useProxy: false, connectTimeoutMs: 5000, allowAutoRedirect: false);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        using var response = await client.GetAsync(LatestReleaseUrl, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        string text = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        string tag = root.TryGetProperty("tag_name", out var tagElement) && tagElement.ValueKind == JsonValueKind.String
            ? tagElement.GetString() ?? ""
            : "";
        string htmlUrl = root.TryGetProperty("html_url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String
            ? urlElement.GetString() ?? ""
            : "";
        if (string.IsNullOrWhiteSpace(tag)) return null;
        return new UpdateReleaseInfo(tag, NormalizeVersion(tag), htmlUrl);
    }

    private static int[]? ParseParts(string? text)
    {
        string normalized = NormalizeVersion(text);
        if (normalized.Length == 0) return null;
        var parts = normalized.Split('.');
        var values = new int[4];
        for (int i = 0; i < parts.Length && i < values.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return null;
        }
        return values;
    }
}
