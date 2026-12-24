namespace PiaConfig;

public static class TrayApp
{
    public static int Run()
    {
        using var mutex = new Mutex(true, "Local\\PiaConfigTrayInstance", out bool createdNew);
        if (!createdNew)
        {
            return 0;
        }
        var app = new System.Windows.Application
        {
            ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown,
        };
        TrayController? controller = null;
        app.Startup += (_, _) =>
        {
            controller = new TrayController(app.Dispatcher);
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
                    "PIA Config",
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
        app.Exit += (_, _) => controller?.Dispose();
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
}
