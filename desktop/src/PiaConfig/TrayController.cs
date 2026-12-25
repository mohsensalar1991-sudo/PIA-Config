using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using Drawing = System.Drawing;

namespace PiaConfig;

/// <summary>WPF tray icon with a quick menu, wired to the Phase 1 connect/disconnect core.</summary>
public sealed class TrayController : IDisposable
{
    private static readonly TimeSpan HealthyProbeInterval = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RetryProbeDelay = TimeSpan.FromSeconds(3);

    private readonly Dispatcher _dispatcher;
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
    private bool _monitorActive;
    private bool _reconnecting;
    private bool _probing;
    private int _consecutiveProbeFailures;
    private DateTime _nextProbeUtc = DateTime.MinValue;

    public TrayController(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _menu = new WF.ContextMenuStrip { RightToLeft = WF.RightToLeft.Yes };
        _menu.Renderer = new DarkMenuRenderer();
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
            Text = "PiaConfig",
        };
        _notifyIcon.DoubleClick += (_, _) => OpenMainWindow();
        _timer = new WF.Timer { Interval = 4000 };
        _timer.Tick += async (_, _) =>
        {
            try
            {
                await OnMonitorTickAsync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8107", "tunnel monitor tick failed: " + ex.GetType().Name);
            }
        };
        try
        {
            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
            NetworkChange.NetworkAvailabilityChanged += NetworkChange_AvailabilityChanged;
            NetworkChange.NetworkAddressChanged += NetworkChange_NetworkAddressChanged;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8106", "tunnel monitor event subscription failed: " + ex.GetType().Name);
        }
        RefreshStatus();
        _timer.Start();
    }

    private void RefreshStatus()
    {
        if (_disposed) return;
        bool wasConnected = _status.Connected;
        try
        {
            _status = new ConnectionManager().GetQuickStatus();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8002", "tray status refresh failed: " + ex.GetType().Name);
        }
        if (_status.Connected && !_monitorActive && !_busy && !_reconnecting && !wasConnected)
        {
            // Start monitoring a tunnel that was already up when the tray started (or connected via CLI).
            _monitorActive = true;
            _consecutiveProbeFailures = 0;
            _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
            AppLog.Info("PC-8110", "tunnel monitor active region=" + _status.Region);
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
        var text = _busy ? _busyText : "PiaConfig — " + TrayLogic.StatusText(_status, false);
        if (string.IsNullOrWhiteSpace(text)) text = "PiaConfig";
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
        if (!string.IsNullOrWhiteSpace(lastRegion))
        {
            var connectItem = new WF.ToolStripMenuItem(TrayLogic.ConnectMenuLabel(settings))
            {
                Enabled = !_busy && !_status.Connected,
            };
            connectItem.Click += async (_, _) => await ConnectWithUiAsync(lastRegion);
            _menu.Items.Add(connectItem);
        }
        else
        {
            var chooseItem = new WF.ToolStripMenuItem("اتصال… (انتخاب سرور از پنجره اصلی)")
            {
                Enabled = !_busy && !_status.Connected,
            };
            chooseItem.Click += (_, _) => OpenMainWindow();
            _menu.Items.Add(chooseItem);
        }

        var disconnectItem = new WF.ToolStripMenuItem("قطع اتصال")
        {
            Enabled = !_busy && TrayLogic.NeedsDisconnectPrompt(_status),
        };
        disconnectItem.Click += async (_, _) => await DisconnectWithUiAsync();
        _menu.Items.Add(disconnectItem);

        var favorites = new WF.ToolStripMenuItem("علاقه مندی ها");
        var favoriteRegions = settings.Favorites
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (favoriteRegions.Count == 0)
        {
            favorites.DropDownItems.Add(new WF.ToolStripMenuItem("بدون علاقه مندی") { Enabled = false });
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
        var openItem = new WF.ToolStripMenuItem("باز کردن پنجره اصلی");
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
            _window = new MainWindow(this);
            _window.Show();
            _window.Activate();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8003", "opening main window failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", "باز کردن پنجره ممکن نشد: " + ex.Message, true);
        }
    }

    public void ShowMainWindow()
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(ShowMainWindow));
            return;
        }
        OpenMainWindow();
    }

    public async Task<int> ConnectWithUiAsync(string region, string? preferredServerIp = null)
    {
        if (_busy || string.IsNullOrWhiteSpace(region)) return 1;
        if (CredentialStore.Load() is null)
        {
            ShowMessage("ورود لازم است",
                "هنوز وارد نشده اید. ابتدا در پنجره اصلی وارد شوید (نام کاربری و رمز یا ورود با نشست PIA).",
                false);
            return 1;
        }
        _monitorActive = false;
        _consecutiveProbeFailures = 0;
        var output = new List<string>();
        var errors = new List<string>();
        var cm = new ConnectionManager(output.Add, errors.Add);
        BeginBusy("در حال اتصال به " + region + "…");
        try
        {
            var code = await Task.Run(() => cm.ConnectAsync(region, preferredServerIp: preferredServerIp));
            if (code == 0)
            {
                _monitorActive = true;
                _consecutiveProbeFailures = 0;
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
            }
            EndBusy();
            if (code == 0)
            {
                _notifyIcon.ShowBalloonTip(4000, "PiaConfig", "اتصال برقرار شد: " + region, WF.ToolTipIcon.Info);
            }
            else
            {
                var msg = TrayLogic.BestError(output, errors, "اتصال ناموفق بود.");
                ShowMessage("اتصال ناموفق بود",
                    msg + "\n\nتونل پاک شد؛ اگر چیزی باقی مانده باشد با «قطع اتصال» پاک می شود.\nجزئیات در %ProgramData%\\PiaConfig\\logs\\pia-config.log",
                    true);
            }
            return code;
        }
        catch (Exception ex)
        {
            EndBusy();
            AppLog.Error("PC-8010", "tray connect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
            return 1;
        }
    }

    public async Task<int> DisconnectWithUiAsync()
    {
        if (_busy) return 1;
        _monitorActive = false;
        _consecutiveProbeFailures = 0;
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
                _notifyIcon.ShowBalloonTip(3000, "PiaConfig", "اتصال قطع شد.", WF.ToolTipIcon.Info);
            }
            else
            {
                var msg = TrayLogic.LastErrorOrDefault(errors, "قطع کامل انجام نشد.");
                ShowMessage("قطع اتصال ناقص بود", msg, true);
            }
            return code;
        }
        catch (Exception ex)
        {
            EndBusy();
            AppLog.Error("PC-8011", "tray disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
            return 1;
        }
    }

    private async Task ExitAsync()
    {
        if (_busy)
        {
            ShowMessage("PiaConfig", "عملیات در حال انجام است؛ چند لحظه صبر کنید.", false);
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
                _monitorActive = false;
                _consecutiveProbeFailures = 0;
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
        _monitorActive = false;
        _timer.Stop();
        _notifyIcon.Visible = false;
        Dispose();
        System.Windows.Application.Current?.Shutdown(0);
    }

    private void ScheduleMonitorCheck(string reason)
    {
        if (_disposed) return;
        try
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed || !_monitorActive) return;
                AppLog.Info("PC-8130", "tunnel monitor check requested: " + reason);
                _consecutiveProbeFailures = 0;
                _nextProbeUtc = DateTime.UtcNow.AddSeconds(2);
            }));
        }
        catch
        {
        }
    }

    private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) ScheduleMonitorCheck("resume from sleep");
    }

    private void NetworkChange_AvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        ScheduleMonitorCheck("network availability change");
    }

    private void NetworkChange_NetworkAddressChanged(object? sender, EventArgs e)
    {
        ScheduleMonitorCheck("network address change");
    }

    private async Task OnMonitorTickAsync()
    {
        RefreshStatus();
        if (_disposed || _busy || _reconnecting || !_monitorActive) return;
        if (!_status.Connected)
        {
            if (TunnelLogic.ShouldReconnectAfterLoss(_status))
            {
                await TriggerAutoReconnectAsync("tunnel service or adapter is no longer connected");
            }
            else
            {
                // A clean external disconnect (for example the CLI disconnect command) removes the state file;
                // stop monitoring instead of reconnecting behind the user's back.
                AppLog.Info("PC-8113", "tunnel monitor: tunnel was disconnected externally; stopping monitor");
                _monitorActive = false;
                _consecutiveProbeFailures = 0;
            }
            return;
        }
        if (_probing || DateTime.UtcNow < _nextProbeUtc) return;
        _probing = true;
        try
        {
            var state = StateStore.Load();
            var ip = await ConnectionManager.QueryPublicIpAsync(4000);
            if (_disposed || !_monitorActive || _busy || _reconnecting) return;
            if (TunnelLogic.IsTunnelHealthy(ip, state?.BaselinePublicIp ?? "", state?.ExitPublicIp ?? ""))
            {
                if (_consecutiveProbeFailures > 0) AppLog.Info("PC-8111", "tunnel health probe recovered");
                _consecutiveProbeFailures = 0;
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
            }
            else
            {
                _consecutiveProbeFailures++;
                AppLog.Warn("PC-8112", $"tunnel health probe failed ({_consecutiveProbeFailures}/2) public_ip={(ip ?? "null")}");
                if (_consecutiveProbeFailures >= 2)
                {
                    _consecutiveProbeFailures = 0;
                    await TriggerAutoReconnectAsync("tunnel traffic is not going through the tunnel");
                }
                else
                {
                    _nextProbeUtc = DateTime.UtcNow + RetryProbeDelay;
                }
            }
        }
        finally
        {
            _probing = false;
        }
    }

    private async Task TriggerAutoReconnectAsync(string reason)
    {
        if (_disposed || _busy || _reconnecting) return;
        _reconnecting = true;
        var prev = new ConnectionManager().GetQuickStatus();
        var settings = SettingsStore.Load();
        var region = TunnelLogic.PickReconnectRegion(prev.Region, settings.LastRegion);
        var previousServer = prev.ServerIp;
        AppLog.Warn("PC-8120", $"tunnel monitor: reconnecting reason={reason} region={region} previous_server={previousServer}");
        BeginBusy("تونل قطع شد؛ در حال اتصال مجدد…");
        try
        {
            try
            {
                _notifyIcon.ShowBalloonTip(4000, "PiaConfig", "اتصال تونل قطع شد؛ در حال اتصال مجدد به سرور دیگر…", WF.ToolTipIcon.Warning);
            }
            catch
            {
            }
            if (string.IsNullOrWhiteSpace(region))
            {
                await RestoreInternetAfterFailedReconnectAsync("منطقه ای برای اتصال مجدد ذخیره نشده است.");
                return;
            }
            var output = new List<string>();
            var errors = new List<string>();
            var cm = new ConnectionManager(output.Add, errors.Add);
            var exclude = string.IsNullOrWhiteSpace(previousServer) ? null : new[] { previousServer };
            int code = await Task.Run(() => cm.ConnectAsync(region, exclude));
            if (_disposed) return;
            if (code == 0)
            {
                _monitorActive = true;
                _consecutiveProbeFailures = 0;
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
                AppLog.Info("PC-8122", "tunnel monitor: reconnect succeeded region=" + region);
                try
                {
                    _notifyIcon.ShowBalloonTip(5000, "PiaConfig", "اتصال مجدد برقرار شد: " + region, WF.ToolTipIcon.Info);
                }
                catch
                {
                }
                return;
            }
            var detail = TrayLogic.BestError(output, errors, "اتصال مجدد ناموفق بود.");
            await RestoreInternetAfterFailedReconnectAsync(detail);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8123", "auto reconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            await RestoreInternetAfterFailedReconnectAsync(ex.Message);
        }
        finally
        {
            _reconnecting = false;
            if (_busy) EndBusy();
        }
    }

    private async Task RestoreInternetAfterFailedReconnectAsync(string failureDetail)
    {
        _monitorActive = false;
        _consecutiveProbeFailures = 0;
        bool restored = false;
        try
        {
            var cleanupOut = new List<string>();
            var cleanupErr = new List<string>();
            var cleanupCm = new ConnectionManager(cleanupOut.Add, cleanupErr.Add);
            int cleanupCode = await Task.Run(() => cleanupCm.DisconnectAsync());
            restored = cleanupCode == 0;
            AppLog.Warn("PC-8124", $"tunnel monitor: reconnect failed; internet restore cleanup exit={cleanupCode}");
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8125", "cleanup after failed reconnect threw: " + ex.GetType().Name + ": " + ex.Message);
        }
        try
        {
            if (restored)
            {
                _notifyIcon.ShowBalloonTip(6000, "PiaConfig", "اتصال مجدد ناموفق بود؛ تونل حذف و اینترنت عادی بازگردانده شد.", WF.ToolTipIcon.Warning);
                ShowMessage("اتصال مجدد ناموفق بود", failureDetail + "\n\nتونل حذف شد و اینترنت عادی بازگردانده شد.", true);
            }
            else
            {
                _notifyIcon.ShowBalloonTip(6000, "PiaConfig", "اتصال مجدد ناموفق بود و حذف کامل تونل انجام نشد؛ وضعیت را بررسی کنید.", WF.ToolTipIcon.Error);
                ShowMessage("اتصال مجدد ناموفق بود", failureDetail + "\n\nحذف کامل تونل انجام نشد؛ لطفا وضعیت را با diagnose بررسی کنید.", true);
            }
        }
        catch
        {
        }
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
        _monitorActive = false;
        try { SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged; } catch { }
        try { NetworkChange.NetworkAvailabilityChanged -= NetworkChange_AvailabilityChanged; } catch { }
        try { NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged; } catch { }
        try { _timer.Stop(); _timer.Dispose(); } catch { }
        try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        try { _currentIcon?.Dispose(); } catch { }
        _currentIcon = null;
    }

    private sealed class DarkMenuColorTable : WF.ProfessionalColorTable
    {
        private static readonly Drawing.Color Panel = Drawing.Color.FromArgb(18, 23, 34);
        private static readonly Drawing.Color Border = Drawing.Color.FromArgb(35, 43, 58);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(30, 38, 55);

        public override Drawing.Color ToolStripDropDownBackground => Panel;
        public override Drawing.Color MenuBorder => Border;
        public override Drawing.Color MenuItemBorder => Drawing.Color.FromArgb(224, 138, 46);
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override Drawing.Color ImageMarginGradientBegin => Panel;
        public override Drawing.Color ImageMarginGradientMiddle => Panel;
        public override Drawing.Color ImageMarginGradientEnd => Panel;
        public override Drawing.Color SeparatorDark => Border;
        public override Drawing.Color SeparatorLight => Border;
    }

    private sealed class DarkMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled
                ? Drawing.Color.FromArgb(233, 238, 247)
                : Drawing.Color.FromArgb(120, 132, 153);
            base.OnRenderItemText(e);
        }
    }
}
