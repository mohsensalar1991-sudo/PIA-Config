using System.IO;
using System.Threading;

namespace PiaConfig;

public static class TrayApp
{
    private const string ShowWindowEventName = "Local\\PiaConfigShowWindow";

    public static int Run()
    {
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
            showWait = ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) =>
            {
                try { app.Dispatcher.BeginInvoke(new Action(() => controller?.ShowMainWindow())); } catch { }
            }, null, Timeout.Infinite, executeOnlyOnce: false);
            app.Dispatcher.BeginInvoke(new Action(() => controller?.ShowMainWindow()));
            _ = Task.Run(() => RunStartupRecoveryAsync());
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
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            AppLog.Error("PC-8099", "unhandled UI exception: " + e.Exception.GetType().Name + ": " + e.Exception.Message);
            try
            {
                System.Windows.MessageBox.Show(
                    "خطای غیرمنتظره: " + e.Exception.Message,
                    "PiaConfig",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning,
                    System.Windows.MessageBoxResult.OK,
                    System.Windows.MessageBoxOptions.RtlReading | System.Windows.MessageBoxOptions.RightAlign);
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
    /// Also removes leftover health-test temporary configs (they contain generated private keys).
    /// </summary>
    private static async Task RunStartupRecoveryAsync()
    {
        try
        {
            HealthTester.CleanupStaleTempFiles();
            var quick = new ConnectionManager().GetQuickStatus();
            if (quick.Connected)
            {
                // Tunnel is actually up (for example the user exited the tray leaving it connected);
                // the monitor adopts and watches it.
                return;
            }
            bool leftovers = quick.StateExists || quick.ServiceExists || quick.ServiceRunning || File.Exists(AppPaths.SessionConf);
            if (!leftovers) return;
            AppLog.Warn("PC-8140", $"startup recovery: cleaning leftover tunnel state (state={quick.StateExists} service={quick.ServiceExists} running={quick.ServiceRunning})");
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
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8143", "startup recovery failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
