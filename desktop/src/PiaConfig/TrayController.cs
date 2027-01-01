using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using Drawing = System.Drawing;

namespace PiaConfig;

public sealed record TrayUiSnapshot(
    QuickStatus Status,
    bool StatusError,
    bool Busy,
    bool BusyConnecting,
    bool Reconnecting,
    bool CleanupRetryPending,
    int LastConnectCode,
    string LastConnectError,
    string ConnectingTargetName,
    bool UserDisconnected,
    string ConnectingTargetRegion = "",
    string ConnectingTargetIp = "",
    DateTimeOffset? SnoozeUntilUtc = null);

/// <summary>WPF tray icon with a quick menu, wired to the Phase 1 connect/disconnect core.</summary>
public sealed partial class TrayController : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static readonly TimeSpan HealthyProbeInterval = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RetryProbeDelay = TimeSpan.FromSeconds(5);

    private readonly Dispatcher _dispatcher;
    private readonly WF.NotifyIcon _notifyIcon;
    private readonly WF.ContextMenuStrip _menu;
    private readonly List<Drawing.Bitmap> _trayMenuImages = new();
    private readonly WF.Timer _timer;
    private readonly WF.Timer _blinkTimer;
    private Drawing.Font? _trayFont;
    private Drawing.Font? _trayFontBold;
    private Drawing.Icon? _currentIcon;
    private TrayVisualState? _currentVisual;
    private bool _currentIconAlternate;
    private bool _blinkOn = true;
    private bool _busyConnecting;
    private bool _userDisconnected;
    private Window? _window;
    private string _lastConnectError = "";
    private string _busyTargetName = "";
    private string _busyTargetRegion = "";
    private string _busyTargetIp = "";
    private QuickStatus _status = new();
    private bool _statusError;
    private bool _busy;
    private string _busyText = "";
    private TaskCompletionSource<bool>? _busyCompletion;
    private CancellationTokenSource? _connectCts;
    private int _lastConnectCode = 1;
    private bool _exiting;
    private bool _shutDown;
    private bool _disposed;
    private bool _monitorActive;
    private bool _reconnecting;
    private bool _cleanupRetryPending;
    private int _cleanupRetryAttempt;
    private DateTime _nextCleanupRetryUtc = DateTime.MinValue;
    private bool _probing;
    private readonly MonitorProbeTracker _probeTracker = new();
    private DateTime _nextProbeUtc = DateTime.MinValue;
    private DateTime _nextTaskEnsureUtc = DateTime.MinValue;
    private DateTime _nextUsageSampleUtc = DateTime.MinValue;
    private bool _usageSampleBusy;
    private LeaseHeartbeat? _leaseHeartbeat;

    public TrayController(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _trayFont = null;
        _trayFontBold = null;
        _menu = new WF.ContextMenuStrip { RightToLeft = WF.RightToLeft.Yes, ShowImageMargin = false };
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
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Left) HandleTrayClick();
        };
        _timer = new WF.Timer { Interval = 4000 };
        _timer.Tick += async (_, _) =>
        {
            try
            {
                await OnMonitorTickAsync();
                await SampleUsageAsync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8107", "tunnel monitor tick failed: " + ex.GetType().Name);
            }
        };
        _blinkTimer = new WF.Timer { Interval = 450 };
        _blinkTimer.Tick += (_, _) =>
        {
            if (_disposed || _currentVisual != TrayVisualState.Connecting)
            {
                _blinkTimer.Stop();
                return;
            }
            _blinkOn = !_blinkOn;
            UpdateVisuals();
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
        LoadAutomationStateFromDisk();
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
            _statusError = false;
        }
        catch (Exception ex)
        {
            _statusError = true;
            AppLog.Warn("PC-8002", "tray status refresh failed: " + ex.GetType().Name);
        }
        ApplyRefreshedStatus(wasConnected);
    }

    private async Task RefreshStatusAsync()
    {
        if (_disposed) return;
        bool wasConnected = _status.Connected;
        QuickStatus? status = null;
        bool failed = false;
        try
        {
            status = await Task.Run(() => new ConnectionManager().GetQuickStatus());
        }
        catch (Exception ex)
        {
            failed = true;
            AppLog.Warn("PC-8002", "tray status refresh failed: " + ex.GetType().Name);
        }
        if (_dispatcher.CheckAccess())
        {
            if (_disposed) return;
            if (status is not null) _status = status;
            _statusError = failed;
            ApplyRefreshedStatus(wasConnected);
        }
        else
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                if (status is not null) _status = status;
                _statusError = failed;
                ApplyRefreshedStatus(wasConnected);
            }));
        }
    }

    private void ApplyRefreshedStatus(bool wasConnected)
    {
        if (_status.Connected && !_monitorActive && !_busy && !_reconnecting && !wasConnected && !_exiting)
        {
            // Start monitoring a tunnel that was already up when the tray started (or connected via CLI).
            _monitorActive = true;
            ResetProbeFailureState();
            _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
            EnsureLeaseHeartbeat("startup-adopt");
            if (_monitorActive) AppLog.Info("PC-8110", "tunnel monitor active region=" + _status.Region);
        }
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        if (_disposed) return;
        var visual = TrayLogic.VisualState(_status, _busy, _busyConnecting, _userDisconnected, _statusError);
        if (visual == TrayVisualState.Connecting)
        {
            if (_currentVisual != visual) _blinkOn = true;
            if (!_blinkTimer.Enabled) _blinkTimer.Start();
        }
        else
        {
            if (_blinkTimer.Enabled) _blinkTimer.Stop();
            _blinkOn = true;
        }
        bool alternate = visual == TrayVisualState.Connecting && !_blinkOn;
        if (_currentVisual != visual || _currentIconAlternate != alternate)
        {
            var icon = TrayIconFactory.Create(visual, alternate);
            var old = _currentIcon;
            _notifyIcon.Icon = icon;
            _currentIcon = icon;
            _currentVisual = visual;
            _currentIconAlternate = alternate;
            old?.Dispose();
        }
        string text;
        if (_busy) text = _busyText;
        else if (_status.Connected) text = TrayLogic.TrayTooltip(_status, StatusDisplayName(_status), DateTimeOffset.UtcNow);
        else if (AutomationLogic.IsSnoozeActive(_snoozeUntilUtc, DateTimeOffset.UtcNow))
            text = TrayLogic.SnoozeTooltip(_snoozeUntilUtc!.Value, DateTimeOffset.UtcNow);
        else text = "PiaConfig";
        if (string.IsNullOrWhiteSpace(text)) text = "PiaConfig";
        if (text.Length > TrayLogic.TrayTextMaxLength) text = text.Substring(0, TrayLogic.TrayTextMaxLength);
        _notifyIcon.Text = text;
    }

    private static string StatusDisplayName(QuickStatus status)
    {
        var resolved = ServerNaming.ResolveDisplayName(status.Region ?? "", status.ServerIp ?? "", status.ServerCn ?? "");
        if (resolved.Length > 0) return resolved;
        var country = ServerNaming.ResolveCountryName(status.Region ?? "");
        return country.Length > 0 ? country : MainLogic.CleanRegionName(status.Region ?? "");
    }

    private void EnsureTrayFonts()
    {
        if (_trayFont is null)
        {
            _trayFont = CreateTrayFont(Drawing.FontStyle.Regular);
            _trayFontBold = CreateTrayFont(Drawing.FontStyle.Bold);
            _menu.Font = _trayFont;
        }
    }

    private void BuildMenu()
    {
        EnsureTrayFonts();
        _menu.Items.Clear();
        foreach (var image in _trayMenuImages)
        {
            try { image.Dispose(); } catch { }
        }
        _trayMenuImages.Clear();
        _menu.ShowImageMargin = false;
        _status = new ConnectionManager().GetQuickStatus();
        UpdateVisuals();
        var settings = SettingsStore.Load();
        var palette = TrayMenuPalette.FromTheme(UiTheme.ResolveThemeMode(settings.ThemeMode));
        _menu.Renderer = new TrayMenuRenderer(palette);
        _menu.BackColor = ToDrawingColor(palette.Window);
        _menu.ForeColor = ToDrawingColor(palette.Text);
        var entries = TrayMenuBuilder.Build(_status, _busy, _busyConnecting && _connectCts is not null, settings,
            snoozeUntilUtc: _snoozeUntilUtc);
        foreach (var entry in entries)
        {
            switch (entry.Kind)
            {
                case TrayMenuEntryKind.Separator:
                    _menu.Items.Add(new WF.ToolStripSeparator());
                    break;
                case TrayMenuEntryKind.Label:
                {
                    var label = MenuItem(entry.Text, false, entry.Tag);
                    label.Font = _trayFont!;
                    _menu.Items.Add(label);
                    break;
                }
                case TrayMenuEntryKind.Favorite:
                {
                    var item = MenuItem(entry.Text, entry.Enabled);
                    var flag = TryLoadTrayFlag(entry.CountryCode);
                    if (flag is not null)
                    {
                        item.Image = flag;
                        item.ImageScaling = WF.ToolStripItemImageScaling.None;
                        item.ImageAlign = Drawing.ContentAlignment.MiddleCenter;
                        item.DisplayStyle = WF.ToolStripItemDisplayStyle.ImageAndText;
                        _menu.ShowImageMargin = true;
                        _menu.ImageScalingSize = new Drawing.Size(24, 16);
                    }
                    string region = entry.FavoriteRegion;
                    string cn = entry.FavoriteCn;
                    string ip = entry.FavoriteIp;
                    item.Click += async (_, _) => await ConnectFavoriteAsync(region, cn, ip);
                    _menu.Items.Add(item);
                    break;
                }
                default:
                {
                    var item = MenuItem(entry.Text, entry.Enabled, entry.Tag);
                    switch (entry.Action)
                    {
                        case TrayMenuAction.Connect:
                        {
                            string lastRegion = (settings.LastRegion ?? "").Trim();
                            if (lastRegion.Length > 0)
                            {
                                string region = lastRegion;
                                string? preferredIp = TrayLogic.PreferredServerIp(settings, region);
                                item.Click += async (_, _) => await ConnectWithUiAsync(region, preferredIp);
                            }
                            else
                            {
                                item.Click += (_, _) => OpenChooseServer();
                            }
                            break;
                        }
                        case TrayMenuAction.Disconnect:
                            item.Click += async (_, _) => await DisconnectWithUiAsync();
                            break;
                        case TrayMenuAction.ResumeSnooze:
                            item.Click += async (_, _) => await ResumeSnoozeAsync();
                            break;
                        case TrayMenuAction.ChangeServer:
                            item.Click += (_, _) => OpenChooseServer();
                            break;
                        case TrayMenuAction.Exit:
                            item.Click += async (_, _) => await ExitAsync();
                            break;
                    }
                    _menu.Items.Add(item);
                    break;
                }
            }
        }
    }

    private WF.ToolStripMenuItem MenuItem(string text, bool enabled = true, string tag = "")
    {
        return new WF.ToolStripMenuItem(text) { Enabled = enabled, Font = _trayFont!, Tag = tag };
    }

    private Drawing.Bitmap? TryLoadTrayFlag(string countryCode)
    {
        try
        {
            string code = FlagIconProvider.CodeFor(countryCode);
            var uri = new Uri("pack://application:,,,/PiaConfig;component/Flags/" + code + ".png", UriKind.Absolute);
            var stream = System.Windows.Application.GetResourceStream(uri)?.Stream;
            if (stream is null) return null;
            using (stream)
            using (var source = Drawing.Image.FromStream(stream))
            {
                var bitmap = new Drawing.Bitmap(24, 16);
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.Clear(Drawing.Color.Transparent);
                    double scale = Math.Min(24.0 / source.Width, 16.0 / source.Height);
                    int w = Math.Max(1, (int)Math.Round(source.Width * scale));
                    int h = Math.Max(1, (int)Math.Round(source.Height * scale));
                    graphics.DrawImage(source, (24 - w) / 2, (16 - h) / 2, w, h);
                }
                _trayMenuImages.Add(bitmap);
                return bitmap;
            }
        }
        catch
        {
            return null;
        }
    }

    private static Drawing.Color ToDrawingColor(System.Windows.Media.Color color)
    {
        return Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    private void HandleTrayClick()
    {
        try
        {
            var settings = SettingsStore.Load();
            if (TrayLogic.IsToggleClickAction(settings.TrayClickAction))
            {
                _ = ToggleConnectionFromTrayAsync();
                return;
            }
            ToggleMainWindow();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8003", "tray click failed: " + ex.GetType().Name);
        }
    }

    private async Task ToggleConnectionFromTrayAsync()
    {
        try
        {
            var settings = SettingsStore.Load();
            if (_busy && _busyConnecting && _connectCts is not null)
            {
                await CancelConnectingAsync();
                return;
            }
            if (_busy) return;
            RefreshStatus();
            if (_status.Connected || TrayLogic.NeedsDisconnectPrompt(_status))
            {
                await DisconnectWithUiAsync();
                return;
            }
            if (!string.IsNullOrWhiteSpace(settings.LastRegion))
            {
                string region = settings.LastRegion.Trim();
                await ConnectWithUiAsync(region, TrayLogic.PreferredServerIp(settings, region));
                return;
            }
            if (_dispatcher.CheckAccess()) OpenChooseServer();
            else _dispatcher.BeginInvoke(new Action(OpenChooseServer));
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8008", "tray click connection toggle failed: " + ex.GetType().Name);
        }
    }

    private void ToggleMainWindow()
    {
        try
        {
            if (_window is not null && _window.IsLoaded && _window.IsVisible && _window.WindowState != WindowState.Minimized)
            {
                _window.WindowState = WindowState.Minimized;
                return;
            }
            OpenMainWindow();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8003", "toggling main window failed: " + ex.GetType().Name);
        }
    }

    private void OpenMainWindow(bool showLog = false, bool showLogin = false)
    {
        try
        {
            if (_window is not null && _window.IsLoaded)
            {
                ShowWindowCore(showLog, showLogin);
                return;
            }
            _window = null;
            CreateAndShowWindow(showLog, showLogin);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8003", "opening main window failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", "باز کردن پنجره ممکن نشد: " + ex.Message, true);
        }
    }

    private void OpenChooseServer()
    {
        OpenMainWindow();
        if (_window is MiniHomeWindow window)
        {
            window.ShowServersPanel();
        }
    }

    private void ShowWindowCore(bool showLog, bool showLogin)
    {
        var window = _window;
        if (window is null) return;
        if (showLog && window is MiniHomeWindow withLog)
        {
            withLog.ShowEventsPage();
        }
        if (showLogin && window is MiniHomeWindow withLogin)
        {
            withLogin.ShowAccountPage();
        }
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
    }

    private void CreateAndShowWindow(bool showLog, bool showLogin)
    {
        var created = new MiniHomeWindow(this);
        StartupTiming.Mark("windowCtor");
        _window = created;
        created.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, created)) _window = null;
        };
        created.Show();
        StartupTiming.Mark("windowShow");
        if (showLog) created.ShowEventsPage();
        if (showLogin) created.ShowAccountPage();
        created.Activate();
        var handle = new WindowInteropHelper(created).Handle;
        if (handle != IntPtr.Zero) SetForegroundWindow(handle);
        StartupTiming.Mark("windowActivate");
    }

    public TrayUiSnapshot GetUiSnapshot()
    {
        return new TrayUiSnapshot(
            _status ?? new QuickStatus(),
            _statusError,
            _busy,
            _busyConnecting,
            _reconnecting,
            _cleanupRetryPending,
            _lastConnectCode,
            _lastConnectError,
            _busyTargetName,
            _userDisconnected,
            _busyTargetRegion,
            _busyTargetIp,
            _snoozeUntilUtc);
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

    public async Task<int> ConnectWithUiAsync(string region, string? preferredServerIp = null, bool silent = false, bool automated = false)
    {
        if (_busy || string.IsNullOrWhiteSpace(region)) return 1;
        if (!automated)
        {
            CancelPendingLaunchAutomation();
            ClearSnoozeState("manual-connect");
        }
        if (CredentialStore.Load() is null)
        {
            if (!silent)
            {
                ShowMessage("ورود لازم است",
                    "هنوز وارد نشده اید. ابتدا در پنجره اصلی وارد شوید (نام کاربری و رمز یا ورود با نشست PIA).",
                    false);
            }
            return 1;
        }
        _monitorActive = false;
        _cleanupRetryPending = false;
        _cleanupRetryAttempt = 0;
        _lastConnectCode = 0;
        _lastConnectError = "";
        ResetProbeFailureState();
        StopLeaseHeartbeat();
        var output = new List<string>();
        var errors = new List<string>();
        var cm = new ConnectionManager(output.Add, errors.Add);
        var targetName = ServerNaming.ResolveDisplayName(region, preferredServerIp ?? "", "");
        if (targetName.Length == 0) targetName = ServerNaming.ResolveCountryName(region);
        _busyTargetName = targetName;
        _busyTargetRegion = region ?? "";
        _busyTargetIp = preferredServerIp ?? "";
        BeginBusy("در حال اتصال به " + targetName + "…", connecting: true);
        var cts = new CancellationTokenSource();
        _connectCts = cts;
        try
        {
            var code = await Task.Run(() => cm.ConnectAsync(region, preferredServerIp: preferredServerIp, cancelToken: cts.Token));
            _lastConnectCode = code;
            if (code == 0)
            {
                _userDisconnected = false;
                _cleanupRetryPending = false;
                _cleanupRetryAttempt = 0;
                _lastConnectError = "";
                _monitorActive = true;
                ResetProbeFailureState();
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
                EnsureLeaseHeartbeat("connected");
            }
            else if (code == 2)
            {
                _lastConnectError = "";
            }
            else
            {
                _lastConnectError = UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
            }
            EndBusy();
            if (code == 0)
            {
                ClearSnoozeState("connected");
                if (!silent)
                {
                    var display = StatusDisplayName(_status);
                    if (display.Length == 0) display = ServerNaming.ResolveCountryName(region);
                    ShowToast("اتصال برقرار شد", display, ToastTone.Success, 4000);
                }
            }
            else if (code == 2)
            {
                if (!silent) ShowToast("اطلاع", "اتصال لغو شد.", ToastTone.Info, 3000);
            }
            else
            {
                if (!silent)
                {
                    var msg = _lastConnectError.Length > 0
                        ? _lastConnectError
                        : UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
                    ShowMessage("اتصال ناموفق بود",
                        msg + "\n\nاگر چیزی از اتصال باقی مانده باشد با «قطع اتصال» پاک می شود.\nجزییات در پنجره برنامه، بخش رویدادها ثبت شد.",
                        true);
                }
            }
            return code;
        }
        catch (OperationCanceledException)
        {
            _lastConnectCode = 2;
            _lastConnectError = "";
            EndBusy();
            if (!silent) ShowToast("اطلاع", "اتصال لغو شد.", ToastTone.Info, 3000);
            return 2;
        }
        catch (Exception ex)
        {
            _lastConnectCode = 1;
            _lastConnectError = ex.Message;
            EndBusy();
            AppLog.Error("PC-8010", "tray connect failed: " + ex.GetType().Name + ": " + ex.Message);
            if (!silent) ShowMessage("خطا", ex.Message, true);
            return 1;
        }
        finally
        {
            if (ReferenceEquals(_connectCts, cts)) _connectCts = null;
            try { cts.Dispose(); } catch { }
        }
    }

    public async Task<int> CancelConnectingAsync()
    {
        var cts = _connectCts;
        var done = _busyCompletion?.Task;
        if (cts is null || !_busy || !_busyConnecting) return _lastConnectCode;
        try { cts.Cancel(); } catch { }
        if (done is not null)
        {
            try { await done; } catch { }
        }
        return _lastConnectCode;
    }

    public async Task<int> DisconnectWithUiAsync(bool showCompletionToast = true, bool automatedSnooze = false)
    {
        if (_busy)
        {
            if (_busyConnecting && _connectCts is not null) return await CancelConnectingAsync();
            return 1;
        }
        if (!automatedSnooze)
        {
            CancelPendingLaunchAutomation();
            ClearSnoozeState("manual-disconnect");
        }
        _monitorActive = false;
        _cleanupRetryPending = false;
        _cleanupRetryAttempt = 0;
        _lastConnectCode = 0;
        _lastConnectError = "";
        ResetProbeFailureState();
        StopLeaseHeartbeat();
        var output = new List<string>();
        var errors = new List<string>();
        var cm = new ConnectionManager(output.Add, errors.Add);
        BeginBusy("در حال قطع اتصال…");
        try
        {
            var code = await Task.Run(() => cm.DisconnectAsync());
            if (code == 0)
            {
                _userDisconnected = true;
                _cleanupRetryPending = false;
                _cleanupRetryAttempt = 0;
                _lastConnectCode = 0;
                _lastConnectError = "";
            }
            else
            {
                _lastConnectCode = 1;
                _lastConnectError = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
            }
            EndBusy();
            if (code != 0)
            {
                var still = new ConnectionManager().GetQuickStatus();
                if (still.Connected)
                {
                    _monitorActive = true;
                    ResetProbeFailureState();
                    EnsureLeaseHeartbeat("startup-adopt");
                }
                var msg = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
                ShowMessage("قطع اتصال ناقص بود", msg, true);
            }
            else
            {
                if (showCompletionToast)
                {
                    ShowToast("اتصال قطع شد", "تنظیمات اینترنت به حالت عادی برگشت.", ToastTone.Info, 3500);
                }
            }
            return code;
        }
        catch (Exception ex)
        {
            _lastConnectCode = 1;
            _lastConnectError = ex.Message;
            EndBusy();
            AppLog.Error("PC-8011", "tray disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
            return 1;
        }
    }

    private async Task ExitAsync()
    {
        if (_exiting) return;
        _exiting = true;
        CancelPendingLaunchAutomation();
        bool restore = false;
        bool wasMonitor = _monitorActive;
        try
        {
            _timer.Stop();
            _monitorActive = false;
            ResetProbeFailureState();
            var pending = _busy ? _busyCompletion?.Task : null;
            if (pending is not null) await pending;
            if (_disposed) return;
            RefreshStatus();
            if (TrayLogic.NeedsDisconnectPrompt(_status))
            {
                var settings = SettingsStore.Load();
                bool? answer = TrayLogic.RememberedExitDisconnect(settings.ExitChoice);
                if (!answer.HasValue)
                {
                    bool remember = false;
                    answer = AppDialog.ConfirmThree(
                        null,
                        "خروج از PiaConfig",
                        "آیا هنگام خروج، اتصال امن هم قطع شود؟",
                        "بله: قطع اتصال و خروج",
                        "خیر: خروج بدون قطع اتصال",
                        "انصراف",
                        defaultYes: true,
                        TrayLogic.RememberExitText,
                        out remember);
                    if (!answer.HasValue)
                    {
                        restore = true;
                        return;
                    }
                    if (remember)
                    {
                        settings.ExitChoice = TrayLogic.ExitChoiceSetting(answer.Value, remember: true);
                        SettingsStore.Save(settings);
                    }
                }
                if (answer.Value)
                {
                    StopLeaseHeartbeat();
                    var output = new List<string>();
                    var errors = new List<string>();
                    var cm = new ConnectionManager(output.Add, errors.Add);
                    BeginBusy("در حال قطع اتصال و خروج…");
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
                        var msg = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
                        ShowMessage("قطع اتصال ناقص بود", msg + "\nبرنامه بسته نشد تا بتوانید دوباره تلاش کنید.", true);
                        restore = true;
                        return;
                    }
                }
                else
                {
                    // Intentional exit keeping the tunnel: persist DetachedIntentional before stopping
                    // the heartbeat and exiting, so the watchdog never treats it as a crash. If the
                    // operation mutex cannot be acquired, leave the lease untouched (A18).
                    StopLeaseHeartbeat();
                    var (marked, mutexAcquired, markError) = await Task.Run(() =>
                    {
                        bool m = TryMarkDetachedIntentional("user-exit", 10000, out bool acquired, out var err);
                        return (m, acquired, err);
                    });
                    if (marked)
                    {
                        AppLog.Info("PC-8236", "intentional exit: tunnel kept and lease marked DetachedIntentional reason=user-exit");
                    }
                    else
                    {
                        AppLog.Warn("PC-8235", "intentional exit: could not persist DetachedIntentional lease; tunnel was preserved" +
                                               (mutexAcquired ? ": " + (markError ?? "unknown error") : " (operation mutex not acquired; lease unchanged)"));
                    }
                }
            }
            ShutdownCore();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8030", "exit failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خروج از برنامه", "خروج کامل انجام نشد: " + ex.Message, true);
            restore = true;
        }
        finally
        {
            if (restore && !_disposed)
            {
                _exiting = false;
                _monitorActive = wasMonitor;
                _timer.Start();
                RefreshStatus();
                if (_status.Connected && _leaseHeartbeat is null)
                {
                    _monitorActive = true;
                    EnsureLeaseHeartbeat("startup-adopt");
                }
            }
        }
    }

    /// <summary>
    /// Marks the lease DetachedIntentional only after acquiring the operation mutex. If the mutex
    /// is not acquired, the lease file is left completely unchanged (A18).
    /// </summary>
    public static bool TryMarkDetachedIntentional(
        string reason, int operationMutexTimeoutMs, out bool operationMutexAcquired, out string? error,
        string? leasePath = null, PiaState? state = null)
    {
        operationMutexAcquired = false;
        error = null;
        using var operation = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, Math.Max(0, operationMutexTimeoutMs), out bool timedOut, out var mutexError);
        if (operation is null)
        {
            error = !string.IsNullOrEmpty(mutexError)
                ? mutexError
                : (timedOut ? "operation mutex timeout after " + Math.Max(0, operationMutexTimeoutMs) + " ms" : "operation mutex unavailable");
            return false;
        }
        operationMutexAcquired = true;
        return LeaseStore.MarkDetachedIntentional(reason, state ?? StateStore.Load(), out error, 3000, leasePath);
    }

    private void ResetProbeFailureState()
    {
        _probeTracker.Reset();
    }

    private void BeginBusy(string text, bool connecting = false)
    {
        _busy = true;
        _busyConnecting = connecting;
        _busyText = text;
        _busyCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        UpdateVisuals();
    }

    private void EndBusy()
    {
        _busy = false;
        _busyConnecting = false;
        _busyText = "";
        _busyTargetName = "";
        _busyTargetRegion = "";
        _busyTargetIp = "";
        var completion = _busyCompletion;
        _busyCompletion = null;
        RefreshStatus();
        completion?.TrySetResult(true);
    }

    private void ShowToast(string message, ToastTone tone, int durationMs = 4000)
    {
        ShowToast("PiaConfig", message, tone, durationMs);
    }

    private void ShowToast(string title, string message, ToastTone tone, int durationMs = 4000)
    {
        try
        {
            AppToast.Show(title, message, tone, durationMs);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8031", "tray toast failed: " + ex.GetType().Name);
        }
    }

    private async Task ConnectFavoriteAsync(string region, string cn, string ip = "")
    {
        string? preferredIp = !string.IsNullOrWhiteSpace(ip) ? ip.Trim() : null;
        if (preferredIp is null && !string.IsNullOrWhiteSpace(cn))
        {
            preferredIp = ResolveFavoriteServerIp(region, cn, ServerListCache.TryRead());
        }
        await ConnectWithUiAsync(region, preferredIp);
    }

    private static string? ResolveFavoriteServerIp(string regionId, string cn, (string Raw, DateTimeOffset? FetchedAtUtc)? cached)
    {
        if (cached is null || string.IsNullOrWhiteSpace(cn)) return null;
        try
        {
            var regions = PiaApi.ParseServerList(cached.Value.Raw);
            var region = regions.FirstOrDefault(r => string.Equals(r.Id, regionId, StringComparison.OrdinalIgnoreCase));
            var server = region?.AwgServers.FirstOrDefault(s => string.Equals(s.Cn, cn, StringComparison.OrdinalIgnoreCase));
            return server?.Ip;
        }
        catch
        {
            return null;
        }
    }

    private void ShutdownCore()
    {
        if (_shutDown) return;
        _shutDown = true;
        _monitorActive = false;
        ResetProbeFailureState();
        try { TemporaryRouteManager.CleanupStaleRoutes(); } catch { }
        try { _timer.Stop(); } catch { }
        try
        {
            if (_window is MiniHomeWindow mini) mini.CloseForShutdown();
            _window?.Close();
        }
        catch { }
        try { _notifyIcon.Visible = false; } catch { }
        Dispose();
        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                try { app.Shutdown(0); } catch { }
                Environment.Exit(0);
            }));
        }
        else
        {
            Environment.Exit(0);
        }
    }

    private void ScheduleMonitorCheck(string reason)
    {
        if (_disposed || _exiting) return;
        try
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed || _exiting || !_monitorActive) return;
                AppLog.Info("PC-8130", "tunnel monitor check requested: " + reason);
                ResetProbeFailureState();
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

    private async Task SampleUsageAsync()
    {
        if (_disposed || _exiting || _busy || _usageSampleBusy) return;
        var status = _status;
        if (status is null || !status.Connected) return;
        var now = DateTime.UtcNow;
        if (now < _nextUsageSampleUtc) return;
        _usageSampleBusy = true;
        try
        {
            _nextUsageSampleUtc = now.AddSeconds(10);
            var stats = await TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, 800);
            if (_disposed || _exiting || !stats.Available) return;
            UsageStatsTracker.Default.RecordSample(stats, status.StartedAtUtc, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8116", "usage sample failed: " + ex.GetType().Name);
        }
        finally
        {
            _usageSampleBusy = false;
        }
    }

    private async Task OnMonitorTickAsync()
    {
        if (_exiting) return;
        await RefreshStatusAsync();
        if (_disposed || _exiting) return;
        await OnAutomationTickAsync();
        if (_disposed || _exiting || _busy || _reconnecting) return;
        if (_cleanupRetryPending)
        {
            await RetryFailedReconnectCleanupAsync();
            return;
        }
        if (!_monitorActive) return;
        TryReclaimLeaseOwnership();
        if (!_monitorActive) return;
        _leaseHeartbeat?.TouchMonitor();
        EnsureWatchdogTaskPeriodically();
        if (!_status.Connected)
        {
            if (TunnelLogic.ShouldReconnectAfterLoss(_status))
            {
                var transientStatus = _status;
                QuickStatus? verifiedStatus = null;
                bool mutexTimedOut = false;
                using (var operation = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 1500, out mutexTimedOut, out var mutexError))
                {
                    if (operation is not null)
                    {
                        try
                        {
                            verifiedStatus = new ConnectionManager().GetQuickStatus();
                        }
                        catch (Exception ex)
                        {
                            AppLog.Warn("PC-8115", "tunnel monitor: loss recheck failed: " + ex.GetType().Name);
                        }
                    }
                    else if (!string.IsNullOrEmpty(mutexError))
                    {
                        AppLog.Warn("PC-8147", "tunnel monitor: loss recheck mutex error: " + mutexError);
                    }
                }
                var decision = TunnelLogic.DecideMonitorLossAfterRecheck(mutexTimedOut || verifiedStatus is null, verifiedStatus);
                if (decision == MonitorLossDecision.Reconnect)
                {
                    if (verifiedStatus is not null)
                    {
                        _status = verifiedStatus;
                        UpdateVisuals();
                    }
                    AppLog.Warn("PC-8115", $"tunnel drop diagnostic source=monitor reason=tunnel-lost service_exists={_status.ServiceExists} service_running={_status.ServiceRunning} state_exists={_status.StateExists} lease_exists={_status.LeaseExists} state_status={_status.StateStatus} region={_status.Region} server_ip={_status.ServerIp} failure_streak={_probeTracker.ConsecutiveFailures}");
                    StopLeaseHeartbeat();
                    await TriggerAutoReconnectAsync("tunnel service or adapter is no longer connected");
                }
                else if (decision == MonitorLossDecision.ExternalDisconnect)
                {
                    if (verifiedStatus is not null)
                    {
                        _status = verifiedStatus;
                        UpdateVisuals();
                    }
                    AppLog.Warn("PC-8115", $"tunnel drop diagnostic source=monitor reason=external-disconnect service_exists={_status.ServiceExists} service_running={_status.ServiceRunning} state_exists={_status.StateExists} lease_exists={_status.LeaseExists} state_status={_status.StateStatus} region={_status.Region} server_ip={_status.ServerIp}");
                    AppLog.Info("PC-8113", "tunnel monitor: tunnel was disconnected externally; stopping monitor");
                    _monitorActive = false;
                    ResetProbeFailureState();
                    StopLeaseHeartbeat();
                }
                else if (decision == MonitorLossDecision.StillConnected)
                {
                    if (verifiedStatus is not null)
                    {
                        _status = verifiedStatus;
                        UpdateVisuals();
                    }
                    AppLog.Info("PC-8115", "tunnel monitor: loss recheck confirmed tunnel is still connected");
                }
                else
                {
                    AppLog.Info("PC-8115", $"tunnel monitor: reconnect deferred while another tunnel operation is in progress service_exists={transientStatus.ServiceExists} state_exists={transientStatus.StateExists} state_status={transientStatus.StateStatus}");
                }
            }
            else
            {
                // A clean external disconnect (for example the CLI disconnect command) removes the state file;
                // stop monitoring instead of reconnecting behind the user's back.
                AppLog.Warn("PC-8115", $"tunnel drop diagnostic source=monitor reason=external-disconnect service_exists={_status.ServiceExists} service_running={_status.ServiceRunning} state_exists={_status.StateExists} lease_exists={_status.LeaseExists} state_status={_status.StateStatus} region={_status.Region} server_ip={_status.ServerIp}");
                AppLog.Info("PC-8113", "tunnel monitor: tunnel was disconnected externally; stopping monitor");
                _monitorActive = false;
                ResetProbeFailureState();
                StopLeaseHeartbeat();
            }
            return;
        }
        if (_probing || DateTime.UtcNow < _nextProbeUtc) return;
        _probing = true;
        try
        {
            var state = StateStore.Load();
            // Every monitor round sends real traffic through the tunnel: the public-IP probe is an
            // HTTPS request through the tunnel, and when it fails the active HTTP/DNS data-path probe
            // below sends traffic through the tunnel before any dead-server verdict is considered.
            var probeSw = Stopwatch.StartNew();
            var ip = await ConnectionManager.QueryPublicIpAsync(5000);
            long publicIpMs = probeSw.ElapsedMilliseconds;
            if (_disposed || _exiting || !_monitorActive || _busy || _reconnecting) return;
            bool probeHealthy = TunnelLogic.IsTunnelHealthy(ip, state?.BaselinePublicIp ?? "", state?.ExitPublicIp ?? "");
            if (probeHealthy)
            {
                if (_probeTracker.ConsecutiveFailures > 0) AppLog.Info("PC-8111", "tunnel health probe recovered");
                ResetProbeFailureState();
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
                return;
            }
            var now = DateTimeOffset.UtcNow;
            var dataPathSw = Stopwatch.StartNew();
            bool dataPathAlive = await ConnectionManager.QueryTunnelDataPathAsync(4000, state?.DnsServers);
            long dataPathMs = dataPathSw.ElapsedMilliseconds;
            if (_disposed || _exiting || !_monitorActive || _busy || _reconnecting) return;
            var statsSw = Stopwatch.StartNew();
            var stats = await TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, 1000);
            long statsMs = statsSw.ElapsedMilliseconds;
            int priorFailures = _probeTracker.ConsecutiveFailures;
            var failureSinceBefore = _probeTracker.FailureSinceUtc;
            long? rxPrev = _probeTracker.PreviousRxBytes;
            var verdict = _probeTracker.OnProbeFailed(dataPathAlive, stats, now);
            double failureWindowSec = failureSinceBefore.HasValue
                ? Math.Max(0, (now - failureSinceBefore.Value).TotalSeconds)
                : 0;
            string handshakeAge = stats.LastHandshakeUtc.HasValue
                ? Math.Max(0, (now - stats.LastHandshakeUtc.Value).TotalSeconds).ToString("0") + "s"
                : "none";
            string statsError = (stats.Error ?? "").Replace(" ", "_");
            string rxPrevText = rxPrev.HasValue ? rxPrev.Value.ToString() : "none";
            AppLog.Warn("PC-8112", $"public IP probe failed verdict={verdict} failure_streak={_probeTracker.ConsecutiveFailures}/{TunnelLogic.DeadServerFailureThreshold} failure_window_s={failureWindowSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} public_ip_present={(ip is null ? "false" : "true")} public_ip_ms={publicIpMs} data_path_alive={dataPathAlive} data_path_ms={dataPathMs} stats_available={stats.Available} stats_error={statsError} stats_ms={statsMs} last_handshake_age={handshakeAge} rx_bytes={stats.RxBytes} rx_prev={rxPrevText} tx_bytes={stats.TxBytes}");
            if (verdict == TunnelMonitorVerdict.DeadServer)
            {
                AppLog.Warn("PC-8115", $"tunnel drop diagnostic source=monitor reason=dead-server verdict={verdict} failure_streak={_probeTracker.ConsecutiveFailures}/{TunnelLogic.DeadServerFailureThreshold} failure_window_s={failureWindowSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} public_ip_present={(ip is null ? "false" : "true")} public_ip_ms={publicIpMs} data_path_alive={dataPathAlive} data_path_ms={dataPathMs} stats_available={stats.Available} stats_error={statsError} stats_ms={statsMs} rx_bytes={stats.RxBytes} rx_prev={rxPrevText} tx_bytes={stats.TxBytes} last_handshake_age={handshakeAge} region={_status.Region} server_ip={_status.ServerIp}");
                ResetProbeFailureState();
                await TriggerAutoReconnectAsync("tunnel server appears dead: public IP probe failed, no tunnel data path, and no recent handshake/data progress");
            }
            else
            {
                if (verdict == TunnelMonitorVerdict.ProbeFailedTunnelAlive && (priorFailures > 0 || !dataPathAlive))
                {
                    AppLog.Info("PC-8114", "public IP probe failed but tunnel data path or handshake/data is alive; keeping tunnel and heartbeat");
                }
                _nextProbeUtc = DateTime.UtcNow + (verdict == TunnelMonitorVerdict.ProbeFailedTunnelAlive ? HealthyProbeInterval : RetryProbeDelay);
            }
        }
        finally
        {
            _probing = false;
        }
    }

    private async Task TriggerAutoReconnectAsync(string reason)
    {
        if (_disposed || _exiting || _busy || _reconnecting) return;
        _reconnecting = true;
        _cleanupRetryPending = false;
        _cleanupRetryAttempt = 0;
        _lastConnectCode = 0;
        _lastConnectError = "";
        StopLeaseHeartbeat();
        var prev = new ConnectionManager().GetQuickStatus();
        var settings = SettingsStore.Load();
        var region = TunnelLogic.PickReconnectRegion(prev.Region, settings.LastRegion);
        var previousServer = prev.ServerIp;
        AppLog.Warn("PC-8120", $"tunnel monitor: reconnecting reason={reason} region={region} previous_server={previousServer}");
        BeginBusy("تونل قطع شد؛ در حال اتصال مجدد…", connecting: true);
        try
        {
            ShowToast("هشدار", "اتصال تونل قطع شد؛ در حال اتصال مجدد به سرور دیگر…", ToastTone.Warning, 4000);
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
            if (_disposed || _exiting) return;
            if (code == 0)
            {
                _userDisconnected = false;
                _lastConnectCode = 0;
                _lastConnectError = "";
                _monitorActive = true;
                ResetProbeFailureState();
                _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
                EnsureLeaseHeartbeat("connected");
                AppLog.Info("PC-8122", "tunnel monitor: reconnect succeeded region=" + region);
                var reconnected = StatusDisplayName(_status);
                if (reconnected.Length == 0) reconnected = ServerNaming.ResolveCountryName(region);
                ShowToast("اتصال مجدد برقرار شد", reconnected, ToastTone.Success, 5000);
                return;
            }
            var detail = UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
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
        _cleanupRetryPending = false;
        _cleanupRetryAttempt = 0;
        _nextCleanupRetryUtc = DateTime.MinValue;
        _lastConnectCode = 1;
        _lastConnectError = failureDetail;
        ResetProbeFailureState();
        StopLeaseHeartbeat();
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
        if (!restored)
        {
            _cleanupRetryPending = true;
            _monitorActive = true;
            int retryDelayMs = TrayLogic.CleanupRetryDelayMs(1);
            _nextCleanupRetryUtc = DateTime.UtcNow.AddMilliseconds(retryDelayMs);
            AppLog.Warn("PC-8126", $"tunnel monitor: incomplete cleanup after failed reconnect; automatic retry scheduled in {retryDelayMs}ms");
        }
        try
        {
            if (restored)
            {
                ShowToast("خطا", "اتصال مجدد ناموفق بود؛ تونل حذف و اینترنت عادی بازگردانده شد.", ToastTone.Error, 6000);
                ShowMessage("اتصال مجدد ناموفق بود", failureDetail + "\n\nتونل حذف شد و اینترنت عادی بازگردانده شد.", true);
            }
            else
            {
                ShowToast("خطا", "اتصال مجدد ناموفق بود و حذف کامل تونل انجام نشد؛ تلاش خودکار ادامه دارد.", ToastTone.Error, 6000);
                ShowMessage("اتصال مجدد ناموفق بود", failureDetail + "\n\nحذف کامل تونل انجام نشد؛ برنامه به صورت خودکار پاک سازی را دوباره تلاش می کند.", true);
            }
        }
        catch
        {
        }
    }

    private async Task RetryFailedReconnectCleanupAsync()
    {
        if (_disposed || _exiting || _busy || _reconnecting || !_cleanupRetryPending) return;
        if (DateTime.UtcNow < _nextCleanupRetryUtc) return;
        _reconnecting = true;
        int attempt = _cleanupRetryAttempt + 1;
        _cleanupRetryAttempt = attempt;
        try
        {
            var cleanupOut = new List<string>();
            var cleanupErr = new List<string>();
            var cleanupCm = new ConnectionManager(cleanupOut.Add, cleanupErr.Add);
            int cleanupCode = await Task.Run(() => cleanupCm.DisconnectAsync());
            if (_disposed || _exiting) return;
            if (cleanupCode == 0)
            {
                _cleanupRetryPending = false;
                _monitorActive = false;
                _cleanupRetryAttempt = 0;
                _nextCleanupRetryUtc = DateTime.MinValue;
                _lastConnectCode = 0;
                _lastConnectError = "";
                ResetProbeFailureState();
                StopLeaseHeartbeat();
                AppLog.Info("PC-8128", $"tunnel monitor: incomplete cleanup retry succeeded attempt={attempt}");
                ShowToast("انجام شد", "پاک سازی تونل پس از تلاش دوباره کامل شد.", ToastTone.Success, 5000);
            }
            else
            {
                int delayMs = TrayLogic.CleanupRetryDelayMs(attempt + 1);
                _nextCleanupRetryUtc = DateTime.UtcNow.AddMilliseconds(delayMs);
                AppLog.Warn("PC-8127", $"tunnel monitor: incomplete cleanup retry failed attempt={attempt} exit={cleanupCode} next_retry_ms={delayMs}");
            }
        }
        catch (Exception ex)
        {
            int delayMs = TrayLogic.CleanupRetryDelayMs(attempt + 1);
            _nextCleanupRetryUtc = DateTime.UtcNow.AddMilliseconds(delayMs);
            AppLog.Warn("PC-8127", $"tunnel monitor: incomplete cleanup retry threw attempt={attempt} error={ex.GetType().Name} next_retry_ms={delayMs}");
        }
        finally
        {
            _reconnecting = false;
        }
    }

    internal sealed record LeaseHeartbeatAdoption(TunnelLease? Lease, bool AdoptedExisting, string? Error, bool TunnelMissing);

    /// <summary>
    /// Adopts or creates the lease heartbeat for the current tunnel after re-checking that the
    /// tunnel service still exists inside the operation mutex. This prevents an orphan lease when
    /// another process finished a disconnect between the caller's status check and this call.
    /// A healthy tunnel with missing or corrupt state/lease is still adopted.
    /// </summary>
    internal static LeaseHeartbeatAdoption AdoptLeaseForHeartbeat(
        string reason,
        Func<PiaState?> loadState,
        Func<(bool Exists, bool Running)> queryTunnelService,
        string? leasePath = null)
    {
        var tunnel = queryTunnelService();
        if (!tunnel.Exists || !tunnel.Running)
        {
            return new LeaseHeartbeatAdoption(null, false, null, true);
        }
        var lease = LeaseStore.AdoptForCurrentProcess(loadState(), reason, out bool adoptedExisting, out var error, leasePath: leasePath);
        return new LeaseHeartbeatAdoption(lease, adoptedExisting, error, false);
    }

    private void EnsureLeaseHeartbeat(string reason)
    {
        if (_disposed) return;
        try
        {
            using var operation = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 1500, out _, out var mutexError);
            if (operation is null)
            {
                if (!string.IsNullOrEmpty(mutexError))
                {
                    AppLog.Warn("PC-8147", "tray: lease adoption skipped, operation mutex error: " + mutexError);
                }
                return;
            }
            var adoption = AdoptLeaseForHeartbeat(
                reason,
                () => StateStore.Load(),
                () => ServiceManager.NativeQuery(ServiceManager.TunnelName));
            if (adoption.TunnelMissing)
            {
                StopLeaseHeartbeat();
                _monitorActive = false;
                ResetProbeFailureState();
                AppLog.Info("PC-8148", "tray: lease adoption skipped, tunnel service is not running");
                return;
            }
            var lease = adoption.Lease;
            if (lease is null)
            {
                AppLog.Warn("PC-8212", "tray: could not start lease heartbeat: " + adoption.Error);
                return;
            }
            if (_leaseHeartbeat is not null && string.Equals(_leaseHeartbeat.ConnectionId, lease.ConnectionId, StringComparison.OrdinalIgnoreCase))
            {
                _leaseHeartbeat.TouchMonitor();
                return;
            }
            StopLeaseHeartbeat();
            _leaseHeartbeat = new LeaseHeartbeat(lease.ConnectionId);
            _leaseHeartbeat.Start();
            AppLog.Info("PC-8146", "tray: lease heartbeat started mode=OwnedActive adoptedExisting=" + (adoption.AdoptedExisting ? "true" : "false"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8212", "tray: lease heartbeat start failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void StopLeaseHeartbeat()
    {
        var hb = _leaseHeartbeat;
        _leaseHeartbeat = null;
        if (hb is null) return;
        try { hb.Dispose(); } catch { }
    }

    private void TryReclaimLeaseOwnership()
    {
        if (_disposed) return;
        try
        {
            var read = LeaseStore.Inspect();
            string hbId = _leaseHeartbeat?.ConnectionId ?? "";
            if (read.Status == LeaseFileStatus.Valid && read.Lease is not null &&
                string.Equals(read.Lease.Mode, LeaseModes.OwnedActive, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(read.Lease.ConnectionId, hbId, StringComparison.OrdinalIgnoreCase) &&
                read.Lease.OwnerPid == Environment.ProcessId)
            {
                return;
            }
            AppLog.Info("PC-8146", "tray: reclaiming tunnel lease ownership (mode=" + (read.Lease?.Mode ?? read.Status.ToString()) + ")");
            EnsureLeaseHeartbeat("startup-adopt");
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8212", "tray: lease ownership check failed: " + ex.GetType().Name);
        }
    }

    private void EnsureWatchdogTaskPeriodically()
    {
        if (_disposed || _exiting) return;
        var now = DateTime.UtcNow;
        if (now < _nextTaskEnsureUtc) return;
        _nextTaskEnsureUtc = now.AddSeconds(60);
        _ = Task.Run(() =>
        {
            try
            {
                using var operation = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 3000, out _, out _);
                if (operation is null) return;
                if (WatchdogTaskManager.VerifyInstalled(out _)) return;
                if (!WatchdogTaskManager.EnsureInstalled(out var error))
                {
                    AppLog.Warn("PC-8204", "periodic watchdog task ensure failed: " + error);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8204", "periodic watchdog task ensure threw: " + ex.GetType().Name);
            }
        });
    }

    private void ShowMessage(string title, string text, bool isError)
    {
        var owner = _window is not null && _window.IsLoaded ? _window : null;
        if (isError)
        {
            AppDialog.Warning(owner, title, text);
        }
        else
        {
            AppDialog.Info(owner, title, text);
        }
    }

    private static Drawing.Font CreateTrayFont(Drawing.FontStyle style)
    {
        try
        {
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Fonts", "Vazirmatn-Regular.ttf");
            if (System.IO.File.Exists(path))
            {
                var collection = new Drawing.Text.PrivateFontCollection();
                collection.AddFontFile(path);
                if (collection.Families.Length > 0)
                {
                    return new Drawing.Font(collection.Families[0], 10.5f, style);
                }
            }
        }
        catch
        {
        }
        var fallback = Drawing.SystemFonts.MenuFont;
        var family = fallback is not null ? fallback.FontFamily : Drawing.FontFamily.GenericSansSerif;
        return new Drawing.Font(family, 10f, style);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _monitorActive = false;
        CancelPendingLaunchAutomation();
        StopLeaseHeartbeat();
        UsageStatsTracker.Default.Flush();
        try { SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged; } catch { }
        try { NetworkChange.NetworkAvailabilityChanged -= NetworkChange_AvailabilityChanged; } catch { }
        try { NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged; } catch { }
        try { _timer.Stop(); _timer.Dispose(); } catch { }
        try { _blinkTimer.Stop(); _blinkTimer.Dispose(); } catch { }
        try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        foreach (var image in _trayMenuImages)
        {
            try { image.Dispose(); } catch { }
        }
        _trayMenuImages.Clear();
        try { _currentIcon?.Dispose(); } catch { }
        _currentIcon = null;
        try { _trayFont?.Dispose(); } catch { }
        try { _trayFontBold?.Dispose(); } catch { }
    }

    private sealed class TrayMenuColorTable : WF.ProfessionalColorTable
    {
        private readonly Drawing.Color _panel;
        private readonly Drawing.Color _border;
        private readonly Drawing.Color _hover;
        private readonly Drawing.Color _accent;

        public TrayMenuColorTable(TrayMenuPalette palette)
        {
            _panel = TrayController.ToDrawingColor(palette.Window);
            _border = TrayController.ToDrawingColor(palette.Line);
            _hover = TrayController.ToDrawingColor(palette.Card);
            _accent = TrayController.ToDrawingColor(palette.Accent);
        }

        public override Drawing.Color ToolStripDropDownBackground => _panel;
        public override Drawing.Color MenuBorder => _border;
        public override Drawing.Color MenuItemBorder => _accent;
        public override Drawing.Color MenuItemSelected => _hover;
        public override Drawing.Color MenuItemSelectedGradientBegin => _hover;
        public override Drawing.Color MenuItemSelectedGradientEnd => _hover;
        public override Drawing.Color MenuItemPressedGradientBegin => _hover;
        public override Drawing.Color MenuItemPressedGradientMiddle => _hover;
        public override Drawing.Color MenuItemPressedGradientEnd => _hover;
        public override Drawing.Color ImageMarginGradientBegin => _panel;
        public override Drawing.Color ImageMarginGradientMiddle => _panel;
        public override Drawing.Color ImageMarginGradientEnd => _panel;
        public override Drawing.Color SeparatorDark => _border;
        public override Drawing.Color SeparatorLight => _border;
    }

    private sealed class TrayMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        private readonly Drawing.Color _panel;
        private readonly Drawing.Color _card;
        private readonly Drawing.Color _border;
        private readonly Drawing.Color _text;
        private readonly Drawing.Color _muted;
        private readonly Drawing.Color _ok;
        private readonly Drawing.Color _warn;
        private readonly Drawing.Color _error;

        public TrayMenuRenderer(TrayMenuPalette palette) : base(new TrayMenuColorTable(palette))
        {
            RoundedEdges = false;
            _panel = TrayController.ToDrawingColor(palette.Window);
            _card = TrayController.ToDrawingColor(palette.Card);
            _border = TrayController.ToDrawingColor(palette.Line);
            _text = TrayController.ToDrawingColor(palette.Text);
            _muted = TrayController.ToDrawingColor(palette.Muted);
            _ok = TrayController.ToDrawingColor(palette.Success);
            _warn = TrayController.ToDrawingColor(palette.Warning);
            _error = TrayController.ToDrawingColor(palette.Error);
        }

        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e)
        {
            using var brush = new Drawing.SolidBrush(_panel);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(_border, 1f);
            var rect = new Drawing.Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(pen, rect);
        }

        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            var rect = new Drawing.Rectangle(Drawing.Point.Empty, e.Item.Size);
            using var brush = new Drawing.SolidBrush(e.Item.Selected ? _card : _panel);
            e.Graphics.FillRectangle(brush, rect);
        }

        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Drawing.Pen(_border, 1f);
            e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
        }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            var tag = e.Item.Tag as string;
            if (tag == "ok") e.TextColor = _ok;
            else if (tag == "warn") e.TextColor = _warn;
            else if (tag == "danger") e.TextColor = _error;
            else if (tag == "muted") e.TextColor = _muted;
            else e.TextColor = e.Item.Enabled ? _text : _muted;
            base.OnRenderItemText(e);
        }
    }
}
