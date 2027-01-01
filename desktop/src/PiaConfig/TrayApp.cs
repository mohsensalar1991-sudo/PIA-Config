using System.Threading;

namespace PiaConfig;

public static class TrayApp
{
    private const string ShowWindowEventName = "Local\\PiaConfigShowWindow";

    public static int Run()
    {
        StartupTiming.Reset();
        using var mutex = new Mutex(true, "Local\\PiaConfigTrayInstance", out bool createdNew);
        if (!createdNew)
        {
            // A running instance already owns the tray icon: ask it to show its main window instead of
            // silently exiting (double-clicking the shortcut again now does something useful).
            SignalExistingInstance();
            return 0;
        }
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName, out _);
        var app = new System.Windows.Application
        {
            ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown,
        };
        TrayController? controller = null;
        RegisteredWaitHandle? showWait = null;
        app.Startup += (_, _) =>
        {
            controller = new TrayController(app.Dispatcher);
            StartupTiming.Mark("controller");
            showWait = ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) =>
            {
                try { app.Dispatcher.BeginInvoke(new Action(() => controller?.ShowMainWindow())); } catch { }
            }, null, Timeout.Infinite, executeOnlyOnce: false);
            // Show the window before any startup network work begins; background work never blocks the UI.
            bool showWindowOnStart = true;
            try { showWindowOnStart = !SettingsStore.Load().StartInTray; }
            catch { }
            StartupTiming.Mark("settings");
            if (showWindowOnStart) controller?.ShowMainWindow();
            StartupTiming.Mark("windowReady");
            var startupSummary = StartupTiming.Summary();
            _ = Task.Run(() =>
            {
                try { AppLog.Info("PC-8300", "startup timing " + startupSummary); }
                catch { }
            });
            // Favorites migration does not need to block the first window paint; the window itself
            // also migrates favorites against the cached server list during construction.
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                try { SettingsStore.MigrateFavoritesFromCache(); }
                catch (Exception ex) { AppLog.Warn("PC-8316", "favorite migration failed: " + ex.GetType().Name); }
            }), System.Windows.Threading.DispatcherPriority.Background);
            _ = Task.Run(async () =>
            {
                var recovery = await RunStartupRecoveryAsync();
                try { controller?.RunLaunchAutomation(recovery); }
                catch (Exception ex) { AppLog.Warn("PC-4134", "launch automation dispatch failed: " + ex.GetType().Name); }
            });
            // Refresh the server list cache in the background on app start; never blocks the UI.
            _ = Task.Run(async () =>
            {
                try
                {
                    await PiaApi.GetServerListAsync();
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-2002", "startup server list refresh failed: " + ex.GetType().Name);
                }
            });
            // Keep the optional Windows startup scheduled task in sync with the saved setting.
            _ = Task.Run(() =>
            {
                try
                {
                    var settings = SettingsStore.Load();
                    if (settings.StartWithWindows)
                    {
                        if (StartupTaskManager.VerifyInstalled(AppPaths.ExePath, out _)) return;
                        if (!StartupTaskManager.SetEnabled(true, AppPaths.ExePath, out var error))
                        {
                            AppLog.Warn("PC-8315", "startup task sync failed: " + error);
                        }
                        return;
                    }
                    if (StartupTaskManager.IsInstalled(out bool installed, out _) && installed &&
                        !StartupTaskManager.TryRemove(out var removeError))
                    {
                        AppLog.Warn("PC-8315", "stale startup task removal failed: " + removeError);
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-8315", "startup task sync failed: " + ex.GetType().Name);
                }
            });
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            AppLog.Error("PC-8099", "unhandled UI exception: " + e.Exception.GetType().Name + ": " + e.Exception.Message);
            try
            {
                AppDialog.Error(null, "PiaConfig", "خطای غیرمنتظره: " + e.Exception.Message);
            }
            catch
            {
            }
            e.Handled = true;
        };
        app.Exit += (_, _) =>
        {
            try { showWait?.Unregister(null); } catch { }
            controller?.Dispose();
        };
        try
        {
            return app.Run();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8098", "tray application failed: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ShowWindowEventName);
            ev.Set();
        }
        catch
        {
            // existing instance is closing or not ready; nothing else to do
        }
    }

    /// <summary>
    /// Crash/reboot recovery: if the app was not running but a tunnel state, service or temporary
    /// config from a previous run remains (and the tunnel is not currently up), remove it cleanly.
    /// A missing or corrupted state.json is never a reason to tear down a tunnel that is actually
    /// up; corrupted state files are quarantined instead. Also removes leftover health-test
    /// temporary configs (they contain generated private keys).
    /// </summary>
    private static async Task<StartupRecoveryOutcome> RunStartupRecoveryAsync()
    {
        try
        {
            HealthTester.CleanupStaleTempFiles();
            TemporaryRouteManager.CleanupStaleRoutes();
            var inspection = RecoveryInspector.Inspect();
            var outcome = BuildStartupOutcome(inspection);
            var plan = RecoveryLogic.DecideStartupRecovery(inspection);
            if (plan.QuarantineCorruptState && !plan.RunDisconnectCleanup)
            {
                StateStore.TryQuarantineCorrupt(out _, out _, reason: inspection.StateReason);
            }
            if (plan.QuarantineCorruptLease && !plan.RunDisconnectCleanup)
            {
                if (!LeaseStore.QuarantineIfInvalid(out _, out var leaseError))
                {
                    AppLog.Warn("PC-8202", "startup recovery: invalid tunnel lease could not be quarantined: " + (leaseError ?? "lease mutex unavailable"));
                }
            }
            if (plan.PreserveTunnel)
            {
                if (inspection.StateHealth != StateFileHealth.Valid || inspection.LeaseHealth != LeaseFileStatus.Valid || plan.ReportUnresolved)
                {
                    AppLog.Info("PC-8145", $"startup recovery: active tunnel preserved (state={inspection.StateHealth} lease={inspection.LeaseHealth} captureOk={inspection.CaptureOk})");
                }
                return outcome;
            }
            if (!plan.RunDisconnectCleanup) return outcome;
            AppLog.Warn("PC-8140", $"startup recovery: cleaning leftover tunnel state (state={inspection.StateHealth} service={inspection.ServiceExists} running={inspection.ServiceRunning} adapter={inspection.TunnelAdapterExists})");
            var errors = new List<string>();
            var cm = new ConnectionManager(_ => { }, errors.Add);
            int code = await cm.DisconnectAsync();
            if (code == 0)
            {
                AppLog.Info("PC-8141", "startup recovery: leftover tunnel removed");
            }
            else
            {
                AppLog.Error("PC-8142", "startup recovery: disconnect left remnants: " + string.Join(" | ", errors));
            }
            return outcome;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8143", "startup recovery failed: " + ex.GetType().Name + ": " + ex.Message);
            return StartupRecoveryOutcome.Empty;
        }
    }

    private static StartupRecoveryOutcome BuildStartupOutcome(RecoveryInspection inspection)
    {
        if (inspection is null) return StartupRecoveryOutcome.Empty;
        bool stateConnected = inspection.StateHealth == StateFileHealth.Valid &&
                              inspection.State is not null &&
                              string.Equals(inspection.State.Status, "connected", StringComparison.OrdinalIgnoreCase);
        bool leaseActive = inspection.LeaseHealth == LeaseFileStatus.Valid;
        bool previousActive = stateConnected || leaseActive || inspection.ServiceRunning || inspection.TunnelAdapterExists;
        if (!previousActive) return StartupRecoveryOutcome.Empty;
        return new StartupRecoveryOutcome(
            true,
            inspection.State?.Region ?? "",
            inspection.State?.ServerIp ?? "",
            inspection.State?.ServerCn ?? "");
    }
}
