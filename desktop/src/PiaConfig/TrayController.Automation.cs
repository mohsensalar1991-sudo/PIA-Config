using System.Globalization;

namespace PiaConfig;

/// <summary>
/// Wave 2.3 automation for the tray controller: Snooze, auto-connect/restore on launch and
/// scheduled background refresh/health tests. All tunnel work goes through the existing
/// ConnectWithUiAsync/DisconnectWithUiAsync paths; the tunnel core, lease and watchdog stay unchanged.
/// </summary>
public sealed partial class TrayController
{
    private DateTimeOffset? _snoozeUntilUtc;
    private DateTimeOffset? _snoozeStartedAtUtc;
    private string _snoozeRegion = "";
    private string _snoozeServerIp = "";
    private string _snoozeServerCn = "";
    private bool _snoozeResumeInProgress;
    private CancellationTokenSource? _launchAutomationCts;
    private bool _launchAutomationRunning;
    private bool _scheduledTasksBusy;
    private DateTimeOffset? _nextScheduledListRefreshUtc;
    private DateTimeOffset? _nextScheduledHealthTestUtc;
    private int _scheduledListRefreshHours;
    private int _scheduledHealthTestHours;

    public event Action? HealthResultsChanged;
    public event Action? ScheduledListRefreshed;

    public bool HasActiveSnooze => AutomationLogic.IsSnoozeActive(_snoozeUntilUtc, DateTimeOffset.UtcNow);

    private void LoadAutomationStateFromDisk()
    {
        try
        {
            var state = AutomationStateStore.Load();
            _snoozeUntilUtc = state.SnoozeUntilUtc;
            _snoozeStartedAtUtc = state.SnoozeStartedAtUtc;
            _snoozeRegion = state.SnoozeRegion;
            _snoozeServerIp = state.SnoozeServerIp;
            _snoozeServerCn = state.SnoozeServerCn;
            _nextScheduledListRefreshUtc = state.NextScheduledListRefreshUtc;
            _nextScheduledHealthTestUtc = state.NextScheduledHealthTestUtc;
            _scheduledListRefreshHours = state.ScheduledListRefreshHours;
            _scheduledHealthTestHours = state.ScheduledHealthTestHours;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4148", "could not load automation state: " + ex.GetType().Name);
        }
    }

    private void SaveAutomationState()
    {
        try
        {
            var state = new AutomationState
            {
                SnoozeUntilUtc = _snoozeUntilUtc,
                SnoozeStartedAtUtc = _snoozeStartedAtUtc,
                SnoozeRegion = _snoozeRegion,
                SnoozeServerIp = _snoozeServerIp,
                SnoozeServerCn = _snoozeServerCn,
                NextScheduledListRefreshUtc = _nextScheduledListRefreshUtc,
                NextScheduledHealthTestUtc = _nextScheduledHealthTestUtc,
                ScheduledListRefreshHours = _scheduledListRefreshHours,
                ScheduledHealthTestHours = _scheduledHealthTestHours,
            };
            AutomationStateStore.Save(state);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4148", "could not save automation state: " + ex.GetType().Name);
        }
    }

    private void ClearSnoozeState(string reason)
    {
        bool had = _snoozeUntilUtc.HasValue || _snoozeRegion.Length > 0 ||
                   _snoozeServerIp.Length > 0 || _snoozeServerCn.Length > 0;
        _snoozeUntilUtc = null;
        _snoozeStartedAtUtc = null;
        _snoozeRegion = "";
        _snoozeServerIp = "";
        _snoozeServerCn = "";
        if (!had) return;
        SaveAutomationState();
        AppLog.Info("PC-4106", "snooze state cleared reason=" + reason);
    }

    private void CancelPendingLaunchAutomation()
    {
        try { _launchAutomationCts?.Cancel(); } catch { }
    }

