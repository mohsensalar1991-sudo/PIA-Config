using System.Globalization;

namespace PiaConfig;

public enum StatusTone { Muted, Accent, Success, Error }

public sealed record StatusDisplay(string Text, StatusTone Tone);

public sealed record ConnectionButtonState(
    bool ConnectEnabled,
    bool DisconnectEnabled,
    bool CanCancelConnect);

public sealed record ServerListFilterResult(
    List<ServerTarget> OrderedTargets,
    List<string> Favorites,
    string FooterText);

public sealed record CountrySelectionResult(
    List<MainLogic.CountryOption> Options,
    string SelectedCountryCode,
    string ButtonText);

public sealed record SpeedUiState(
    bool TestEnabled,
    bool CancelEnabled,
    string ButtonContent,
    string UsageText,
    string StatusText);

/// <summary>
/// UI-free logic shared by the main window and tests: status display, list filters/sort, country
/// selection and health/speed test bookkeeping. Every path stays unit-testable.
/// </summary>
public static class MainWindowService
{
    public static StatusDisplay BuildStatusDisplay(
        QuickStatus? status,
        bool statusReadFailed,
        bool connectBusy,
        bool connecting,
        string connectingTargetName,
        string connectedDisplayName)
    {
        if (statusReadFailed) return new StatusDisplay("نامشخص", StatusTone.Error);
        var current = status ?? new QuickStatus();
        if (connectBusy && connecting)
        {
            string text = string.IsNullOrWhiteSpace(connectingTargetName)
                ? "در حال اتصال…"
                : "در حال اتصال به " + MainLogic.Ltr(connectingTargetName);
            return new StatusDisplay(text, StatusTone.Accent);
        }
        if (current.Connected)
        {
            return new StatusDisplay(TrayLogic.ConnectedLabel(current, connectedDisplayName), StatusTone.Success);
        }
        if (TrayLogic.NeedsDisconnectPrompt(current))
        {
            return new StatusDisplay("قطع — باقیمانده اتصال قبلی", StatusTone.Accent);
        }
        return new StatusDisplay("قطع", StatusTone.Muted);
    }

    public static ConnectionButtonState BuildConnectionButtons(
        QuickStatus status,
        bool loggedIn,
        bool hasSelectedTarget,
        bool connectBusy,
        bool connecting,
        bool testing,
        bool speedTesting,
        bool cancelRequested)
    {
        bool busy = connectBusy || testing || speedTesting;
        bool connectEnabled = !busy && loggedIn && hasSelectedTarget && !status.Connected;
        bool canCancelConnect = connectBusy && connecting && !cancelRequested;
        bool disconnectEnabled = canCancelConnect || (!busy && TrayLogic.NeedsDisconnectPrompt(status));
        return new ConnectionButtonState(connectEnabled, disconnectEnabled, canCancelConnect);
    }

    public static string BuildSelectionHint(
        QuickStatus status,
        bool loggedIn,
        bool hasSelectedTarget,
        string selectedTargetDisplayName,
        string selectedTargetIp)
    {
        if (!hasSelectedTarget)
        {
            return loggedIn
                ? "برای اتصال، یک سرور را از فهرست انتخاب کنید یا روی سرور دوبار کلیک کنید."
                : "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.";
        }
        if (!loggedIn)
        {
            return "برای اتصال، ابتدا با نام کاربری و رمز یا با نشست کلاینت PIA وارد شوید.";
        }
        if (status.Connected) return "";
        return "سرور انتخاب شده: " + MainLogic.Ltr(selectedTargetDisplayName) + " — " + MainLogic.Ltr(selectedTargetIp);
    }

