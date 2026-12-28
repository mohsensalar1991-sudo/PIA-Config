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
    bool UserDisconnected);

/// <summary>WPF tray icon with a quick menu, wired to the Phase 1 connect/disconnect core.</summary>
public sealed class TrayController : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static readonly TimeSpan HealthyProbeInterval = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RetryProbeDelay = TimeSpan.FromSeconds(5);

    private readonly Dispatcher _dispatcher;
    private readonly WF.NotifyIcon _notifyIcon;
    private readonly WF.ContextMenuStrip _menu;
    private readonly WF.Timer _timer;
    private readonly WF.Timer _blinkTimer;
    private readonly Drawing.Font _trayFont;
    private readonly Drawing.Font _trayFontBold;
    private Drawing.Icon? _currentIcon;
    private TrayVisualState? _currentVisual;
    private bool _currentIconAlternate;
    private bool _blinkOn = true;
    private bool _busyConnecting;
    private bool _userDisconnected;
    private Window? _window;
    private string _lastConnectError = "";
    private string _busyTargetName = "";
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
        _trayFont = CreateTrayFont(Drawing.FontStyle.Regular);
        _trayFontBold = CreateTrayFont(Drawing.FontStyle.Bold);
        _menu = new WF.ContextMenuStrip { RightToLeft = WF.RightToLeft.Yes, Font = _trayFont, ShowImageMargin = false };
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
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Left) ToggleMainWindow();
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
        if (_status.Connected && !_monitorActive && !_busy && !_reconnecting && !wasConnected && !_exiting)
        {
            // Start monitoring a tunnel that was already up when the tray started (or connected via CLI).
            _monitorActive = true;
            ResetProbeFailureState();
            _nextProbeUtc = DateTime.UtcNow + HealthyProbeInterval;
            EnsureLeaseHeartbeat("startup-adopt");
            AppLog.Info("PC-8110", "tunnel monitor active region=" + _status.Region);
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
        else if (_status.Connected) text = TrayLogic.ConnectedLabel(_status, StatusDisplayName(_status));
        else text = "PiaConfig";
        if (string.IsNullOrWhiteSpace(text)) text = "PiaConfig";
        if (text.Length > 63) text = text.Substring(0, 63);
        _notifyIcon.Text = text;
    }

    private static string StatusDisplayName(QuickStatus status)
    {
        var resolved = ServerNaming.ResolveDisplayName(status.Region ?? "", status.ServerIp ?? "", status.ServerCn ?? "");
        if (resolved.Length > 0) return resolved;
        var country = ServerNaming.ResolveCountryName(status.Region ?? "");
        return country.Length > 0 ? country : MainLogic.CleanRegionName(status.Region ?? "");
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        _status = new ConnectionManager().GetQuickStatus();
        UpdateVisuals();

        var header = MenuItem("PiaConfig");
        header.Enabled = false;
        header.Font = _trayFontBold;
        header.Tag = _status.Connected ? "ok" : "muted";
        _menu.Items.Add(header);
        _menu.Items.Add(new WF.ToolStripSeparator());

        var settings = SettingsStore.Load();
        var lastRegion = settings.LastRegion;
        if (!string.IsNullOrWhiteSpace(lastRegion))
        {
            var lastLabel = ServerNaming.ResolveCountryName(lastRegion);
            var connectItem = MenuItem(TrayLogic.ConnectMenuLabel(settings, lastLabel), !_busy && !_status.Connected);
            connectItem.Click += async (_, _) => await ConnectWithUiAsync(lastRegion);
            _menu.Items.Add(connectItem);
        }
        else
        {
            var chooseItem = MenuItem("انتخاب سرور و اتصال…", !_busy && !_status.Connected);
            chooseItem.Click += (_, _) => OpenChooseServer();
            _menu.Items.Add(chooseItem);
        }

        var disconnectItem = MenuItem("قطع اتصال", (_busy && _busyConnecting && _connectCts is not null) || (!_busy && TrayLogic.NeedsDisconnectPrompt(_status)));
        disconnectItem.Click += async (_, _) => await DisconnectWithUiAsync();
        _menu.Items.Add(disconnectItem);

        var favorites = MenuItem("علاقه مندی ها");
        var favoriteItems = settings.Favorites
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (favoriteItems.Count == 0)
        {
            var none = MenuItem("بدون علاقه مندی", false);
            favorites.DropDownItems.Add(none);
        }
        else
        {
            foreach (var favorite in favoriteItems)
            {
                string region = favorite;
                string cn = "";
                string label = favorite;
                if (MainLogic.TryParseFavoriteKey(favorite, out var parsedRegion, out var parsedCn))
                {
                    region = parsedRegion;
                    cn = parsedCn;
                    var resolved = ServerNaming.ResolveDisplayName(parsedRegion, "", parsedCn);
                    label = resolved.Length > 0 ? resolved : parsedRegion + " — " + parsedCn;
                }
                var item = MenuItem(label, !_busy);
                var capturedRegion = region;
                var capturedCn = cn;
                item.Click += async (_, _) => await ConnectFavoriteAsync(capturedRegion, capturedCn);
                favorites.DropDownItems.Add(item);
            }
        }
        favorites.DropDown.Font = _trayFont;
        _menu.Items.Add(favorites);

        _menu.Items.Add(new WF.ToolStripSeparator());
        var exitItem = MenuItem("خروج از برنامه");
        exitItem.Click += async (_, _) => await ExitAsync();
        _menu.Items.Add(exitItem);
    }

    private WF.ToolStripMenuItem MenuItem(string text, bool enabled = true)
    {
        return new WF.ToolStripMenuItem(text) { Enabled = enabled, Font = _trayFont };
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
            bool useNewUi = SettingsStore.Load().FeatureFlags.NewUi;
            CreateAndShowWindow(useNewUi, showLog, showLogin);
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
        if (SettingsStore.Load().FeatureFlags.NewUi && _window is MiniHomeWindow newUi)
        {
            newUi.ShowServersPanel();
        }
    }

    private void ShowWindowCore(bool showLog, bool showLogin)
    {
        var window = _window;
        if (window is null) return;
        if (showLog && window is MainWindow mainWithLog)
        {
            mainWithLog.ShowLogTab();
        }
        else if (showLog && window is MiniHomeWindow newWithLog)
        {
            newWithLog.ShowEventsPage();
        }
        if (showLogin && window is MainWindow mainWithLogin)
        {
            mainWithLogin.ShowLoginPage();
        }
        else if (showLogin && window is MiniHomeWindow newWithLogin)
        {
            newWithLogin.ShowAccountPage();
        }
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
    }

    private void CreateAndShowWindow(bool useNewUi, bool showLog, bool showLogin)
    {
        Window created = useNewUi ? new MiniHomeWindow(this) : new MainWindow(this);
        _window = created;
        created.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, created)) _window = null;
        };
        created.Show();
        if (showLog && created is MainWindow mainWithLog) mainWithLog.ShowLogTab();
        else if (showLog && created is MiniHomeWindow newWithLog) newWithLog.ShowEventsPage();
        if (showLogin && created is MainWindow mainWithLogin) mainWithLogin.ShowLoginPage();
        else if (showLogin && created is MiniHomeWindow newWithLogin) newWithLogin.ShowAccountPage();
        created.Activate();
        var handle = new WindowInteropHelper(created).Handle;
        if (handle != IntPtr.Zero) SetForegroundWindow(handle);
    }

    private void ReplaceWindow(bool useNewUi, bool showLog, bool showLogin)
    {
        var old = _window;
        _window = null;
        try { old?.Close(); } catch { }
        CreateAndShowWindow(useNewUi, showLog, showLogin);
    }

    private static void SetNewUiFlag(bool value)
    {
        try
        {
            var settings = SettingsStore.Load();
            if (settings.FeatureFlags.NewUi == value) return;
            settings.FeatureFlags.NewUi = value;
            SettingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8300", "saving new UI flag failed: " + ex.GetType().Name);
        }
    }

    public void SwitchToNewUi()
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(SwitchToNewUi));
            return;
        }
        try
        {
            SetNewUiFlag(true);
            if (_window is MiniHomeWindow)
            {
                ShowWindowCore(false, false);
                return;
            }
            ReplaceWindow(useNewUi: true, showLog: false, showLogin: false);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8303", "switching to new UI failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", "باز کردن رابط تازه ممکن نشد: " + ex.Message, true);
        }
    }

    public void OpenClassicPanel(bool showLogin = false, bool disableNewUi = false)
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => OpenClassicPanel(showLogin, disableNewUi)));
            return;
        }
        try
        {
            if (disableNewUi) SetNewUiFlag(false);
            if (_window is MainWindow)
            {
                ShowWindowCore(false, showLogin);
                return;
            }
            ReplaceWindow(useNewUi: false, showLog: false, showLogin: showLogin);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8304", "opening classic window failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", "باز کردن پنجره ممکن نشد: " + ex.Message, true);
        }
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
            _userDisconnected);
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
                var display = StatusDisplayName(_status);
                if (display.Length == 0) display = ServerNaming.ResolveCountryName(region);
                ShowToast(display, ToastTone.Success, 4000);
            }
            else if (code == 2)
            {
                ShowToast("اتصال لغو شد.", ToastTone.Warning, 3000);
            }
            else
            {
                var msg = _lastConnectError.Length > 0
                    ? _lastConnectError
                    : UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
                ShowMessage("اتصال ناموفق بود",
                    msg + "\n\nاگر چیزی از اتصال باقی مانده باشد با «قطع اتصال» پاک می شود.\nجزییات در پنجره برنامه، بخش رویدادها ثبت شد.",
                    true);
            }
            return code;
        }
        catch (OperationCanceledException)
        {
            _lastConnectCode = 2;
            _lastConnectError = "";
            EndBusy();
            ShowToast("اتصال لغو شد.", ToastTone.Warning, 3000);
            return 2;
        }
        catch (Exception ex)
        {
            _lastConnectCode = 1;
            _lastConnectError = ex.Message;
            EndBusy();
            AppLog.Error("PC-8010", "tray connect failed: " + ex.GetType().Name + ": " + ex.Message);
            ShowMessage("خطا", ex.Message, true);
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

    public async Task<int> DisconnectWithUiAsync()
    {
        if (_busy)
        {
            if (_busyConnecting && _connectCts is not null) return await CancelConnectingAsync();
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
                ShowToast("اتصال قطع شد.", ToastTone.Error, 3500);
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
                var answer = AppDialog.ConfirmThree(
                    null,
                    "خروج از PiaConfig",
                    "آیا هنگام خروج، اتصال امن هم قطع شود؟",
                    "بله: قطع اتصال و خروج",
                    "خیر: خروج بدون قطع اتصال",
                    "انصراف",
                    defaultYes: true);
                if (!answer.HasValue)
                {
                    restore = true;
                    return;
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
        var completion = _busyCompletion;
        _busyCompletion = null;
        RefreshStatus();
        completion?.TrySetResult(true);
    }

    private void ShowToast(string message, ToastTone tone, int durationMs = 4000)
    {
        try
        {
            AppToast.Show("PiaConfig", message, tone, durationMs);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8031", "tray toast failed: " + ex.GetType().Name);
        }
    }

    private async Task ConnectFavoriteAsync(string region, string cn)
    {
        string? preferredIp = null;
        if (!string.IsNullOrWhiteSpace(cn))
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
        try { _timer.Stop(); } catch { }
        try { _window?.Close(); } catch { }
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
        RefreshStatus();
        if (_disposed || _exiting || _busy || _reconnecting) return;
        if (_cleanupRetryPending)
        {
            await RetryFailedReconnectCleanupAsync();
            return;
        }
        if (!_monitorActive) return;
        TryReclaimLeaseOwnership();
        _leaseHeartbeat?.TouchMonitor();
        EnsureWatchdogTaskPeriodically();
        if (!_status.Connected)
        {
            if (TunnelLogic.ShouldReconnectAfterLoss(_status))
            {
                AppLog.Warn("PC-8115", $"tunnel drop diagnostic source=monitor reason=tunnel-lost service_exists={_status.ServiceExists} service_running={_status.ServiceRunning} state_exists={_status.StateExists} lease_exists={_status.LeaseExists} state_status={_status.StateStatus} region={_status.Region} server_ip={_status.ServerIp} failure_streak={_probeTracker.ConsecutiveFailures}");
                StopLeaseHeartbeat();
                await TriggerAutoReconnectAsync("tunnel service or adapter is no longer connected");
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
            ShowToast("اتصال تونل قطع شد؛ در حال اتصال مجدد به سرور دیگر…", ToastTone.Warning, 4000);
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
                ShowToast("اتصال مجدد برقرار شد: " + reconnected, ToastTone.Success, 5000);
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
                ShowToast("اتصال مجدد ناموفق بود؛ تونل حذف و اینترنت عادی بازگردانده شد.", ToastTone.Error, 6000);
                ShowMessage("اتصال مجدد ناموفق بود", failureDetail + "\n\nتونل حذف شد و اینترنت عادی بازگردانده شد.", true);
            }
            else
            {
                ShowToast("اتصال مجدد ناموفق بود و حذف کامل تونل انجام نشد؛ تلاش خودکار ادامه دارد.", ToastTone.Error, 6000);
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
                ShowToast("پاک سازی تونل پس از تلاش دوباره کامل شد.", ToastTone.Success, 5000);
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
            var lease = LeaseStore.AdoptForCurrentProcess(StateStore.Load(), reason, out bool adoptedExisting, out var error);
            if (lease is null)
            {
                AppLog.Warn("PC-8212", "tray: could not start lease heartbeat: " + error);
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
            AppLog.Info("PC-8146", "tray: lease heartbeat started mode=OwnedActive adoptedExisting=" + (adoptedExisting ? "true" : "false"));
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
        StopLeaseHeartbeat();
        UsageStatsTracker.Default.Flush();
        try { SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged; } catch { }
        try { NetworkChange.NetworkAvailabilityChanged -= NetworkChange_AvailabilityChanged; } catch { }
        try { NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged; } catch { }
        try { _timer.Stop(); _timer.Dispose(); } catch { }
        try { _blinkTimer.Stop(); _blinkTimer.Dispose(); } catch { }
        try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        try { _currentIcon?.Dispose(); } catch { }
        _currentIcon = null;
        try { _trayFont.Dispose(); } catch { }
        try { _trayFontBold.Dispose(); } catch { }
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
        public override Drawing.Color MenuItemPressedGradientBegin => Hover;
        public override Drawing.Color MenuItemPressedGradientMiddle => Hover;
        public override Drawing.Color MenuItemPressedGradientEnd => Hover;
        public override Drawing.Color ImageMarginGradientBegin => Panel;
        public override Drawing.Color ImageMarginGradientMiddle => Panel;
        public override Drawing.Color ImageMarginGradientEnd => Panel;
        public override Drawing.Color SeparatorDark => Border;
        public override Drawing.Color SeparatorLight => Border;
    }

    private sealed class DarkMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        private static readonly Drawing.Color Panel = Drawing.Color.FromArgb(18, 23, 34);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(30, 38, 55);
        private static readonly Drawing.Color Border = Drawing.Color.FromArgb(35, 43, 58);
        private static readonly Drawing.Color Accent = Drawing.Color.FromArgb(224, 138, 46);
        private static readonly Drawing.Color TextColor = Drawing.Color.FromArgb(233, 238, 247);
        private static readonly Drawing.Color MutedColor = Drawing.Color.FromArgb(130, 142, 164);
        private static readonly Drawing.Color OkColor = Drawing.Color.FromArgb(59, 178, 124);
        private static readonly Drawing.Color WarnColor = Drawing.Color.FromArgb(224, 138, 46);

        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e)
        {
            using var brush = new Drawing.SolidBrush(Panel);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(Border, 1f);
            var rect = new Drawing.Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(pen, rect);
        }

        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            var rect = new Drawing.Rectangle(Drawing.Point.Empty, e.Item.Size);
            using var brush = new Drawing.SolidBrush(e.Item.Selected ? Hover : Panel);
            e.Graphics.FillRectangle(brush, rect);
            if (e.Item.Selected)
            {
                using var accentPen = new Drawing.Pen(Accent, 2f);
                e.Graphics.DrawLine(accentPen, rect.Width - 1, 2, rect.Width - 1, rect.Height - 3);
            }
        }

        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Drawing.Pen(Border, 1f);
            e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
        }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            var tag = e.Item.Tag as string;
            if (tag == "ok") e.TextColor = OkColor;
            else if (tag == "warn") e.TextColor = WarnColor;
            else if (tag == "muted") e.TextColor = MutedColor;
            else e.TextColor = e.Item.Enabled ? TextColor : MutedColor;
            base.OnRenderItemText(e);
        }
    }
}