    /// <summary>Called by the window when automation settings (flags/intervals) change.</summary>
    public void OnAutomationSettingsChanged()
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(OnAutomationSettingsChanged));
            return;
        }
        try
        {
            var settings = SettingsStore.Load();
            bool scheduledEnabled = settings.FeatureFlags?.ScheduledRefresh == true;
            EnsureScheduledRefreshState(settings, scheduledEnabled, DateTimeOffset.UtcNow, log: true);
            UpdateVisuals();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4148", "automation settings update failed: " + ex.GetType().Name);
        }
    }

    public async Task<bool> StartSnoozeAsync(int minutes)
    {
        if (_disposed || _exiting || _busy || _reconnecting) return false;
        int normalized = AutomationLogic.NormalizeSnoozeMinutes(minutes);
        RefreshStatus();
        if (!_status.Connected)
        {
            ShowMessage("توقف موقت", "برای توقف موقت ابتدا باید متصل باشید.", true);
            return false;
        }
        var settings = SettingsStore.Load();
        if (settings.FeatureFlags?.Snooze != true)
        {
            ShowMessage("توقف موقت", "توقف موقت در تنظیمات روشن نیست.", true);
            return false;
        }
        string region = (_status.Region ?? "").Trim();
        if (region.Length == 0) region = (settings.LastRegion ?? "").Trim();
        if (region.Length == 0)
        {
            ShowMessage("توقف موقت", "منطقه سرور متصل مشخص نیست؛ توقف موقت انجام نشد.", true);
            return false;
        }
        string ip = (_status.ServerIp ?? "").Trim();
        string cn = (_status.ServerCn ?? "").Trim();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DateTimeOffset until = now.AddMinutes(normalized);
        // Persist the snooze intent before disconnecting so a crash mid-disconnect still resumes.
        _snoozeUntilUtc = until;
        _snoozeStartedAtUtc = now;
        _snoozeRegion = region;
        _snoozeServerIp = ip;
        _snoozeServerCn = cn;
        SaveAutomationState();
        int code = await DisconnectWithUiAsync(showCompletionToast: false, automatedSnooze: true);
        if (code != 0)
        {
            ClearSnoozeState("disconnect-failed");
            UpdateVisuals();
            return false;
        }
        AppLog.Info("PC-4100", $"snooze started minutes={normalized} until={until:o} region={region}");
        ShowToast("توقف موقت",
            "اتصال برای " + MainLogic.Ltr(normalized.ToString(CultureInfo.InvariantCulture)) +
            " دقیقه متوقف شد و بعد خودکار وصل می شود.", ToastTone.Info, 5000);
        UpdateVisuals();
        return true;
    }

    public async Task<bool> ResumeSnoozeAsync()
    {
        if (_disposed || _exiting || _busy || _reconnecting || _snoozeResumeInProgress) return false;
        if (!_snoozeUntilUtc.HasValue) return false;
        _snoozeResumeInProgress = true;
        try
        {
            var settings = SettingsStore.Load();
            string region = (_snoozeRegion ?? "").Trim();
            string ip = (_snoozeServerIp ?? "").Trim();
            if (region.Length == 0)
            {
                region = !string.IsNullOrWhiteSpace(settings.LastServerRegion)
                    ? settings.LastServerRegion
                    : settings.LastRegion;
                ip = settings.LastServerIp ?? "";
            }
            ClearSnoozeState("resume");
            UpdateVisuals();
            if (string.IsNullOrWhiteSpace(region))
            {
                ShowAutoConnectNotice("ادامه اتصال",
                    "سروری برای اتصال دوباره ذخیره نشده است؛ از پنجره برنامه وصل شوید.", false);
                return false;
            }
            AppLog.Info("PC-4102", $"snooze resume requested region={region}");
            bool ok = await RunAutoConnectAttemptsAsync(region, ip, "snooze", "snooze-resume",
                "اتصال مجدد بعد از توقف موقت ناموفق بود");
            if (ok) AppLog.Info("PC-4101", $"snooze resumed region={region}");
            else AppLog.Warn("PC-4103", $"snooze resume failed region={region}");
            return ok;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4103", "snooze resume failed: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally
        {
            _snoozeResumeInProgress = false;
        }
    }

    public void RunLaunchAutomation(StartupRecoveryOutcome outcome)
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => RunLaunchAutomation(outcome)));
            return;
        }
        _ = RunLaunchAutomationCoreAsync(outcome ?? StartupRecoveryOutcome.Empty);
    }

    private async Task RunLaunchAutomationCoreAsync(StartupRecoveryOutcome outcome)
    {
        if (_disposed || _exiting) return;
        try
        {
            LoadAutomationStateFromDisk();
            var settings = SettingsStore.Load();
            var now = DateTimeOffset.UtcNow;
            bool snoozeEnabled = settings.FeatureFlags?.Snooze == true;
            bool autoConnectEnabled = settings.FeatureFlags?.AutoConnectOnLaunch == true;
            bool scheduledEnabled = settings.FeatureFlags?.ScheduledRefresh == true;
            if (!snoozeEnabled && (_snoozeUntilUtc.HasValue || _snoozeRegion.Length > 0))
            {
                ClearSnoozeState("feature-disabled");
                UpdateVisuals();
            }
            else if (snoozeEnabled && _snoozeUntilUtc.HasValue && _snoozeRegion.Length > 0)
            {
                if (_snoozeUntilUtc.Value > now)
                {
                    AppLog.Info("PC-4104", $"snooze restored until={_snoozeUntilUtc.Value:o} region={_snoozeRegion}");
                    UpdateVisuals();
                    EnsureScheduledRefreshState(settings, scheduledEnabled, now, log: true);
                    return;
                }
                string region = _snoozeRegion;
                AppLog.Info("PC-4105", $"snooze expired while app was not running; resuming region={region}");
                bool resumed = await ResumeSnoozeAsync();
                EnsureScheduledRefreshState(settings, scheduledEnabled, now, log: true);
                if (!resumed && !_disposed && !_exiting)
                {
                    // ResumeSnoozeAsync already informed the user; do not run a second auto-connect.
                }
                return;
            }
            EnsureScheduledRefreshState(settings, scheduledEnabled, now, log: true);
            if (AutomationLogic.IsSnoozeActive(_snoozeUntilUtc, now))
            {
                UpdateVisuals();
                return;
            }
            var quick = new ConnectionManager().GetQuickStatus();
            bool alreadyConnected = quick.Connected;
            var plan = AutomationLogic.DecideLaunchAutoConnect(
                autoConnectEnabled,
                alreadyConnected,
                CredentialStore.Load() is not null,
                settings.LastRegion,
                settings.LastServerIp,
                settings.LastServerCn,
                outcome.Region,
                outcome.ServerIp,
                outcome.ServerCn,
                outcome.PreviousConnectionActive);
            switch (plan.Decision)
            {
                case AutoConnectDecision.Disabled:
                    AppLog.Info("PC-4132", "launch auto-connect disabled");
                    return;
                case AutoConnectDecision.AlreadyConnected:
                    AppLog.Info("PC-4130", "launch auto-connect skipped: tunnel already connected");
                    return;
                case AutoConnectDecision.NoTarget:
                    AppLog.Warn("PC-4136", "launch auto-connect skipped: no server target saved");
                    ShowAutoConnectNotice("اتصال خودکار انجام نشد",
                        "سروری برای اتصال خودکار ذخیره نشده است. از پنجره برنامه یک سرور انتخاب و وصل شوید.", false);
                    return;
                case AutoConnectDecision.NoCredentials:
                    AppLog.Warn("PC-4136", "launch auto-connect skipped: not logged in");
                    ShowAutoConnectNotice("اتصال خودکار انجام نشد",
                        "برای اتصال خودکار باید وارد حساب کاربری شوید.", true);
                    return;
                case AutoConnectDecision.Connect:
                    AppLog.Info("PC-4130", $"launch auto-connect start source={plan.Source} region={plan.RegionId}");
                    await RunAutoConnectAttemptsAsync(plan.RegionId, plan.ServerIp, plan.Source, "startup",
                        "اتصال خودکار ناموفق بود");
                    return;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4134", "launch automation failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private async Task<bool> RunAutoConnectAttemptsAsync(
        string region, string? serverIp, string source, string reason, string failureTitle)
    {
        if (_launchAutomationRunning) return false;
        _launchAutomationRunning = true;
        var cts = new CancellationTokenSource();
        _launchAutomationCts = cts;
        string lastError = "";
        try
        {
            for (int attempt = 1; attempt <= AutomationLogic.AutoConnectMaxAttempts; attempt++)
            {
                if (_disposed || _exiting || cts.IsCancellationRequested)
                {
                    AppLog.Info("PC-4133", $"auto connect cancelled source={source} reason={reason} attempt={attempt}");
                    return false;
                }
                var current = new ConnectionManager().GetQuickStatus();
                if (current.Connected)
                {
                    _status = current;
                    UpdateVisuals();
                    return true;
                }
                AppLog.Info("PC-4135", $"auto connect attempt attempt={attempt}/{AutomationLogic.AutoConnectMaxAttempts} source={source} reason={reason} region={region}");
                int code = await ConnectWithUiAsync(
                    region,
                    string.IsNullOrWhiteSpace(serverIp) ? null : serverIp,
                    silent: true,
                    automated: true);
                if (_disposed || _exiting) return false;
                if (code == 0)
                {
                    var connected = _status.Connected ? _status : new ConnectionManager().GetQuickStatus();
                    _status = connected;
                    UpdateVisuals();
                    AppLog.Info("PC-4131", $"auto connect succeeded source={source} reason={reason} region={region} attempt={attempt}");
                    string display = StatusDisplayName(connected);
                    if (display.Length == 0) display = ServerNaming.ResolveCountryName(region);
                    ShowToast("اتصال خودکار برقرار شد", display.Length > 0 ? display : "تونل امن فعال شد.", ToastTone.Success, 4500);
                    return true;
                }
                if (code == 2)
                {
                    AppLog.Info("PC-4133", $"auto connect cancelled by user source={source} reason={reason}");
                    return false;
                }
                lastError = _lastConnectError.Length > 0 ? _lastConnectError : "اتصال برقرار نشد.";
                if (attempt < AutomationLogic.AutoConnectMaxAttempts)
                {
                    int delayMs = AutomationLogic.AutoConnectRetryDelayMs(attempt);
                    AppLog.Warn("PC-4135", $"auto connect attempt failed attempt={attempt}/{AutomationLogic.AutoConnectMaxAttempts} source={source} retry_in_ms={delayMs}");
                    try
                    {
                        await Task.Delay(delayMs, cts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        AppLog.Info("PC-4133", $"auto connect retry cancelled source={source} reason={reason}");
                        return false;
                    }
                }
            }
            AppLog.Warn("PC-4134", $"auto connect failed after {AutomationLogic.AutoConnectMaxAttempts} attempts source={source} reason={reason} region={region}");
            if (!_disposed && !_exiting)
            {
                string message = "اتصال به سرور ذخیره شده انجام نشد." +
                                 (lastError.Length > 0 ? "\n" + lastError : "") +
                                 "\n\nبرنامه متوقف نشد؛ برای تلاش دوباره از دکمه اتصال در پنجره استفاده کنید.";
                ShowAutoConnectNotice(failureTitle, message, false);
            }
            return false;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4134", "auto connect failed: " + ex.GetType().Name + ": " + ex.Message);
            if (!_disposed && !_exiting) ShowAutoConnectNotice(failureTitle, ex.Message, false);
            return false;
        }
        finally
        {
            if (ReferenceEquals(_launchAutomationCts, cts)) _launchAutomationCts = null;
            _launchAutomationRunning = false;
            try { cts.Dispose(); } catch { }
        }
    }

    private void ShowAutoConnectNotice(string title, string message, bool showLogin)
    {
        try
        {
            ShowToast(title, message, ToastTone.Error, 6000);
            OpenMainWindow(showLogin: showLogin);
            ShowMessage(title, message, true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4134", "showing auto-connect notice failed: " + ex.GetType().Name);
        }
    }

    private async Task OnAutomationTickAsync()
    {
        if (_disposed || _exiting) return;
        var now = DateTimeOffset.UtcNow;
        if (_snoozeUntilUtc.HasValue)
        {
            if (_status.Connected && !_busy && !_reconnecting)
            {
                ClearSnoozeState("connected");
                AppLog.Info("PC-4102", "snooze cleared: tunnel is connected");
                UpdateVisuals();
            }
            else if (!_busy && !_reconnecting && !_snoozeResumeInProgress && now >= _snoozeUntilUtc.Value)
            {
                await ResumeSnoozeAsync();
                return;
            }
        }
        if (_busy || _reconnecting || _cleanupRetryPending) return;
        await TickScheduledRefreshAsync();
    }

    private void EnsureScheduledRefreshState(UiSettings settings, bool scheduledEnabled, DateTimeOffset now, bool log)
    {
        try
        {
            if (!scheduledEnabled)
            {
                bool had = _nextScheduledListRefreshUtc.HasValue || _nextScheduledHealthTestUtc.HasValue ||
                           _scheduledListRefreshHours > 0 || _scheduledHealthTestHours > 0;
                _nextScheduledListRefreshUtc = null;
                _nextScheduledHealthTestUtc = null;
                _scheduledListRefreshHours = 0;
                _scheduledHealthTestHours = 0;
                if (had)
                {
                    SaveAutomationState();
                    if (log) AppLog.Info("PC-4147", "scheduled refresh disabled");
                }
                return;
            }
            int listHours = AutomationLogic.NormalizeScheduledListRefreshHours(settings.ScheduledListRefreshHours);
            int healthHours = AutomationLogic.NormalizeScheduledHealthHours(settings.ScheduledHealthTestHours);
            bool changed = false;
            if (!_nextScheduledListRefreshUtc.HasValue || _scheduledListRefreshHours != listHours)
            {
                _scheduledListRefreshHours = listHours;
                _nextScheduledListRefreshUtc = AutomationLogic.NextScheduledRun(now, listHours);
                changed = true;
            }
            if (!_nextScheduledHealthTestUtc.HasValue || _scheduledHealthTestHours != healthHours)
            {
                _scheduledHealthTestHours = healthHours;
                _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRun(now, healthHours);
                changed = true;
            }
            if (changed)
            {
                SaveAutomationState();
                if (log) AppLog.Info("PC-4147", $"scheduled refresh armed list_hours={listHours} health_hours={healthHours}");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4148", "scheduled refresh setup failed: " + ex.GetType().Name);
        }
    }

    private async Task TickScheduledRefreshAsync()
    {
        if (_scheduledTasksBusy) return;
        var settings = SettingsStore.Load();
        if (settings.FeatureFlags?.ScheduledRefresh != true) return;
        var now = DateTimeOffset.UtcNow;
        EnsureScheduledRefreshState(settings, true, now, log: false);
        bool listDue = AutomationLogic.IsScheduledTaskDue(_nextScheduledListRefreshUtc, now);
        bool healthDue = AutomationLogic.IsScheduledTaskDue(_nextScheduledHealthTestUtc, now);
        if (!listDue && !healthDue) return;
        _scheduledTasksBusy = true;
        try
        {
            if (listDue)
            {
                await RunScheduledListRefreshAsync();
            }
            if (healthDue && !_disposed && !_exiting)
            {
                await RunScheduledHealthTestAsync();
            }
        }
        finally
        {
            _scheduledTasksBusy = false;
        }
    }

    private async Task RunScheduledListRefreshAsync()
    {
        int hours = _scheduledListRefreshHours > 0 ? _scheduledListRefreshHours : AutomationLogic.DefaultScheduledListRefreshHours;
        AppLog.Info("PC-4140", "scheduled server list refresh start");
        try
        {
            var list = await Task.Run(() => PiaApi.GetServerListAsync());
            _nextScheduledListRefreshUtc = AutomationLogic.NextScheduledRun(DateTimeOffset.UtcNow, hours);
            SaveAutomationState();
            AppLog.Info("PC-4141", $"scheduled server list refresh done regions={list.Regions.Count} next={_nextScheduledListRefreshUtc:o}");
            PublishAutomationEvent(() => ScheduledListRefreshed?.Invoke());
        }
        catch (Exception ex)
        {
            _nextScheduledListRefreshUtc = AutomationLogic.NextScheduledRetry(
                DateTimeOffset.UtcNow, AutomationLogic.BackgroundFailureRetryMinutes);
            SaveAutomationState();
            AppLog.Warn("PC-4142", "scheduled server list refresh failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private async Task RunScheduledHealthTestAsync()
    {
        int hours = _scheduledHealthTestHours > 0 ? _scheduledHealthTestHours : AutomationLogic.DefaultScheduledHealthHours;
        using var testGuard = NamedMutexGuard.TryAcquire(NamedMutexGuard.BackgroundTestMutexName, 0, out _, out _);
        if (testGuard is null)
        {
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRetry(
                DateTimeOffset.UtcNow, AutomationLogic.BackgroundBusyRetryMinutes);
            SaveAutomationState();
            AppLog.Info("PC-4146", "scheduled health test skipped: another test is running");
            return;
        }
        var settings = SettingsStore.Load();
        List<ServerTarget> targets;
        try
        {
            var list = await Task.Run(() => PiaApi.GetServerListAsync());
            var all = ServerHealthLogic.Flatten(list.Regions);
            targets = ServerHealthLogic.SelectFavoriteTargets(all, settings.Favorites);
        }
        catch (Exception ex)
        {
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRetry(
                DateTimeOffset.UtcNow, AutomationLogic.BackgroundFailureRetryMinutes);
            SaveAutomationState();
            AppLog.Warn("PC-4145", "scheduled health test could not prepare targets: " + ex.GetType().Name + ": " + ex.Message);
            return;
        }
        if (targets.Count == 0)
        {
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRun(DateTimeOffset.UtcNow, hours);
            SaveAutomationState();
            AppLog.Info("PC-4146", "scheduled health test skipped: no favorite servers in the list");
            return;
        }
        if (CredentialStore.Load() is null)
        {
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRun(DateTimeOffset.UtcNow, hours);
            SaveAutomationState();
            AppLog.Info("PC-4146", "scheduled health test skipped: not logged in");
            return;
        }
        AppLog.Info("PC-4143", $"scheduled health test start targets={targets.Count}");
        try
        {
            var results = await Task.Run(() => new HealthTester().RunAsync(targets, null, CancellationToken.None, 4));
            var now = DateTimeOffset.UtcNow;
            var store = ServerHealthStore.Load();
            MainWindowService.ApplyHealthResults(store, results, now);
            store.Save();
            int healthy = results.Count(r => r.Healthy);
            int failed = results.Count - healthy;
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRun(DateTimeOffset.UtcNow, hours);
            SaveAutomationState();
            AppLog.Info("PC-4144", $"scheduled health test done targets={targets.Count} healthy={healthy} failed={failed} next={_nextScheduledHealthTestUtc:o}");
            PublishAutomationEvent(() => HealthResultsChanged?.Invoke());
        }
        catch (Exception ex)
        {
            _nextScheduledHealthTestUtc = AutomationLogic.NextScheduledRetry(
                DateTimeOffset.UtcNow, AutomationLogic.BackgroundFailureRetryMinutes);
            SaveAutomationState();
            AppLog.Warn("PC-4145", "scheduled health test failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void PublishAutomationEvent(Action action)
    {
        try
        {
            if (_dispatcher.CheckAccess()) action();
            else _dispatcher.BeginInvoke(action);
        }
        catch
        {
        }
    }
}
