using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;
using Drawing = System.Drawing;

namespace PiaConfig;

/// <summary>WPF tray icon with a quick menu, wired to the Phase 1 connect/disconnect core.</summary>
public sealed class TrayController : IDisposable
{
    private readonly WF.NotifyIcon _notifyIcon;
    private readonly WF.ContextMenuStrip _menu;
    private readonly WF.Timer _timer;
    private Drawing.Icon? _currentIcon;
    private TrayVisualState? _currentVisual;
    private MainWindow? _window;
    private QuickStatus _status = new();
    private bool _busy;
    private string _busyText = "";
    private bool _disposed;

    public TrayController(Dispatcher _)
    {
        _menu = new WF.ContextMenuStrip { RightToLeft = WF.RightToLeft.Yes };
        _menu.Opening += (_, _) =>
        {
            try
            {
                BuildMenu();
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8001", "building tray menu failed: " + ex.GetType().Name);
            }
        };
        _notifyIcon = new WF.NotifyIcon
        {
            ContextMenuStrip = _menu,
            Visible = true,
            Text = "PIA Config",
        };
        _notifyIcon.DoubleClick += (_, _) => OpenMainWindow();
        _timer = new WF.Timer { Interval = 4000 };
        _timer.Tick += (_, _) => RefreshStatus();
        RefreshStatus();
        _timer.Start();
    }

    private void RefreshStatus()
    {
        if (_disposed) return;
        try
        {
            _status = new ConnectionManager().GetQuickStatus();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8002", "tray status refresh failed: " + ex.GetType().Name);
        }
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        if (_disposed) return;
        var visual = TrayLogic.VisualState(_status, _busy);
        if (_currentVisual != visual)
        {
            var icon = TrayIconFactory.Create(visual);
            var old = _currentIcon;
            _notifyIcon.Icon = icon;
            _currentIcon = icon;
            _currentVisual = visual;
            old?.Dispose();
        }
        var text = _busy ? _busyText : "PIA Config — " + TrayLogic.StatusText(_status, false);
        if (string.IsNullOrWhiteSpace(text)) text = "PIA Config";
        if (text.Length > 63) text = text.Substring(0, 63);
        _notifyIcon.Text = text;
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        _status = new ConnectionManager().GetQuickStatus();
        UpdateVisuals();

        _menu.Items.Add(new WF.ToolStripMenuItem("وضعیت: " + TrayLogic.StatusText(_status, _busy)) { Enabled = false });
        _menu.Items.Add(new WF.ToolStripSeparator());

        var settings = SettingsStore.Load();
        var lastRegion = settings.LastRegion;
        var connectItem = new WF.ToolStripMenuItem(TrayLogic.ConnectMenuLabel(settings))
        {
            Enabled = !_busy && !_status.Connected && !string.IsNullOrWhiteSpace(lastRegion),
        };
        connectItem.Click += async (_, _) => await ConnectWithUiAsync(lastRegion);
        _menu.Items.Add(connectItem);

        var disconnectItem = new WF.ToolStripMenuItem("قطع اتصال")
        {
            Enabled = !_busy && TrayLogic.NeedsDisconnectPrompt(_status),
        };
        disconnectItem.Click += async (_, _) => await DisconnectWithUiAsync();
        _menu.Items.Add(disconnectItem);

        var favorites = new WF.ToolStripMenuItem("علاقه‌مندی‌ها");
        var favoriteRegions = settings.Favorites
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (favoriteRegions.Count == 0)
        {
            favorites.DropDownItems.Add(new WF.ToolStripMenuItem("بدون علاقه‌مندی") { Enabled = false });
        }
        else
        {
            foreach (var region in favoriteRegions)
            {
                var item = new WF.ToolStripMenuItem(region) { Enabled = !_busy };
                var captured = region;
                item.Click += async (_, _) => await ConnectWithUiAsync(captured);
                favorites.DropDownItems.Add(item);
            }
        }
        _menu.Items.Add(favorites);

        _menu.Items.Add(new WF.ToolStripSeparator());
        var openItem = new WF.ToolStripMenuItem("باز کردن پنجرهٔ اصلی");
        openItem.Click += (_, _) => OpenMainWindow();
        _menu.Items.Add(openItem);

        var exitItem = new WF.ToolStripMenuItem("خروج");
        exitItem.Click += async (_, _) => await ExitAsync();
        _menu.Items.Add(exitItem);
    }

    private void OpenMainWindow()
    {
        try
        {
            if (_window is not null && _window.IsLoaded)
            {
                _window.Activate();
                return;
            }
            _window = new MainWindow();
            _window.Show();
            _window.Activate();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8003", "opening main window failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", "باز کردن پنجره ممکن نشد: " + ex.Message, true);
        }
    }