    public static ServerListFilterResult ApplyServerFilter(
        IEnumerable<ServerTarget> allTargets,
        string? searchText,
        bool favoritesOnly,
        IReadOnlyCollection<string>? favorites,
        string? selectedCountryCode,
        IReadOnlyDictionary<string, ServerHealthRecord> healthRecords,
        DateTimeOffset now,
        ServerSortMode sortMode,
        bool sortDescending)
    {
        var all = allTargets.ToList();
        var favoriteList = favorites?.ToList() ?? new List<string>();
        var filtered = MainLogic.FilterServerTargets(all, searchText, favoritesOnly, favoriteList, selectedCountryCode);
        var ordered = ServerHealthLogic.SortForDisplay(
            filtered,
            healthRecords,
            now,
            ServerHealthLogic.FailureCooldown,
            sortMode,
            favoriteList,
            sortDescending);
        return new ServerListFilterResult(
            ordered,
            favoriteList,
            BuildFooterText(ordered.Count, all.Count, favoriteList.Count));
    }

    public static string BuildFooterText(int visibleCount, int totalCount, int favoritesCount)
    {
        return "نمایش " + MainLogic.Ltr(visibleCount.ToString(CultureInfo.InvariantCulture)) + " سرور از " +
               MainLogic.Ltr(totalCount.ToString(CultureInfo.InvariantCulture)) + " | علاقه مندی ها: " +
               MainLogic.Ltr(favoritesCount.ToString(CultureInfo.InvariantCulture));
    }

    public static bool DefaultSortDescending(ServerSortMode mode)
    {
        return mode is ServerSortMode.Speed or ServerSortMode.LastTest;
    }

    public static (ServerSortMode Mode, bool Descending) NextSortState(
        ServerSortMode currentMode,
        bool currentDescending,
        ServerSortMode clicked)
    {
        if (currentMode == clicked) return (currentMode, !currentDescending);
        return (clicked, DefaultSortDescending(clicked));
    }

    public static string BuildLastUpdatedText(DateTimeOffset? fetchedAtUtc, bool fromCache)
    {
        var text = "بروزرسانی: " + MainLogic.Ltr(MainLogic.FormatLastUpdated(fetchedAtUtc));
        if (fromCache) text += " (ذخیره شده)";
        return text;
    }

    public static string BuildLastUpdatedToolTip(DateTimeOffset? fetchedAtUtc, bool fromCache)
    {
        return "آخرین بروزرسانی فهرست سرورها: " + MainLogic.Ltr(MainLogic.FormatLastUpdated(fetchedAtUtc)) +
               (fromCache ? " (نسخه ذخیره شده)" : "");
    }

    public static CountrySelectionResult RefreshCountryOptions(IEnumerable<ServerTarget> allTargets, string? selectedCountryCode)
    {
        var options = MainLogic.BuildCountryOptions(allTargets);
        var code = selectedCountryCode ?? "";
        if (code.Length > 0 && !options.Any(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            code = "";
        }
        return new CountrySelectionResult(options, code, BuildCountryButtonText(options, code));
    }

    public static string BuildCountryButtonText(IEnumerable<MainLogic.CountryOption> options, string? selectedCountryCode)
    {
        var selected = options.FirstOrDefault(o => string.Equals(o.Code, selectedCountryCode ?? "", StringComparison.OrdinalIgnoreCase));
        if (selected is null || selected.Code.Length == 0) return "همه کشورها";
        return MainLogic.Ltr(selected.Label);
    }

    public static List<ServerTarget> SelectSpeedTargets(
        IEnumerable<ServerTarget> allTargets,
        IReadOnlyList<string> speedSelectionKeys,
        ServerTarget? selectedTarget)
    {
        var result = new List<ServerTarget>();
        if (speedSelectionKeys.Count > 0)
        {
            var all = allTargets.ToList();
            foreach (var key in speedSelectionKeys)
            {
                var match = all.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
                if (match is not null) result.Add(match);
            }
            if (result.Count > 0) return result;
        }
        if (selectedTarget is not null) result.Add(selectedTarget);
        return result;
    }

    public static SpeedUiState BuildSpeedUiState(
        IReadOnlyList<ServerTarget> targets,
        QuickStatus status,
        bool loggedIn,
        bool wireproxyExists,
        bool testing,
        long speedDownloadBytes,
        string? lastSpeedResult,
        Func<ServerTarget, string> displayName)
    {
        bool singleConnected = targets.Count == 1 && MainLogic.MatchesConnectedServer(targets[0], status);
        bool canRun = false;
        string readiness;
        if (targets.Count == 0)
        {
            readiness = "برای تست سرعت یک یا چند سرور را انتخاب کنید.";
        }
        else if (singleConnected)
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(displayName(targets[0])) + " از سرور " +
                        MainLogic.Ltr(targets[0].Server.Ip) + " از داخل تونل PiaConfig";
            canRun = true;
        }
        else if (!loggedIn)
        {
            readiness = "برای تست سرعت سرورهای دیگر ابتدا وارد حساب کاربری شوید.";
        }
        else if (!wireproxyExists)
        {
            readiness = "ابزار wireproxy-awg.exe در کنار برنامه پیدا نشد.";
        }
        else if (targets.Count == 1)
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(displayName(targets[0])) + " از سرور " +
                        MainLogic.Ltr(targets[0].Server.Ip) + " از طریق wireproxy (اتصال فعلی قطع نمی شود)";
            canRun = true;
        }
        else
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
                        " سرور به صورت پشت سر هم از طریق wireproxy (اتصال فعلی قطع نمی شود)";
            canRun = true;
        }
        string buttonContent = targets.Count > 1
            ? "تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور"
            : "تست سرعت سرور انتخاب شده";
        long totalBytes = speedDownloadBytes * Math.Max(1, targets.Count);
        string usage = targets.Count > 1
            ? "مصرف تقریبی برای " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور: " +
              MainLogic.Ltr(SpeedTester.FormatSizeMb(totalBytes)) + " مگابایت (هر سرور " +
              MainLogic.Ltr(SpeedTester.FormatSizeMb(speedDownloadBytes)) + " مگابایت)"
            : "مصرف تقریبی هر تست: " + MainLogic.Ltr(SpeedTester.FormatSizeMb(speedDownloadBytes)) + " مگابایت";
        if (targets.Count <= 1) usage += " | برای انتخاب چند سرور، Ctrl را نگه دارید و روی سرورها کلیک کنید.";
        string statusText = string.IsNullOrEmpty(lastSpeedResult) ? readiness : readiness + " | " + lastSpeedResult;
        return new SpeedUiState(canRun && !testing, false, buttonContent, usage, statusText);
    }

    public static string FormatMb(long bytes)
    {
        return (bytes / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture);
    }

    public static string DescribeSpeedError(string? error)
    {
        var raw = (error ?? "").Trim();
        if (raw.Length == 0) return "خطای نامشخص";
        if (raw.Contains("PC-6001", StringComparison.OrdinalIgnoreCase)) return "ابزار wireproxy-awg.exe پیدا نشد.";
        if (raw.Contains("PC-1001", StringComparison.OrdinalIgnoreCase)) return "برای تست سرورهای دیگر ابتدا وارد حساب کاربری شوید.";
        if (raw.Contains("PC-6004", StringComparison.OrdinalIgnoreCase)) return "پورت خالی برای تست سرعت پیدا نشد.";
        if (raw.Contains("PC-6011", StringComparison.OrdinalIgnoreCase)) return TemporaryRouteManager.GatewayMissingMessage;
        if (raw.Contains("PC-6012", StringComparison.OrdinalIgnoreCase)) return TemporaryRouteManager.RouteSetupFailedMessage;
        if (raw.Contains("PC-6002", StringComparison.OrdinalIgnoreCase)) return "wireproxy-awg برای تست سرعت شروع نشد.";
        if (raw.StartsWith("PC-6003:", StringComparison.OrdinalIgnoreCase))
        {
            return "اتصال تست از طریق wireproxy برقرار نشد: " + raw.Substring(raw.IndexOf(':') + 1).Trim();
        }
        return raw;
    }

    public static string BuildSpeedSummary(bool canceled, IReadOnlyList<string> summary, IReadOnlyList<string> failures)
    {
        var parts = new List<string>();
        if (canceled) parts.Add("تست لغو شد.");
        if (summary.Count > 0) parts.Add("موفق: " + string.Join(" | ", summary));
        if (failures.Count > 0) parts.Add("ناموفق: " + string.Join(" | ", failures));
        return parts.Count > 0 ? string.Join(" | ", parts) : (canceled ? "تست لغو شد." : "نتیجه ای ثبت نشد.");
    }

    public static void ApplySpeedResults(
        ServerHealthStore store,
        IEnumerable<(ServerTarget Target, SpeedTestResult Result)> successes,
        DateTimeOffset now)
    {
        foreach (var item in successes)
        {
            var existing = store.Records.TryGetValue(item.Target.Key, out var rec) ? rec : null;
            var updated = existing ?? new ServerHealthRecord { ServerKey = item.Target.Key, TestedAtUtc = DateTimeOffset.MinValue };
            updated.ServerKey = item.Target.Key;
            updated.DownloadMbps = item.Result.DownloadMbps;
            updated.SpeedTestedAtUtc = now;
            store.Records[item.Target.Key] = updated;
        }
    }

    public static string BuildHealthInitialText(string label, int targetCount)
    {
        return label + ": 0 از " + MainLogic.Ltr(targetCount.ToString(CultureInfo.InvariantCulture));
    }

    public static string BuildHealthProgressText(string label, HealthProgress progress)
    {
        return label + ": " + MainLogic.Ltr(progress.Completed.ToString(CultureInfo.InvariantCulture)) + " از " +
               MainLogic.Ltr(progress.Total.ToString(CultureInfo.InvariantCulture)) + " — سالم: " +
               MainLogic.Ltr(progress.HealthyCount.ToString(CultureInfo.InvariantCulture)) + "، ناموفق: " +
               MainLogic.Ltr(progress.FailedCount.ToString(CultureInfo.InvariantCulture));
    }

    public static string BuildHealthFinalStatus(
        string label,
        int targetCount,
        IReadOnlyList<HealthTestResult> results,
        string? errorText,
        bool canceled)
    {
        int healthyCount = results.Count(r => r.Healthy);
        int failedCount = results.Count - healthyCount;
        if (errorText != null)
        {
            return label + " ناموفق بود: " + errorText;
        }
        if (canceled)
        {
            return "تست لغو شد و نتایج تست شده ذخیره شد. سالم: " + MainLogic.Ltr(healthyCount.ToString(CultureInfo.InvariantCulture)) +
                   "، ناموفق: " + MainLogic.Ltr(failedCount.ToString(CultureInfo.InvariantCulture));
        }
        int notRun = targetCount - results.Count;
        return label + " پایان یافت — سالم: " + MainLogic.Ltr(healthyCount.ToString(CultureInfo.InvariantCulture)) +
               "، ناموفق: " + MainLogic.Ltr(failedCount.ToString(CultureInfo.InvariantCulture)) +
               (notRun > 0 ? "، انجام نشده: " + MainLogic.Ltr(notRun.ToString(CultureInfo.InvariantCulture)) : "");
    }

    public static void ApplyHealthResults(ServerHealthStore store, IEnumerable<HealthTestResult> results, DateTimeOffset now)
    {
        foreach (var result in results)
        {
            store.Records.TryGetValue(result.Target.Key, out var previous);
            store.Records[result.Target.Key] = new ServerHealthRecord
            {
                ServerKey = result.Target.Key,
                Healthy = result.Healthy,
                LatencyMs = result.LatencyMs,
                TestedAtUtc = now,
                Error = result.Error,
                DownloadMbps = previous?.DownloadMbps ?? 0,
                SpeedTestedAtUtc = previous?.SpeedTestedAtUtc,
            };
        }
    }
}