    private async Task ConnectWithUiAsync(string region)
    {
        if (_busy || string.IsNullOrWhiteSpace(region)) return;
        if (CredentialStore.Load() is null)
        {
            ShowMessage("ورود لازم است",
                "هنوز وارد نشده‌اید. ابتدا با دستور «PiaConfig.exe login» در خط فرمان وارد شوید (پنجرهٔ ورود در گام بعدی اضافه می‌شود).",
                false);
            return;
        }
        var output = new List<string>();
        var errors = new List<string>();
        var cm = new ConnectionManager(output.Add, errors.Add);
        BeginBusy("در حال اتصال به " + region + "…");
        try
        {
            var code = await Task.Run(() => cm.ConnectAsync(region));
            EndBusy();
            if (code == 0)
            {
                _notifyIcon.ShowBalloonTip(4000, "PIA Config", "اتصال برقرار شد: " + region, WF.ToolTipIcon.Info);
            }
            else
            {
                var msg = TrayLogic.LastErrorOrDefault(errors, "اتصال ناموفق بود.");
                ShowMessage("اتصال ناموفق بود",
                    msg + "\nتونل آزمایشی پاک شد؛ اگر چیزی باقی مانده باشد با «قطع اتصال» پاک می‌شود.",
                    true);
            }
        }
        catch (Exception ex)
        {
            EndBusy();
            AppLog.Error("PC-8010", "tray connect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
        }
    }

    private async Task DisconnectWithUiAsync()
    {
        if (_busy) return;
        var output = new List<string>();
        var errors = new List<string>();
        var cm = new ConnectionManager(output.Add, errors.Add);
        BeginBusy("در حال قطع اتصال…");
        try
        {
            var code = await Task.Run(() => cm.DisconnectAsync());
            EndBusy();
            if (code == 0)
            {
                _notifyIcon.ShowBalloonTip(3000, "PIA Config", "اتصال قطع شد.", WF.ToolTipIcon.Info);
            }
            else
            {
                var msg = TrayLogic.LastErrorOrDefault(errors, "قطع کامل انجام نشد.");
                ShowMessage("قطع اتصال ناقص بود", msg, true);
            }
        }
        catch (Exception ex)
        {
            EndBusy();
            AppLog.Error("PC-8011", "tray disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
        }
    }

    private async Task ExitAsync()
    {
        if (_busy)
        {
            ShowMessage("PIA Config", "عملیات در حال انجام است؛ چند لحظه صبر کنید.", false);
            return;
        }
        RefreshStatus();
        if (TrayLogic.NeedsDisconnectPrompt(_status))
        {
            var answer = System.Windows.MessageBox.Show(
                "تونل هم قطع شود؟",
                "خروج",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question,
                MessageBoxResult.Yes,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            if (answer == MessageBoxResult.Cancel || answer == MessageBoxResult.None) return;
            if (answer == MessageBoxResult.Yes)
            {
                var output = new List<string>();
                var errors = new List<string>();
                var cm = new ConnectionManager(output.Add, errors.Add);
                BeginBusy("در حال قطع اتصال…");
                int code;
                try
                {
                    code = await Task.Run(() => cm.DisconnectAsync());
                }
                finally
                {
                    EndBusy();
                }
                if (code != 0)
                {
                    var msg = TrayLogic.LastErrorOrDefault(errors, "قطع کامل انجام نشد.");
                    ShowMessage("قطع اتصال ناقص بود", msg + "\nبرنامه بسته نشد تا بتوانید دوباره تلاش کنید.", true);
                    RefreshStatus();
                    return;
                }
            }
        }
        Shutdown();
    }

    private void BeginBusy(string text)
    {
        _busy = true;
        _busyText = text;
        UpdateVisuals();
    }

    private void EndBusy()
    {
        _busy = false;
        _busyText = "";
        RefreshStatus();
    }

    private void Shutdown()
    {
        if (_disposed) return;
        _timer.Stop();
        _notifyIcon.Visible = false;
        Dispose();
        System.Windows.Application.Current?.Shutdown(0);
    }

    private static void ShowMessage(string title, string text, bool isError)
    {
        System.Windows.MessageBox.Show(
            text,
            title,
            MessageBoxButton.OK,
            isError ? MessageBoxImage.Warning : MessageBoxImage.Information,
            MessageBoxResult.OK,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer.Stop(); _timer.Dispose(); } catch { }
        try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        try { _currentIcon?.Dispose(); } catch { }
        _currentIcon = null;
    }
}
