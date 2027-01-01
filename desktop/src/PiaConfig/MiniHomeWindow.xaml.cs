using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PiaConfig;

/// <summary>
/// Main PiaConfig window (design v6.1). Mini Home, cards view and the panel live in this single
/// window so only one main window ever exists; TrayController owns it.
/// </summary>
public partial class MiniHomeWindow : Window
{
    public const double MiniWindowWidth = MiniHomeLayout.MiniWidth;
    public const double MiniWindowHeight = MiniHomeLayout.MiniHeight;
    public static readonly TimeSpan LayoutHintDuration = TimeSpan.FromMilliseconds(2500);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int cornerWidth, int cornerHeight);
    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    private readonly TrayController? _tray;
    private readonly ServerPanelViewModel _serverPanel;
    private readonly AccountPanelViewModel _accountPanel;
    private readonly EventsPanelViewModel _eventsPanel;
    private readonly SettingsPanelViewModel _settingsPanel;
    private readonly MiniHomeViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _ipTimer;
    private readonly DispatcherTimer _layoutNoteTimer = new();
    private readonly DispatcherTimer _autoRenewTimer = new();
    private bool _autoRenewArmed;
    private int _autoRenewRateLimitFailures;
    private bool _windowClosed;
    private ServerHealthStore _healthStore;
    private List<ServerTarget> _allTargets = new();
    private Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ServerNaming.NameInfo> _nameInfos = new(StringComparer.OrdinalIgnoreCase);
    private ServerTarget? _selectedTarget;
    private ServerTarget? _lastAttemptTarget;
    private ServerTarget? _serverCardTarget;
    private string _lastConnectedTargetKey = "";
    private string _lastAccountUsername = "";
    private DateTimeOffset? _accountTokenObtainedAtUtc;
    private DateTimeOffset _lastEventsRefreshUtc = DateTimeOffset.MinValue;
    private bool _eventsRefreshPending;
    private DateTimeOffset? _listFetchedAtUtc;
    private bool _listFromCache;
    private string _listNote = "";
    private bool _cancelRequested;
    private bool _refreshingTargets;
    private const string FavoriteSlotDragFormat = "PiaConfig.FavoriteSlot";
    private Point _favoriteSlotDragStart;
    private int _favoriteSlotDragFrom = -1;
    private bool _favoriteSlotDragOccurred;
    private bool _spinRunning;
    private TrayVisualState? _windowIconState;
    private string _publicIp = "";
    private DateTimeOffset _publicIpFetchedUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _publicIpLastAttemptUtc = DateTimeOffset.MinValue;
    private bool _publicIpRefreshPending;
    private bool _wasConnected;
    private bool _activatedOnce;
    private bool _loadingIp;
    private bool _statsLoading;
    private bool _trafficActive;
    private bool _healthTesting;
    private bool _speedTesting;
    private CancellationTokenSource? _healthCts;
    private CancellationTokenSource? _speedCts;
    private bool _syncingCountrySelection;
    private long _rxBytes;
    private long _txBytes;
    private long _prevRx;
    private long _prevTx;
    private DateTimeOffset? _lastStatsUtc;
    private double _downloadSpeed;
    private double _uploadSpeed;
    private double _cardLayoutHeight = MiniCardLayout.DefaultCardsHeight;
    private IReadOnlyList<double> _trafficSamples = new double[MiniHomeCardsService.TrafficSampleCount];
    private readonly GlobalHotkey _globalHotkey = new();
    private HwndSource? _hotkeySource;
    private string _registeredHotkey = "";
    private TaskbarItemInfo? _taskbarItemInfo;
    private bool _cardsAnimatedOpen;
    private bool _panelAnimatedOpen;
    private UiSettings? _refreshSettings;
    private string? _refreshUsername;
    private bool _hasRefreshCache;
    private DateTimeOffset _lastLocalReloadUtc = DateTimeOffset.MinValue;
    private bool _forceClose;
    private TrayUiSnapshot? _testSnapshot;
    private MiniQuickTarget? _testQuick;
    private bool? _testLoggedIn;
    private IReadOnlyDictionary<string, ServerHealthRecord>? _testHealthRecords;
    private PiaState? _testState;

    private IReadOnlyDictionary<string, ServerHealthRecord> HealthRecords => _testHealthRecords ?? _healthStore.Records;

    internal ServerTarget? ServerCardTargetForTest => _serverCardTarget;
    internal ServerTarget? LastAttemptTargetForTest => _lastAttemptTarget;

    public MiniHomeViewModel ViewModel => _viewModel;
    public ServerPanelViewModel ServerPanel => _serverPanel;
    public AccountPanelViewModel AccountPanel => _accountPanel;
    public EventsPanelViewModel EventsPanel => _eventsPanel;
    public SettingsPanelViewModel SettingsPanel => _settingsPanel;

    public MiniHomeWindow(TrayController? tray = null)
    {
        _tray = tray;
        InitializeComponent();
        StartupTiming.Mark("xaml");
        var settings = SettingsStore.Load();
        ApplyThemeResources(settings.ThemeMode);
        ApplyCardLayout(settings);
        Topmost = settings.AlwaysOnTop;
        Title = "PiaConfig";
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var windowIcon = UiTheme.LoadWindowIcon();
        if (windowIcon is not null) Icon = windowIcon;
        StartupTiming.Mark("theme");
        foreach (var button in new[] { MinimizeButton, MaximizeButton, CloseButton, PanelButton, CardsLayoutButton, ThemeToggleButton })
        {
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        }
        StateChanged += (_, _) => { UpdateMaximizeGlyph(); ApplyNativeWindowFrame(); };
        SizeChanged += (_, _) => ApplyNativeWindowFrame();

        _healthStore = ServerHealthStore.Load();
        LoadTargetsFromCache();
        StartupTiming.Mark("cache");
        try
        {
            if (SettingsStore.MigrateFavorites(settings, _allTargets))
            {
                settings = SettingsStore.Load();
                ApplyThemeResources(settings.ThemeMode);
                ApplyCardLayout(settings);
                Topmost = settings.AlwaysOnTop;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8308", "mini home favorite migration failed: " + ex.GetType().Name);
        }
        StartupTiming.Mark("favMigrate");
        _serverPanel = new ServerPanelViewModel(
            settings,
            refreshList: RefreshTargetsAsync,
            runHealthDefault: () => _ = RunHealthDefaultAsync(),
            runHealthAll: () => _ = RunHealthAllAsync(),
            cancelHealth: CancelHealthTest,
            runGroupSpeed: () => _ = RunGroupSpeedTestAsync(),
            cancelSpeed: CancelSpeedTest,
            runHealthFiltered: () => _ = RunHealthFilteredAsync());
        _serverPanel.TargetSelected += target =>
        {
            _selectedTarget = target;
        };
        ServersContent.DataContext = _serverPanel;
        SyncServerPanelSource(DateTimeOffset.UtcNow, settings);
        StartupTiming.Mark("panel");
        _accountPanel = new AccountPanelViewModel();
        _eventsPanel = new EventsPanelViewModel();
        _settingsPanel = new SettingsPanelViewModel(
            settings,
            OnSettingsThemeChanged,
            OnSettingsSpeedSizeChanged,
            OnSettingsAlwaysOnTopChanged,
            OnSettingsCardsChanged,
            hotkeyChanged: OnSettingsHotkeyChanged,
            startWithWindowsChanged: OnSettingsStartWithWindowsChanged,
            taskbarProgressChanged: OnSettingsTaskbarProgressChanged,
            closeToTrayChanged: _ => PersistUiSettings(),
            startInTrayChanged: _ => PersistUiSettings(),
            trayClickChanged: _ => PersistUiSettings(),
            notificationsChanged: _ => PersistUiSettings(),
            notificationSoundChanged: _ => PersistUiSettings(),
            showSnoozeChanged: value => { _viewModel.SetSnoozeVisible(value); PersistUiSettings(); },
            automationSettingsChanged: OnAutomationSettingsChanged);
        AccountContent.DataContext = _accountPanel;
        EventsContent.DataContext = _eventsPanel;
        SettingsContent.DataContext = _settingsPanel;
        SyncAccountPanel(DateTimeOffset.UtcNow);
        StartupTiming.Mark("account");
        _viewModel = new MiniHomeViewModel(
            AppPaths.Version,
            connect: ConnectQuickAsync,
            cancelConnect: CancelConnectAsync,
            disconnect: DisconnectAsync,
            openLogin: OpenLogin,
            cardsExpanded: settings.NewUiCardsExpanded);
        _viewModel.SetServerCardVisible(MiniCardLayout.IsVisible("server", settings.HiddenCards));
        DataContext = _viewModel;
        if (_tray is not null)
        {
            _tray.HealthResultsChanged += OnTrayHealthResultsChanged;
            _tray.ScheduledListRefreshed += OnTrayScheduledListRefreshed;
        }
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _cardsAnimatedOpen = _viewModel.ShowCards;
        _panelAnimatedOpen = _viewModel.PanelOpen;
        SetCardsArrowAngle(MiniHomeWindow.CardsArrowAngle(_viewModel.ShowCards));
        _taskbarItemInfo = new TaskbarItemInfo { ProgressState = TaskbarItemProgressState.None };
        TaskbarItemInfo = _taskbarItemInfo;
        SourceInitialized += OnWindowSourceInitialized;
        ApplyLayout(initial: true, settings.MiniWindowLeft, settings.MiniWindowTop);
        StartupTiming.Mark("layout");

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            RefreshView(fast: true);
            if (_tray is not null && _viewModel.ShowCards)
            {
                _ = RefreshTunnelStatsAsync();
            }
        };
        _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _ipTimer.Tick += (_, _) =>
        {
            if (IsVisible && _tray is not null && _viewModel.ShowCards) _ = RefreshPublicIpAsync();
        };
        _layoutNoteTimer.Tick += (_, _) =>
        {
            _layoutNoteTimer.Stop();
            if (string.Equals(_settingsPanel.NoteText, SettingsPanelViewModel.LayoutHintText, StringComparison.Ordinal))
            {
                _settingsPanel.ClearNote();
            }
        };
        _autoRenewTimer.Tick += async (_, _) =>
        {
            _autoRenewTimer.Stop();
            await RunAutoTokenRenewalAsync();
        };

        Loaded += async (_, _) =>
        {
            StartupTiming.Mark("loaded");
            RefreshView();
            StartupTiming.Mark("loadedRefreshView");
            UpdateTimersForVisibility();
            StartupTiming.Mark("loadedTimers");
            if (_tray is not null && !_autoRenewArmed)
            {
                _autoRenewArmed = true;
                _autoRenewTimer.Interval = TokenRenewalPolicy.InitialDelay;
                _autoRenewTimer.Start();
            }
            if (_tray is not null)
            {
                await RefreshTargetsAsync();
                StartupTiming.Mark("loadedTargets");
                _ = RefreshPublicIpAsync();
                if (_viewModel.ShowCards)
                {
                    _ = RefreshTunnelStatsAsync();
                }
            }
        };
        Activated += (_, _) =>
        {
            if (!_activatedOnce)
            {
                _activatedOnce = true;
                StartupTiming.Mark("activated");
                return;
            }
            ReloadLocalState();
            SyncAccountPanel(DateTimeOffset.UtcNow);
            if (_viewModel.PanelOpen && _viewModel.IsEventsTab) RefreshEventsPanel();
            RefreshView();
        };
        IsVisibleChanged += (_, _) => UpdateTimersForVisibility();
        PreviewKeyDown += MiniHomeWindow_PreviewKeyDown;
        Closing += OnWindowClosing;
        Closed += (_, _) =>
        {
            _windowClosed = true;
            _timer.Stop();
            _ipTimer.Stop();
            _layoutNoteTimer.Stop();
            _autoRenewTimer.Stop();
            CancelActiveTests();
            if (_tray is not null)
            {
                _tray.HealthResultsChanged -= OnTrayHealthResultsChanged;
                _tray.ScheduledListRefreshed -= OnTrayScheduledListRefreshed;
            }
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            _globalHotkey.Pressed -= ToggleConnectionFromHotkey;
            _globalHotkey.Dispose();
            try { _hotkeySource?.RemoveHook(WndProc); } catch { }
            _hotkeySource = null;
            StopSpinner();
            UsageStatsTracker.Default.Flush();
        };

        RefreshView();
    }

    /// <summary>Lets TrayController close the window even when CloseToTray is enabled.</summary>
    public void CloseForShutdown()
    {
        _forceClose = true;
        Close();
    }

    internal void SetTestTargetsForCard(
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, string>? names = null,
        IReadOnlyDictionary<string, ServerHealthRecord>? records = null)
    {
        _allTargets = targets?.Where(t => t is not null).ToList() ?? new List<ServerTarget>();
        _displayNames = names is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
        _nameInfos = new Dictionary<string, ServerNaming.NameInfo>(StringComparer.OrdinalIgnoreCase);
        _testHealthRecords = records;
        _testSnapshot = null;
        _testQuick = null;
        _testLoggedIn = null;
        _selectedTarget = null;
        _lastAttemptTarget = null;
        _serverCardTarget = null;
        _lastConnectedTargetKey = "";
        SyncServerPanelSource(DateTimeOffset.UtcNow, SettingsStore.Load());
    }

    internal void SetTestView(
        TrayUiSnapshot? snapshot,
        MiniQuickTarget? quick,
        bool? loggedIn = null,
        string? publicIp = null)
    {
        _testSnapshot = snapshot;
        _testQuick = quick;
        _testLoggedIn = loggedIn;
        if (publicIp is not null)
        {
            _publicIp = publicIp.Trim();
            _publicIpFetchedUtc = DateTimeOffset.UtcNow;
            _publicIpLastAttemptUtc = DateTimeOffset.UtcNow;
            _publicIpRefreshPending = false;
        }
    }

    internal void SetTestLastAttempt(ServerTarget? target) => _lastAttemptTarget = target;

    internal void SetTestState(PiaState? state) => _testState = state;

    internal void SetTestPublicIp(string? ip)
    {
        _publicIp = (ip ?? "").Trim();
        _publicIpFetchedUtc = DateTimeOffset.UtcNow;
        _publicIpLastAttemptUtc = DateTimeOffset.UtcNow;
        _publicIpRefreshPending = false;
    }

    internal bool PublicIpRefreshPendingForTest => _publicIpRefreshPending;

    internal void RefreshForTest() => RefreshView();

    internal void CancelActiveTests()
    {
        try { _healthCts?.Cancel(); } catch { }
        try { _speedCts?.Cancel(); } catch { }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        SaveWindowState();
        if (!_forceClose && SettingsStore.Load().CloseToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        CancelActiveTests();
    }

    private void UpdateTimersForVisibility()
    {
        if (!IsLoaded) return;
        if (IsVisible)
        {
            if (!_timer.IsEnabled) _timer.Start();
            if (!_ipTimer.IsEnabled) _ipTimer.Start();
        }
        else
        {
            _timer.Stop();
            _ipTimer.Stop();
        }
    }

    private void MiniHomeWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            _viewModel.SelectPanelTab(MiniPanelTab.Servers);
            Dispatcher.BeginInvoke(new Action(() => ServerSearchBox?.Focus()), DispatcherPriority.Input);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            if (_serverPanel.RefreshCommand.CanExecute(null)) _serverPanel.RefreshCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MiniHomeViewModel.CardsExpanded) or nameof(MiniHomeViewModel.PanelOpen))
        {
            ApplyLayout(initial: false, null, null);
            RefreshView();
            if (_viewModel.PanelOpen) OnPanelTabChanged();
            AnimateOpenIfNeeded(PanelHost, _viewModel.PanelOpen, ref _panelAnimatedOpen);
            if (_tray is not null && (_viewModel.CardsExpanded || _viewModel.PanelOpen))
            {
                _ = RefreshPublicIpAsync();
                _ = RefreshTunnelStatsAsync();
            }
        }
        else if (e.PropertyName == nameof(MiniHomeViewModel.ShowCards))
        {
            AnimateCardsArrow(_viewModel.ShowCards);
            AnimateOpenIfNeeded(CardsPanel, _viewModel.ShowCards, ref _cardsAnimatedOpen);
            if (_tray is not null && _viewModel.ShowCards)
            {
                _ = RefreshPublicIpAsync();
            }
        }
        else if (e.PropertyName == nameof(MiniHomeViewModel.ActivePanelTab))
        {
            OnPanelTabChanged();
        }
    }

    private void OnPanelTabChanged()
    {
        ClearLayoutHint();
        if (_viewModel.IsAccountTab)
        {
            SyncAccountPanel(DateTimeOffset.UtcNow);
        }
        else if (_viewModel.IsEventsTab)
        {
            RefreshEventsPanel();
        }
        else if (_viewModel.IsSettingsTab && _settingsPanel.IsUsageTab)
        {
            _settingsPanel.RefreshUsage(DateTimeOffset.UtcNow);
        }
    }

    private void ApplyThemeResources(string? themeMode)
    {
        var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(themeMode));
        if (Resources.MergedDictionaries.Count == 0)
        {
            Resources.MergedDictionaries.Add(theme);
        }
        else
        {
            Resources.MergedDictionaries[0] = theme;
        }
        UpdateThemeToggleVisual(themeMode);
    }

    private void UpdateThemeToggleVisual(string? themeMode)
    {
        bool dark = UiTheme.ResolveThemeMode(themeMode) == UiThemeMode.Dark;
        if (ThemeGlyph is not null)
        {
            ThemeGlyph.Data = Geometry.Parse(dark
                ? "M20 14A8 8 0 1 1 10 4a7 7 0 0 0 10 10z"
                : "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8 M12 2v2 M12 20v2 M2 12h2 M20 12h2 M5 5l1.5 1.5 M17.5 17.5 19 19 M5 19l1.5-1.5 M17.5 6.5 19 5");
        }
        if (ThemeToggleButton is not null)
        {
            ThemeToggleButton.ToolTip = dark ? "تم روز" : "تم شب";
        }
    }

    private void ThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        var settings = SettingsStore.Load();
        bool dark = UiTheme.ResolveThemeMode(settings.ThemeMode) == UiThemeMode.Dark;
        _settingsPanel.SetThemeMode(dark ? "light" : "dark");
    }

    private void CardsLayout_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.ShowCards && !_viewModel.PanelOpen)
        {
            _viewModel.ToggleCardsCommand.Execute(null);
        }
        _viewModel.SelectPanelTab(MiniPanelTab.Settings);
        _settingsPanel.SelectTab(SettingsPageTab.Appearance);
        ShowLayoutHint();
    }

    private void ShowLayoutHint()
    {
        _settingsPanel.SetNote(SettingsPanelViewModel.LayoutHintText, StatusTone.Muted);
        _layoutNoteTimer.Stop();
        _layoutNoteTimer.Interval = LayoutHintDuration;
        _layoutNoteTimer.Start();
    }

    private void ClearLayoutHint()
    {
        _layoutNoteTimer.Stop();
        if (string.Equals(_settingsPanel.NoteText, SettingsPanelViewModel.LayoutHintText, StringComparison.Ordinal))
        {
            _settingsPanel.ClearNote();
        }
    }

    private void ApplyNativeWindowFrame()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            bool windows11 = Environment.OSVersion.Version.Build >= 22000;
            if (windows11)
            {
                int round = 2;
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            }
            else if (WindowState == WindowState.Normal && ActualWidth > 1 && ActualHeight > 1)
            {
                int width = (int)Math.Round(ActualWidth);
                int height = (int)Math.Round(ActualHeight);
                IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, 14, 14);
                if (region != IntPtr.Zero) SetWindowRgn(hwnd, region, true);
            }
            else
            {
                SetWindowRgn(hwnd, IntPtr.Zero, true);
            }
            if (WindowState == WindowState.Normal)
            {
                var margins = new Margins { Left = 1, Right = 1, Top = 1, Bottom = 1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
        }
        catch
        {
        }
    }

    private void OnSettingsThemeChanged(string mode)
    {
        ApplyThemeResources(mode);
        PersistUiSettings();
    }

    private void OnSettingsSpeedSizeChanged(long bytes)
    {
        _serverPanel.SetSpeedDownloadBytes(bytes);
        PersistUiSettings();
    }

    private void OnSettingsAlwaysOnTopChanged(bool value)
    {
        Topmost = value;
        PersistUiSettings();
    }

    private void OnSettingsCardsChanged()
    {
        PersistUiSettings();
        ApplyCardLayout();
        ApplyLayout(initial: false, null, null);
    }

    private void OnAutomationSettingsChanged()
    {
        PersistUiSettings();
        _tray?.OnAutomationSettingsChanged();
        RefreshView();
    }

    private void OnTrayHealthResultsChanged()
    {
        if (_windowClosed) return;
        try
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_windowClosed) return;
                _healthStore = ServerHealthStore.Load();
                _serverPanel.UpdateHealth(_healthStore.Records, DateTimeOffset.UtcNow);
                RefreshView();
            }));
        }
        catch
        {
        }
    }

    private void OnTrayScheduledListRefreshed()
    {
        if (_windowClosed) return;
        try
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_windowClosed) return;
                _ = RefreshTargetsAsync();
            }));
        }
        catch
        {
        }
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        StartupTiming.Mark("sourceInit");
        ApplyNativeWindowFrame();
        StartupTiming.Mark("nativeFrame");
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            _hotkeySource = HwndSource.FromHwnd(handle);
            _hotkeySource?.AddHook(WndProc);
        }
        _globalHotkey.Pressed -= ToggleConnectionFromHotkey;
        _globalHotkey.Pressed += ToggleConnectionFromHotkey;
        if (!ApplyHotkeyRegistration(_settingsPanel.Hotkey, out var error))
        {
            AppLog.Warn("PC-8314", "hotkey registration failed: " + error);
        }
        StartupTiming.Mark("hotkey");
        UpdateTaskbarProgress();
        StartupTiming.Mark("taskbar");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_globalHotkey.HandleMessage(msg, wParam)) handled = true;
        return IntPtr.Zero;
    }

    private bool ApplyHotkeyRegistration(string? text, out string error)
    {
        error = "";
        _globalHotkey.Unregister();
        _registeredHotkey = "";
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!HotkeyLogic.TryParse(text, out var spec))
        {
            error = "میانبر معتبر نیست. نمونه درست: Ctrl+Alt+Q";
            return false;
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            error = "پنجره برای ثبت میانبر آماده نیست.";
            return false;
        }
        if (!_globalHotkey.TryRegister(handle, spec))
        {
            error = "ثبت میانبر سراسری ممکن نشد؛ ممکن است برنامه دیگری از آن استفاده کند.";
            return false;
        }
        _registeredHotkey = spec.NormalizedText;
        return true;
    }

    private string? OnSettingsHotkeyChanged(string normalized)
    {
        string previous = _registeredHotkey;
        if (!ApplyHotkeyRegistration(normalized, out var error))
        {
            ApplyHotkeyRegistration(previous, out _);
            return error;
        }
        PersistUiSettings();
        return null;
    }

    private string? OnSettingsStartWithWindowsChanged(bool enabled)
    {
        if (!StartupTaskManager.SetEnabled(enabled, AppPaths.ExePath, out var error))
        {
            AppLog.Warn("PC-8315", "startup task change failed: " + error);
            return "تغییر اجرای خودکار برنامه ممکن نشد.";
        }
        PersistUiSettings();
        return null;
    }

    private void OnSettingsTaskbarProgressChanged(bool value)
    {
        UpdateTaskbarProgress();
        PersistUiSettings();
    }

    private void ToggleConnectionFromHotkey()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ToggleConnectionFromHotkey));
            return;
        }
        switch (_viewModel.State)
        {
            case MiniConnectionState.Connected:
            case MiniConnectionState.IncompleteCleanup:
                _ = DisconnectAsync();
                break;
            case MiniConnectionState.Connecting:
                _ = CancelConnectAsync();
                break;
            case MiniConnectionState.Disconnected:
            case MiniConnectionState.Error:
            case MiniConnectionState.Snoozed:
                _ = ConnectQuickAsync();
                break;
            case MiniConnectionState.NotLoggedIn:
                _tray?.ShowMainWindow();
                OpenLogin();
                break;
        }
    }

    private void UpdateTaskbarProgress()
    {
        if (_taskbarItemInfo is null) return;
        var info = TaskbarProgressLogic.Compute(
            _settingsPanel.TaskbarProgress,
            _healthTesting,
            _serverPanel.HealthProgressPercent,
            _speedTesting,
            _serverPanel.SpeedProgressPercent);
        _taskbarItemInfo.ProgressState = info.Visible ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.None;
        _taskbarItemInfo.ProgressValue = info.Value;
    }

    private void ApplyCardLayout(UiSettings? settings = null)
    {
        if (CardsPanel is null) return;
        var current = settings ?? SettingsStore.Load();
        var order = MiniCardLayout.NormalizeOrder(current.CardOrder);
        var hidden = new HashSet<string>(MiniCardLayout.NormalizeHidden(current.HiddenCards), StringComparer.OrdinalIgnoreCase);
        var cards = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase)
        {
            ["protection"] = ProtectionCard,
            ["server"] = SelectedCard,
            ["recent"] = RecentCard,
            ["usage"] = TrafficCard,
            ["favorites"] = FavoritesCard,
        };
        var ordered = new List<UIElement>();
        foreach (var key in order)
        {
            if (!cards.TryGetValue(key, out var card) || card is null) continue;
            card.Visibility = hidden.Contains(key) ? Visibility.Collapsed : Visibility.Visible;
            ordered.Add(card);
        }
        CardsPanel.Children.Clear();
        foreach (var element in ordered) CardsPanel.Children.Add(element);
        _cardLayoutHeight = MiniCardLayout.ComputeCardsHeight(hidden);
        if (_viewModel is not null)
        {
            _viewModel.SetServerCardVisible(MiniCardLayout.IsVisible("server", hidden));
        }
    }

    private void ApplyLayout(bool initial, double? savedLeft, double? savedTop)
    {
        var spec = MiniHomeLayout.Compute(
            _viewModel.CardsExpanded,
            _viewModel.PanelOpen,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight,
            _cardLayoutHeight);
        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        double? left = initial ? savedLeft : (double.IsFinite(Left) ? Left : null);
        double? top = initial ? savedTop : (double.IsFinite(Top) ? Top : null);
        var bounds = MainLogic.ClampWindowBounds(
            left,
            top,
            spec.Width,
            spec.Height,
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight,
            spec.MinWidth,
            spec.MinHeight,
            spec.Width,
            spec.Height);
        MiniColumn.Width = spec.PanelVisible ? new GridLength(MiniHomeLayout.CardsWidth) : new GridLength(1, GridUnitType.Star);
        PanelColumn.Width = spec.PanelVisible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ResizeMode = spec.CanResize ? ResizeMode.CanResize : ResizeMode.NoResize;
        MinWidth = spec.MinWidth;
        MinHeight = spec.MinHeight;
        MaxWidth = spec.CanResize ? double.PositiveInfinity : spec.Width;
        MaxHeight = spec.CanResize ? double.PositiveInfinity : spec.Height;
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
        TitleText.FontSize = spec.CardsVisible || spec.PanelVisible ? 15 : 13.5;
        UpdateMaximizeGlyph();
    }

    private void RefreshView(bool fast = false)
    {
        var snapshot = _testSnapshot ?? _tray?.GetUiSnapshot() ?? ReadStandaloneSnapshot();
        if (_cancelRequested && !(snapshot.Busy && snapshot.BusyConnecting))
        {
            _cancelRequested = false;
        }
        var now = DateTimeOffset.UtcNow;
        UiSettings settings;
        string? username;
        if (MainLogic.ShouldReloadLocalFiles(fast, _hasRefreshCache, _lastLocalReloadUtc, now, TimeSpan.FromSeconds(5)))
        {
            settings = SettingsStore.Load();
            username = CredentialStore.LoadUsername();
            _refreshSettings = settings;
            _refreshUsername = username;
            _hasRefreshCache = true;
            _lastLocalReloadUtc = now;
        }
        else
        {
            settings = _refreshSettings!;
            username = _refreshUsername;
        }
        var records = HealthRecords;
        var quick = _testQuick ?? MiniHomeService.SelectQuickTarget(_allTargets, records, settings, _displayNames);
        _viewModel.SetSnoozeVisible(settings.ShowSnooze);
        bool loggedIn = _testLoggedIn ?? !string.IsNullOrWhiteSpace(username);
        bool sessionExpired = loggedIn && AccountPanelService.IsSessionExpired(_accountTokenObtainedAtUtc, now);
        var update = new MiniHomeUpdate(
            snapshot.Status,
            snapshot.StatusError,
            loggedIn,
            snapshot.Busy,
            snapshot.BusyConnecting,
            snapshot.Reconnecting,
            snapshot.CleanupRetryPending,
            _cancelRequested,
            snapshot.LastConnectCode,
            snapshot.LastConnectError,
            snapshot.ConnectingTargetName,
            quick,
            ResolveConnectedName(snapshot.Status),
            now,
            sessionExpired,
            snapshot.SnoozeUntilUtc,
            settings.FeatureFlags?.Snooze == true);
        _viewModel.Update(update);
        UpdateWindowIcon(_viewModel.State);
        UpdateSpinner(_viewModel.IsSpinning);
        UpdateCards(snapshot, quick, settings, now);
        _serverPanel.SyncLive(FindConnectedKey(snapshot.Status), snapshot.Busy, loggedIn);
        _serverPanel.SyncSelection(_selectedTarget?.Key ?? "");
        _serverPanel.SetFavorites(settings.Favorites);
        _serverPanel.SetRecent(settings.RecentServers);
        if (_viewModel.PanelOpen && _viewModel.IsServersTab)
        {
            _serverPanel.RefreshTime(now);
        }
        if (!string.Equals(username ?? "", _lastAccountUsername, StringComparison.OrdinalIgnoreCase))
        {
            SyncAccountPanel(now);
        }
        else
        {
            _accountPanel.RefreshExpiry(now);
        }
        if (_viewModel.PanelOpen && _viewModel.IsEventsTab &&
            now - _lastEventsRefreshUtc >= TimeSpan.FromSeconds(3))
        {
            QueueBackgroundEventsRefresh();
        }
    }

    private void UpdateCards(TrayUiSnapshot snapshot, MiniQuickTarget quick, UiSettings settings, DateTimeOffset now)
    {
        var status = snapshot.Status;
        var state = _viewModel.State;
        var records = HealthRecords;
        ServerTarget? connected = status.Connected
            ? _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status))
            : null;
        if (connected is not null)
        {
            string connectedKey = connected.Key;
            if (!string.Equals(_lastConnectedTargetKey, connectedKey, StringComparison.OrdinalIgnoreCase))
            {
                _lastConnectedTargetKey = connectedKey;
                _selectedTarget = connected;
            }
        }
        else
        {
            _lastConnectedTargetKey = "";
        }
        if (_selectedTarget is not null &&
            !_allTargets.Any(t => string.Equals(t.Key, _selectedTarget.Key, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedTarget = null;
        }
        // Row selection is independent of the server card; the card follows the Power target.
        if (_selectedTarget is null && quick.Available)
        {
            _selectedTarget = _allTargets.FirstOrDefault(t =>
                                 string.Equals(t.RegionId, quick.RegionId, StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(t.Server.Ip, quick.ServerIp, StringComparison.OrdinalIgnoreCase)) ??
                             _allTargets.FirstOrDefault(t =>
                                 string.Equals(t.RegionId, quick.RegionId, StringComparison.OrdinalIgnoreCase));
        }
        if (connected is not null)
        {
            var recentKey = MainLogic.FavoriteKey(connected);
            if (MiniHomeCardsService.RecordRecentServer(settings, recentKey))
            {
                SettingsStore.Save(settings);
            }
        }
        var selection = MiniHomeService.SelectServerCard(
            state,
            status,
            _allTargets,
            records,
            settings,
            _displayNames,
            _lastAttemptTarget,
            _serverCardTarget,
            snapshot.ConnectingTargetRegion,
            snapshot.ConnectingTargetIp);
        string cardName = selection.DisplayName;
        if (selection.Target is not null && string.IsNullOrWhiteSpace(cardName))
        {
            cardName = state == MiniConnectionState.Connected
                ? ResolveConnectedName(status)
                : DisplayNameFor(selection.Target);
        }
        var selectedCard = MiniHomeCardsService.BuildSelected(
            selection.Target,
            cardName,
            records,
            now,
            settings,
            selection.Title,
            selection.TitleTone);
        _serverCardTarget = selection.Target;
        if (state == MiniConnectionState.Connected && status.Connected)
        {
            _lastAttemptTarget = null;
        }
        string selectedKey = _selectedTarget?.Key ?? "";
        var recentTargets = MainLogic.ResolveHomeFavoriteTargets(
            _allTargets, settings.RecentServers, MiniHomeCardsService.MaxRecentServers);
        var recentTiles = recentTargets
            .Select(t => MiniHomeCardsService.BuildTile(t, DisplayNameFor(t), records, now, selectedKey))
            .ToList();
        var favoriteSlots = MiniHomeCardsService.BuildFavoriteSlots(
            _allTargets,
            MainLogic.EnsureHomeFavoriteSlots(settings),
            DisplayNameFor,
            records,
            now,
            selectedKey);
        var favoriteTiles = favoriteSlots
            .Where(s => s.Tile is not null)
            .Select(s => s.Tile!)
            .ToList();
        bool connectedNow = status.Connected;
        if (connectedNow)
        {
            _wasConnected = true;
        }
        else if (_wasConnected)
        {
            _wasConnected = false;
            _publicIpFetchedUtc = DateTimeOffset.MinValue;
            _publicIpLastAttemptUtc = DateTimeOffset.MinValue;
            _publicIpRefreshPending = true;
            _ = RefreshPublicIpAsync();
        }
        var (publicIp, vpnIp) = MiniHomeCardsService.SelectIpAddresses(
            _testState ?? StateStore.Load(), connectedNow, _publicIp);
        if (!connectedNow && _trafficActive)
        {
            ResetTraffic();
        }
        var cards = new MiniCardsUpdate(
            selectedCard,
            recentTiles,
            favoriteTiles,
            publicIp,
            connectedNow,
            _rxBytes,
            _txBytes,
            _downloadSpeed,
            _uploadSpeed,
            _trafficSamples,
            connectedNow,
            connectedNow,
            MiniHomeCardsService.BuildProtectionToolTip(),
            vpnIp,
            favoriteSlots);
        _viewModel.UpdateCards(cards);
    }

    private void ResetTraffic()
    {
        _trafficActive = false;
        _rxBytes = 0;
        _txBytes = 0;
        _prevRx = 0;
        _prevTx = 0;
        _lastStatsUtc = null;
        _downloadSpeed = 0;
        _uploadSpeed = 0;
        _trafficSamples = new double[MiniHomeCardsService.TrafficSampleCount];
    }

    private string DisplayNameFor(ServerTarget target)
    {
        if (_displayNames.TryGetValue(target.Key, out var name) && !string.IsNullOrWhiteSpace(name)) return name;
        return ServerNaming.SingleName(target);
    }

    private TrayUiSnapshot ReadStandaloneSnapshot()
    {
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            return new TrayUiSnapshot(status, false, false, false, false, false, 0, "", "", false);
        }
        catch
        {
            return new TrayUiSnapshot(new QuickStatus(), true, false, false, false, false, 0, "", "", false);
        }
    }

    private string ResolveConnectedName(QuickStatus status)
    {
        if (!status.Connected) return "";
        var match = _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status));
        if (match is not null && _displayNames.TryGetValue(match.Key, out var display) && !string.IsNullOrWhiteSpace(display))
        {
            return display;
        }
        var resolved = ServerNaming.ResolveDisplayName(status.Region ?? "", status.ServerIp ?? "", status.ServerCn ?? "");
        if (resolved.Length > 0) return resolved;
        var country = ServerNaming.ResolveCountryName(status.Region ?? "");
        return country.Length > 0 ? country : MainLogic.CleanRegionName(status.Region ?? "");
    }

    private void LoadTargetsFromCache()
    {
        try
        {
            var cached = ServerListCache.TryRead();
            if (cached is null)
            {
                ResetTargets();
                _listFetchedAtUtc = null;
                _listFromCache = false;
                return;
            }
            var regions = PiaApi.ParseServerList(cached.Value.Raw);
            var targets = ServerHealthLogic.Flatten(regions);
            var infos = ServerNaming.Describe(targets);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in infos) names[pair.Key] = pair.Value.DisplayName;
            _allTargets = targets;
            _displayNames = names;
            _nameInfos = new Dictionary<string, ServerNaming.NameInfo>(infos, StringComparer.OrdinalIgnoreCase);
            _listFetchedAtUtc = cached.Value.FetchedAtUtc;
            _listFromCache = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8301", "mini home could not read cached server list: " + ex.GetType().Name);
            ResetTargets();
            _listFetchedAtUtc = null;
            _listFromCache = false;
        }
    }

    private void ResetTargets()
    {
        _allTargets = new List<ServerTarget>();
        _displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _nameInfos = new Dictionary<string, ServerNaming.NameInfo>(StringComparer.OrdinalIgnoreCase);
    }

    private void ReloadLocalState()
    {
        _healthStore = ServerHealthStore.Load();
        LoadTargetsFromCache();
        SyncServerPanelSource(DateTimeOffset.UtcNow, SettingsStore.Load());
    }

    private void SyncServerPanelSource(DateTimeOffset now, UiSettings? settings = null)
    {
        var current = settings ?? SettingsStore.Load();
        _serverPanel.UpdateSource(_allTargets, _displayNames, _nameInfos, _healthStore.Records, now);
        _serverPanel.SetFavorites(current.Favorites);
        _serverPanel.SetRecent(current.RecentServers);
        _serverPanel.SetListMeta(_listFetchedAtUtc, _listFromCache, _listNote);
    }

    private string FindConnectedKey(QuickStatus? status)
    {
        if (status is null || !status.Connected) return "";
        return _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status))?.Key ?? "";
    }

    private ServerTarget? FindTarget(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return _allTargets.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    private ServerTarget? TargetFromSender(object sender)
    {
        return (sender as FrameworkElement)?.DataContext is ServerPanelRow row ? FindTarget(row.TargetKey) : null;
    }

    private async Task RefreshTargetsAsync()
    {
        if (_refreshingTargets) return;
        _refreshingTargets = true;
        _serverPanel.SetRefreshing(true);
        try
        {
            var list = await Task.Run(() => PiaApi.GetServerListAsync());
            var loaded = await Task.Run(() =>
            {
                var targets = ServerHealthLogic.Flatten(list.Regions);
                var infos = ServerNaming.Describe(targets);
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in infos) names[pair.Key] = pair.Value.DisplayName;
                return (Targets: targets, Names: names, Infos: infos);
            });
            _allTargets = loaded.Targets;
            _displayNames = new Dictionary<string, string>(loaded.Names, StringComparer.OrdinalIgnoreCase);
            _nameInfos = new Dictionary<string, ServerNaming.NameInfo>(loaded.Infos, StringComparer.OrdinalIgnoreCase);
            try
            {
                var currentSettings = SettingsStore.Load();
                SettingsStore.MigrateFavorites(currentSettings, _allTargets);
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8308", "mini home favorite migration after refresh failed: " + ex.GetType().Name);
            }
            _listFetchedAtUtc = list.FetchedAtUtc;
            _listFromCache = list.FromCache && !list.UsingFreshCache;
            _listNote = !list.FromCache
                ? "فهرست سرورها بروزرسانی شد."
                : (list.UsingFreshCache
                    ? "فهرست سرورها از نسخه ذخیره شده تازه بارگذاری شد."
                    : "بروزرسانی آنلاین ناموفق بود؛ آخرین نسخه ذخیره شده استفاده شد.");
            SyncServerPanelSource(DateTimeOffset.UtcNow);
            RefreshView();
            if (!string.IsNullOrEmpty(_listNote))
            {
                bool fallback = list.FromCache && !list.UsingFreshCache;
                AppToast.Show("بروزرسانی فهرست سرورها", _listNote,
                    fallback ? ToastTone.Error : ToastTone.Success, 3500);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8302", "mini home server list refresh failed: " + ex.GetType().Name);
            _listNote = _allTargets.Count > 0
                ? "بروزرسانی فهرست سرورها ناموفق بود؛ فهرست قبلی حفظ شد."
                : "بروزرسانی فهرست سرورها ناموفق بود.";
            _serverPanel.SetListMeta(_listFetchedAtUtc, _listFromCache, _listNote);
            AppToast.Show("بروزرسانی فهرست سرورها", _listNote, ToastTone.Warning, 3500);
        }
        finally
        {
            _refreshingTargets = false;
            _serverPanel.SetRefreshing(false);
        }
    }

    private async Task RefreshPublicIpAsync()
    {
        if (_loadingIp || _tray is null) return;
        var snapshot = _tray.GetUiSnapshot();
        if (snapshot.Status.Connected) return;
        var now = DateTimeOffset.UtcNow;
        var interval = TimeSpan.FromSeconds(15);
        if (!_publicIpRefreshPending)
        {
            if (_publicIp.Length > 0 && now - _publicIpFetchedUtc < interval) return;
            if (now - _publicIpLastAttemptUtc < interval) return;
        }
        _publicIpRefreshPending = false;
        _publicIpLastAttemptUtc = now;
        _loadingIp = true;
        try
        {
            var ip = (await ConnectionManager.QueryPublicIpAsync(5000) ?? "").Trim();
            var after = _tray.GetUiSnapshot();
            if (ip.Length > 0 && !after.Status.Connected)
            {
                _publicIp = ip;
                _publicIpFetchedUtc = DateTimeOffset.UtcNow;
            }
        }
        catch
        {
        }
        finally
        {
            _loadingIp = false;
            if (IsLoaded && IsVisible) RefreshView(fast: true);
            if (_publicIpRefreshPending) _ = RefreshPublicIpAsync();
        }
    }

    private async Task RefreshTunnelStatsAsync()
    {
        if (_statsLoading || _tray is null) return;
        var snapshot = _tray.GetUiSnapshot();
        if (!snapshot.Status.Connected) return;
        _statsLoading = true;
        try
        {
            var stats = await TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, 1000);
            if (stats.Available)
            {
                var now = DateTimeOffset.UtcNow;
                UsageStatsTracker.Default.RecordSample(stats, snapshot.Status.StartedAtUtc, now);
                if (_lastStatsUtc.HasValue)
                {
                    var elapsed = now - _lastStatsUtc.Value;
                    _downloadSpeed = MiniHomeCardsService.ComputeTrafficSpeedMbps(_prevRx, stats.RxBytes, elapsed);
                    _uploadSpeed = MiniHomeCardsService.ComputeTrafficSpeedMbps(_prevTx, stats.TxBytes, elapsed);
                    _trafficSamples = MiniHomeCardsService.AppendTrafficSample(_trafficSamples, _downloadSpeed);
                }
                else
                {
                    _downloadSpeed = 0;
                    _uploadSpeed = 0;
                }
                _prevRx = stats.RxBytes;
                _prevTx = stats.TxBytes;
                _rxBytes = stats.RxBytes;
                _txBytes = stats.TxBytes;
                _lastStatsUtc = now;
                _trafficActive = true;
            }
            else
            {
                _downloadSpeed = 0;
                _uploadSpeed = 0;
            }
        }
        catch
        {
        }
        finally
        {
            _statsLoading = false;
            if (IsLoaded && IsVisible) RefreshView(fast: true);
        }
    }

    private async Task ConnectQuickAsync()
    {
        if (_tray is null) return;
        if (_tray.HasActiveSnooze)
        {
            try
            {
                await _tray.ResumeSnoozeAsync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-8303", "snooze resume from mini home failed: " + ex.GetType().Name);
            }
            finally
            {
                RefreshView();
            }
            return;
        }
        _cancelRequested = false;
        RefreshView();
        var settings = SettingsStore.Load();
        var quick = _testQuick ?? MiniHomeService.SelectQuickTarget(_allTargets, HealthRecords, settings, _displayNames);
        var power = MiniHomeService.SelectPowerTarget(_viewModel.State, quick, _lastAttemptTarget);
        if (string.IsNullOrWhiteSpace(power.RegionId))
        {
            RefreshView();
            return;
        }
        ServerTarget? attempted = null;
        if (_viewModel.State == MiniConnectionState.Error && _lastAttemptTarget is not null &&
            string.Equals(_lastAttemptTarget.RegionId, power.RegionId, StringComparison.OrdinalIgnoreCase))
        {
            attempted = _lastAttemptTarget;
        }
        else
        {
            attempted = _allTargets.FirstOrDefault(t =>
                            string.Equals(t.RegionId, power.RegionId, StringComparison.OrdinalIgnoreCase) &&
                            (string.IsNullOrWhiteSpace(power.ServerIp) ||
                             string.Equals(t.Server.Ip, power.ServerIp, StringComparison.OrdinalIgnoreCase))) ??
                        _allTargets.FirstOrDefault(t =>
                            string.Equals(t.RegionId, power.RegionId, StringComparison.OrdinalIgnoreCase));
        }
        if (attempted is not null) _lastAttemptTarget = attempted;
        try
        {
            await _tray.ConnectWithUiAsync(power.RegionId, string.IsNullOrWhiteSpace(power.ServerIp) ? null : power.ServerIp);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8303", "mini home quick connect failed: " + ex.GetType().Name);
        }
        finally
        {
            RefreshView();
        }
    }

    private async Task CancelConnectAsync()
    {
        if (_tray is null || _cancelRequested) return;
        _cancelRequested = true;
        RefreshView();
        try
        {
            await _tray.CancelConnectingAsync();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8304", "mini home cancel connect failed: " + ex.GetType().Name);
        }
        finally
        {
            _cancelRequested = false;
            RefreshView();
        }
    }

    private async Task DisconnectAsync()
    {
        if (_tray is null) return;
        try
        {
            await _tray.DisconnectWithUiAsync();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8305", "mini home disconnect failed: " + ex.GetType().Name);
        }
        finally
        {
            RefreshView();
        }
    }

    private async void SnoozeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_tray is null) return;
        var snapshot = _tray.GetUiSnapshot();
        if (snapshot.Busy || snapshot.Reconnecting || !snapshot.Status.Connected) return;
        var settings = SettingsStore.Load();
        if (settings.FeatureFlags?.Snooze != true) return;
        int? minutes = AppDialog.PickSnoozeMinutes(this);
        if (!minutes.HasValue) return;
        try
        {
            await _tray.StartSnoozeAsync(minutes.Value);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-4103", "snooze start failed: " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            RefreshView();
        }
    }

    private async void ServerTile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MiniServerTile tile) return;
        var target = _allTargets.FirstOrDefault(t =>
            string.Equals(t.RegionId, tile.RegionId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Ip, tile.ServerIp, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Cn, tile.ServerCn, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;
        await ConnectToTargetAsync(target);
    }

    private static MiniFavoriteSlot? FavoriteSlotFrom(object sender)
    {
        return (sender as FrameworkElement)?.DataContext as MiniFavoriteSlot;
    }

    private async void FavoriteSlot_Click(object sender, RoutedEventArgs e)
    {
        if (_favoriteSlotDragOccurred)
        {
            _favoriteSlotDragOccurred = false;
            return;
        }
        var slot = FavoriteSlotFrom(sender);
        if (slot is null) return;
        if (slot.IsEmpty || !slot.IsAvailable)
        {
            OpenFavoriteSlotPicker(slot.Index);
            return;
        }
        var target = _allTargets.FirstOrDefault(t =>
            string.Equals(t.RegionId, slot.RegionId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Ip, slot.ServerIp, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Cn, slot.ServerCn, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;
        await ConnectToTargetAsync(target);
    }

    private void FavoriteSlot_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _favoriteSlotDragOccurred = false;
        _favoriteSlotDragFrom = -1;
        if (FavoriteSlotFrom(sender) is not { IsEmpty: false } slot) return;
        _favoriteSlotDragFrom = slot.Index;
        _favoriteSlotDragStart = e.GetPosition(this);
    }

    private void FavoriteSlot_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _favoriteSlotDragFrom < 0) return;
        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _favoriteSlotDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _favoriteSlotDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }
        int from = _favoriteSlotDragFrom;
        _favoriteSlotDragFrom = -1;
        _favoriteSlotDragOccurred = true;
        if (sender is DependencyObject source)
        {
            DragDrop.DoDragDrop(source, new DataObject(FavoriteSlotDragFormat, from), DragDropEffects.Move);
        }
    }

    private void FavoriteSlot_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(FavoriteSlotDragFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void FavoriteSlot_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(FavoriteSlotDragFormat)) return;
        if (e.Data.GetData(FavoriteSlotDragFormat) is not int from) return;
        var slot = FavoriteSlotFrom(sender);
        if (slot is null) return;
        try
        {
            var settings = SettingsStore.Load();
            if (MainLogic.MoveHomeFavoriteSlot(settings, from, slot.Index))
            {
                SettingsStore.Save(settings);
                RefreshView();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8307", "home favorite slot reorder failed: " + ex.GetType().Name);
        }
        _favoriteSlotDragOccurred = true;
        e.Handled = true;
    }

    private void FavoriteSlot_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var slot = FavoriteSlotFrom(sender);
        if (slot is null) return;
        var menu = new ContextMenu
        {
            FlowDirection = FlowDirection.RightToLeft,
            PlacementTarget = sender as UIElement,
            Placement = PlacementMode.MousePoint,
            Style = TryFindResource("CompactContextMenuStyle") as Style ?? FindResource(typeof(ContextMenu)) as Style,
        };
        menu.Items.Add(BuildRowMenuItem("جایگزینی", () => OpenFavoriteSlotPicker(slot.Index)));
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OpenFavoriteSlotPicker(int slotIndex)
    {
        try
        {
            var settings = SettingsStore.Load();
            var choices = MiniHomeCardsService.BuildFavoriteChoices(
                _allTargets,
                settings.Favorites,
                DisplayNameFor,
                _healthStore.Records,
                DateTimeOffset.UtcNow);
            if (choices.Count == 0)
            {
                AppToast.Show("هشدار", "هنوز سروری را به علاقه مندی ها اضافه نکرده اید.", ToastTone.Warning, 2600);
                return;
            }
            var picked = AppDialog.PickFavorite(this, "جایگزینی جایگاه علاقه مندی", choices);
            if (picked is null) return;
            var fresh = SettingsStore.Load();
            if (!MainLogic.SetHomeFavoriteSlot(fresh, slotIndex, picked.Key)) return;
            SettingsStore.Save(fresh);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8307", "home favorite slot picker failed: " + ex.GetType().Name);
        }
    }

    private async Task ConnectToTargetAsync(ServerTarget target)
    {
        if (_tray is null) return;
        try
        {
            var snapshot = _tray.GetUiSnapshot();
            if (snapshot.Busy || snapshot.Reconnecting) return;
            if (string.IsNullOrEmpty(CredentialStore.LoadUsername()))
            {
                OpenLogin();
                return;
            }
            if (snapshot.Status.Connected && MainLogic.MatchesConnectedServer(target, snapshot.Status))
            {
                RefreshView();
                return;
            }
            if (snapshot.Status.Connected)
            {
                bool go = AppDialog.Confirm(
                    this,
                    "تغییر سرور",
                    "اتصال فعلی قطع و به سرور جدید وصل شود؟",
                    defaultYes: false,
                    yesText: "قطع و اتصال",
                    noText: "انصراف");
                if (!go) return;
                await _tray.DisconnectWithUiAsync();
            }
            _cancelRequested = false;
            _lastAttemptTarget = target;
            RefreshView();
            await _tray.ConnectWithUiAsync(target.RegionId, target.Server.Ip);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8306", "mini home server connect failed: " + ex.GetType().Name);
        }
        finally
        {
            RefreshView();
        }
    }

    private void ServerRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ServerPanelRow row || !row.IsServer) return;
        ServerList.Focus();
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        if (shift)
        {
            _serverPanel.SelectRangeTo(row.TargetKey, addToExisting: ctrl);
            ScrollSelectedRowIntoView();
            e.Handled = true;
            return;
        }
        if (ctrl)
        {
            _serverPanel.ToggleSpeedSelection(row.TargetKey);
            ScrollSelectedRowIntoView();
            e.Handled = true;
            return;
        }
        _serverPanel.SelectTarget(row.TargetKey);
        ScrollSelectedRowIntoView();
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            var target = FindTarget(row.TargetKey);
            if (target is not null) _ = ConnectToTargetAsync(target);
        }
    }

    private void ServerList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_viewModel.PanelOpen || !_viewModel.IsServersTab) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        bool handled = true;
        switch (e.Key)
        {
            case Key.A when ctrl:
                _serverPanel.SelectAllFiltered();
                break;
            case Key.Down:
                if (ctrl) _serverPanel.MoveActiveBy(1, extendRange: false, keepMultiSelection: true);
                else _serverPanel.MoveActiveBy(1, extendRange: shift);
                break;
            case Key.Up:
                if (ctrl) _serverPanel.MoveActiveBy(-1, extendRange: false, keepMultiSelection: true);
                else _serverPanel.MoveActiveBy(-1, extendRange: shift);
                break;
            case Key.Home:
                _serverPanel.MoveActiveToEdge(toEnd: false, extendRange: shift);
                break;
            case Key.End:
                _serverPanel.MoveActiveToEdge(toEnd: true, extendRange: shift);
                break;
            case Key.PageDown:
                _serverPanel.MoveActiveByPage(1, shift, GetServerPageSize());
                break;
            case Key.PageUp:
                _serverPanel.MoveActiveByPage(-1, shift, GetServerPageSize());
                break;
            case Key.Space:
                _serverPanel.ToggleActiveSpeedSelection();
                break;
            case Key.Escape:
                _serverPanel.ClearSpeedSelection();
                break;
            default:
                handled = false;
                break;
        }
        if (!handled) return;
        e.Handled = true;
        ScrollSelectedRowIntoView();
    }

    private int GetServerPageSize()
    {
        double height = ServerList is not null ? ServerList.ActualHeight : 0;
        return Math.Max(1, (int)Math.Floor(Math.Max(40, height) / 40.0));
    }

    private void ScrollSelectedRowIntoView()
    {
        string key = _serverPanel.SelectedTargetKey;
        if (string.IsNullOrEmpty(key) || ServerList is null) return;
        foreach (var row in _serverPanel.Rows)
        {
            if (row.IsServer && string.Equals(row.TargetKey, key, StringComparison.OrdinalIgnoreCase))
            {
                ServerList.ScrollIntoView(row);
                return;
            }
        }
    }

    private async void ServerRowConnect_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetFromSender(sender);
        if (target is null) return;
        _serverPanel.SelectTarget(target.Key);
        await ConnectToTargetAsync(target);
    }

    private void ServerRowFavorite_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetFromSender(sender);
        if (target is null) return;
        ToggleFavoriteTarget(target);
    }

    private void ToggleFavoriteTarget(ServerTarget target)
    {
        try
        {
            var settings = SettingsStore.Load();
            MainLogic.ToggleFavorite(settings, target);
            SettingsStore.Save(settings);
            _serverPanel.SetFavorites(settings.Favorites);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8307", "mini home favorite toggle failed: " + ex.GetType().Name);
        }
    }

    private void ServerRow_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ServerPanelRow row) return;
        var target = FindTarget(row.TargetKey);
        if (target is null) return;
        var menu = new ContextMenu
        {
            FlowDirection = FlowDirection.RightToLeft,
            PlacementTarget = element,
            Placement = PlacementMode.MousePoint,
            Style = FindResource(typeof(ContextMenu)) as Style,
        };
        menu.Items.Add(BuildRowMenuItem("کپی IP سرور", () => CopyServerText(target.Server.Ip, "آدرس سرور کپی شد.")));
        menu.Items.Add(BuildRowMenuItem("کپی نام سرور", () => CopyServerText(DisplayNameFor(target), "نام سرور کپی شد.")));
        menu.Items.Add(new Separator { Style = FindResource(typeof(Separator)) as Style });
        menu.Items.Add(BuildRowMenuItem("اتصال به این سرور", () => _ = ConnectToTargetAsync(target)));
        menu.Items.Add(BuildRowMenuItem(row.IsFavorite ? "حذف از علاقه مندی ها" : "افزودن به علاقه مندی ها", () => ToggleFavoriteTarget(target)));
        element.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private MenuItem BuildRowMenuItem(string header, Action action)
    {
        var item = new MenuItem
        {
            Header = header,
            Style = FindResource(typeof(MenuItem)) as Style,
        };
        item.Click += (_, _) => action();
        return item;
    }

    private void CopyServerText(string text, string message)
    {
        try
        {
            Clipboard.SetText(text);
            AppToast.Show("کپی شد", message, ToastTone.Success, 2200);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8306", "copy server text failed: " + ex.GetType().Name);
        }
    }

    private async void ServerCompare_Click(object sender, RoutedEventArgs e)
    {
        var rows = ServerComparisonLogic.BuildRows(
            _allTargets,
            HealthRecords,
            DisplayNameFor);
        var action = AppDialog.ShowServerComparison(this, rows);
        if (action == ServerComparisonAction.ConnectBest)
        {
            var best = ServerComparisonLogic.Best(rows);
            if (best is null) return;
            var target = _allTargets.FirstOrDefault(t => string.Equals(t.Key, best.Key, StringComparison.OrdinalIgnoreCase));
            if (target is not null) await ConnectToTargetAsync(target);
        }
        else if (action == ServerComparisonAction.RunDefaultTest)
        {
            await RunHealthDefaultAsync();
        }
    }

    private async void ServerRowPing_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetFromSender(sender);
        if (target is null) return;
        _serverPanel.SelectTarget(target.Key);
        await RunHealthTestsAsync(new List<ServerTarget> { target }, "تست پینگ " + DisplayNameFor(target));
    }

    private async void ServerRowSpeed_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetFromSender(sender);
        if (target is null) return;
        _serverPanel.SelectTarget(target.Key);
        await RunSpeedTestsAsync(new List<ServerTarget> { target });
    }

    private void CountryGroup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ServerPanelRow row || !row.IsGroup) return;
        _serverPanel.ToggleCountry(row.CountryCode);
    }

    private void CountryPickerPopup_Closed(object? sender, EventArgs e)
    {
        if (_serverPanel.CountryPickerOpen) _serverPanel.CloseCountryPicker();
    }

    private void CountryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingCountrySelection) return;
        if (sender is not ListBox list || list.SelectedItem is not ServerPanelCountryOption option) return;
        _serverPanel.SetCountry(option.Code);
        _serverPanel.CloseCountryPicker();
        _syncingCountrySelection = true;
        try
        {
            list.SelectedIndex = -1;
        }
        finally
        {
            _syncingCountrySelection = false;
        }
    }

    private void SpeedSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!long.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) || mb <= 0) return;
        _serverPanel.SetSpeedSizeMb(mb);
        _settingsPanel.SyncSpeedDownloadBytes(_serverPanel.SpeedDownloadBytes);
        PersistUiSettings();
    }

    private void PersistUiSettings()
    {
        try
        {
            var settings = SettingsStore.Load();
            _serverPanel.SaveTo(settings);
            _settingsPanel.SaveTo(settings);
            SettingsStore.Save(settings);
        }
        catch
        {
            // settings persistence is best effort
        }
    }

    private void SyncAccountPanel(DateTimeOffset now)
    {
        string? username = CredentialStore.LoadUsername();
        _lastAccountUsername = username ?? "";
        DateTimeOffset? obtained = string.IsNullOrWhiteSpace(username) ? null : TokenStore.TryGetObtainedAtUtc(username);
        _accountTokenObtainedAtUtc = obtained;
        _accountPanel.SyncLogin(username ?? "", obtained, now);
    }

    private void RefreshEventsPanel(bool resetPage = false)
    {
        var events = ImportantEvents.LoadRecent(null, 150);
        ApplyEventsUpdate(events, resetPage);
    }

    private void ApplyEventsUpdate(IEnumerable<ImportantEvent> events, bool resetPage)
    {
        var scroll = FindScrollViewer(EventsList);
        double offset = scroll?.VerticalOffset ?? 0;
        bool nearTop = offset <= 1.0;
        bool changed = _eventsPanel.UpdateEvents(events, resetPage);
        if (scroll is not null)
        {
            if (resetPage)
            {
                scroll.ScrollToVerticalOffset(0);
            }
            else if (changed && !nearTop)
            {
                EventsList.UpdateLayout();
                scroll.ScrollToVerticalOffset(offset);
            }
        }
        _lastEventsRefreshUtc = DateTimeOffset.UtcNow;
    }

    private void QueueBackgroundEventsRefresh()
    {
        if (_eventsRefreshPending) return;
        _eventsRefreshPending = true;
        _lastEventsRefreshUtc = DateTimeOffset.UtcNow;
        _ = Task.Run(() =>
        {
            List<ImportantEvent> events;
            try
            {
                events = ImportantEvents.LoadRecent(null, 150);
            }
            catch
            {
                events = new List<ImportantEvent>();
            }
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _eventsRefreshPending = false;
                    if (_windowClosed || !_viewModel.PanelOpen || !_viewModel.IsEventsTab) return;
                    ApplyEventsUpdate(events, resetPage: false);
                }));
            }
            catch
            {
                _eventsRefreshPending = false;
            }
        });
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject? root)
    {
        if (root is null) return null;
        if (root is ScrollViewer scroll) return scroll;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }

    private async void AccountLogin_Click(object sender, RoutedEventArgs e)
    {
        if (_accountPanel.IsBusy) return;
        string user = _accountPanel.UsernameInput.Trim();
        string pass = AccountPasswordBox.Password;
        if (!AccountPanelService.HasCredentials(user, pass))
        {
            _accountPanel.SetMessage(AccountPanelService.MissingCredentialsMessage, StatusTone.Error);
            return;
        }
        _accountPanel.SetBusy(true);
        _accountPanel.SetMessage(AccountPanelService.LoggingInMessage, StatusTone.Muted);
        try
        {
            await PiaSession.GetTokenAsync(user, pass, forceRefresh: true);
            CredentialStore.Save(user, pass);
            AccountPasswordBox.Clear();
            AppLog.Info("PC-1000", "login succeeded");
            _accountPanel.SetMessage(AccountPanelService.LoginSuccessMessage, StatusTone.Success);
        }
        catch (PiaStepException ex)
        {
            AppLog.Error("PC-2003", "login failed: " + ex.Message);
            _accountPanel.SetMessage(UserMessages.LoginFailure(ex), StatusTone.Error);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8100", "login failed: " + ex.GetType().Name + ": " + ex.Message);
            _accountPanel.SetMessage(AccountPanelService.LoginGenericFailureMessage, StatusTone.Error);
        }
        finally
        {
            _accountPanel.SetBusy(false);
            SyncAccountPanel(DateTimeOffset.UtcNow);
            RefreshView();
        }
    }

    private void AccountSession_Click(object sender, RoutedEventArgs e)
    {
        if (_accountPanel.IsBusy) return;
        var session = PiaClientSession.TryRead(null, out var error);
        if (session is null)
        {
            AppLog.Warn("PC-1002", "PIA client session import failed: " + error);
            _accountPanel.SetMessage("ورود با نشست PIA ناموفق بود: " + UserMessages.SessionImportError(error), StatusTone.Error);
            return;
        }
        try
        {
            TokenStore.Save(session.Username, session.Token);
            CredentialStore.SaveSession(session.Username);
            AccountPasswordBox.Clear();
            _accountPanel.UsernameInput = session.Username;
            AppLog.Info("PC-1000", "PIA client session imported");
            SyncAccountPanel(DateTimeOffset.UtcNow);
            _accountPanel.SetMessage(AccountPanelService.SessionSuccessMessage, StatusTone.Success);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8101", "saving PIA client session failed: " + ex.GetType().Name + ": " + ex.Message);
            _accountPanel.SetMessage("ذخیره نشست PIA ناموفق بود.", StatusTone.Error);
        }
    }

    private async void AccountRenew_Click(object sender, RoutedEventArgs e)
    {
        if (_accountPanel.IsBusy || !_accountPanel.IsLoggedIn) return;
        var credentials = CredentialStore.Load();
        if (credentials is null)
        {
            SyncAccountPanel(DateTimeOffset.UtcNow);
            return;
        }
        _accountPanel.SetBusy(true);
        _accountPanel.SetMessage(AccountPanelService.RenewBusyMessage, StatusTone.Muted);
        try
        {
            var result = await SessionRenewalService.RenewCoordinatedAsync(
                credentials,
                _ => PiaClientSession.TryRead(null, out _),
                (user, token) => { TokenStore.Save(user, token); return true; },
                user => { CredentialStore.SaveSession(user); return true; },
                (user, pass) => PiaSession.GetTokenAsync(user, pass, forceRefresh: true),
                waitForGate: true,
                operationMutexTimeoutMs: SessionRenewalService.ManualMutexTimeoutMs);
            switch (result.Outcome)
            {
                case SessionRenewalOutcome.Renewed:
                    AppLog.Info("PC-2010", result.Plan == AccountPanelService.AccountRenewalPlan.ClientSession
                        ? "token refreshed from PIA client session"
                        : "token refreshed");
                    _accountPanel.SetMessage(AccountPanelService.RenewSuccessMessage, StatusTone.Success);
                    break;
                case SessionRenewalOutcome.NeedsGuidance:
                    _accountPanel.SetMessage(result.GuidanceMessage, StatusTone.Accent);
                    break;
                case SessionRenewalOutcome.Busy:
                    _accountPanel.SetMessage(AccountPanelService.RenewBusyOtherOperationMessage, StatusTone.Accent);
                    break;
                case SessionRenewalOutcome.Skipped:
                    SyncAccountPanel(DateTimeOffset.UtcNow);
                    break;
                default:
                    if (result.Error is PiaStepException step)
                    {
                        AppLog.Error("PC-2003", "session renew failed: " + step.Message + (step.RateLimited ? " (rate limited)" : ""));
                        _accountPanel.SetMessage(AccountPanelService.RenewFailureMessage + " " + UserMessages.LoginFailure(step), StatusTone.Error);
                    }
                    else
                    {
                        AppLog.Error("PC-8100", "session renew failed: " + result.ErrorCode);
                        _accountPanel.SetMessage(AccountPanelService.RenewFailureMessage, StatusTone.Error);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8100", "session renew failed: " + ex.GetType().Name);
            _accountPanel.SetMessage(AccountPanelService.RenewFailureMessage, StatusTone.Error);
        }
        finally
        {
            _accountPanel.SetBusy(false);
            SyncAccountPanel(DateTimeOffset.UtcNow);
            RefreshView();
        }
    }

    /// <summary>
    /// Silent background renewal: runs after the window is shown and then hourly. It only renews a
    /// missing or older-than-18h token, backs off on HTTP 429, and shares the renewal logic with
    /// the manual button. Tokens and passwords are never written to the log.
    /// </summary>
    private async Task RunAutoTokenRenewalAsync()
    {
        if (_windowClosed) return;
        TimeSpan next = TokenRenewalPolicy.HourlyInterval;
        try
        {
            string? username = CredentialStore.LoadUsername();
            if (string.IsNullOrWhiteSpace(username)) return;
            var now = DateTimeOffset.UtcNow;
            var obtained = TokenStore.TryGetObtainedAtUtc(username);
            if (!TokenRenewalPolicy.NeedsAutoRenew(obtained, now)) return;
            var credentials = CredentialStore.Load();
            if (credentials is null || string.IsNullOrWhiteSpace(credentials.Username)) return;
            var result = await SessionRenewalService.RenewCoordinatedAsync(
                credentials,
                _ => PiaClientSession.TryRead(null, out _),
                (user, token) => { TokenStore.Save(user, token); return true; },
                user => { CredentialStore.SaveSession(user); return true; },
                (user, pass) => PiaSession.GetTokenAsync(user, pass, forceRefresh: true),
                waitForGate: false,
                operationMutexTimeoutMs: SessionRenewalService.AutoMutexTimeoutMs);
            switch (result.Outcome)
            {
                case SessionRenewalOutcome.Renewed:
                    _autoRenewRateLimitFailures = 0;
                    AppLog.Info("PC-2010", result.Plan == AccountPanelService.AccountRenewalPlan.ClientSession
                        ? "auto token renewal succeeded from PIA client session"
                        : "auto token renewal succeeded");
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_windowClosed || _accountPanel.IsBusy) return;
                        SyncAccountPanel(DateTimeOffset.UtcNow);
                        RefreshView();
                    });
                    break;
                case SessionRenewalOutcome.NeedsGuidance:
                    _autoRenewRateLimitFailures = 0;
                    AppLog.Info("PC-2010", "auto token renewal skipped: no stored password and no usable PIA client session");
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_windowClosed || _accountPanel.IsBusy) return;
                        _accountPanel.SetMessage(result.GuidanceMessage, StatusTone.Accent);
                    });
                    break;
                case SessionRenewalOutcome.RateLimited:
                    _autoRenewRateLimitFailures = Math.Min(_autoRenewRateLimitFailures + 1, 100);
                    next = TokenRenewalPolicy.NextInterval(rateLimited: true, _autoRenewRateLimitFailures);
                    AppLog.Warn("PC-2010", "auto token renewal rate limited (attempt " +
                                           _autoRenewRateLimitFailures.ToString(CultureInfo.InvariantCulture) +
                                           "); next retry in " + ((int)next.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min");
                    break;
                case SessionRenewalOutcome.Busy:
                    next = TokenRenewalPolicy.BusyRetryDelay;
                    AppLog.Info("PC-2010", "auto token renewal deferred: another operation is in progress");
                    break;
                case SessionRenewalOutcome.Failed:
                    _autoRenewRateLimitFailures = 0;
                    AppLog.Warn("PC-2010", "auto token renewal failed (" + result.ErrorCode + ")");
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-2010", "auto token renewal failed: " + ex.GetType().Name);
        }
        finally
        {
            if (!_windowClosed)
            {
                _autoRenewTimer.Interval = next;
                _autoRenewTimer.Start();
            }
        }
    }

    private void AccountLogout_Click(object sender, RoutedEventArgs e)
    {
        if (_accountPanel.IsBusy) return;
        bool confirmed = AppDialog.Confirm(
            this,
            "خروج از حساب",
            "از حساب کاربری خارج می شوید؟ برای اتصال دوباره باید نام کاربری و رمز عبور را وارد کنید.",
            defaultYes: false,
            yesText: "خروج از حساب",
            noText: "انصراف",
            danger: true);
        if (!confirmed) return;
        try
        {
            CredentialStore.Clear();
            TokenStore.Delete();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-1004", "logout failed: " + ex.GetType().Name + ": " + ex.Message);
        }
        AccountPasswordBox.Clear();
        AppLog.Info("PC-1000", "logged out");
        SyncAccountPanel(DateTimeOffset.UtcNow);
        _accountPanel.SetMessage(AccountPanelService.LogoutSuccessMessage, StatusTone.Muted);
        RefreshView();
    }

    private void AccountSubscription_Click(object sender, RoutedEventArgs e)
    {
        string url = AccountPanelService.SubscriptionUrl;
        if (!AccountPanelService.IsOfficialSubscriptionUrl(url))
        {
            _accountPanel.ShowSubscriptionLinkFailed();
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            AppLog.Info("PC-8319", "official PIA account page opened");
            _accountPanel.SetMessage(AccountPanelService.SubscriptionOpenedMessage, StatusTone.Muted);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8319", "opening the PIA account page failed: " + ex.GetType().Name);
            _accountPanel.ShowSubscriptionLinkFailed();
        }
    }

    private void FeatureRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SettingsFeatureRow row)
        {
            _settingsPanel.ShowFeatureUnavailable(row);
        }
    }

    private void SettingsTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!int.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) return;
        if (!Enum.IsDefined(typeof(SettingsPageTab), index)) return;
        var tab = (SettingsPageTab)index;
        ClearLayoutHint();
        _settingsPanel.SelectTab(tab);
        if (tab == SettingsPageTab.Usage) _settingsPanel.RefreshUsage(DateTimeOffset.UtcNow);
        if (tab == SettingsPageTab.General) _settingsPanel.RefreshExitChoice();
    }

    private void SettingsUsageRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!int.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) return;
        if (!Enum.IsDefined(typeof(UsageReportRange), index)) return;
        _settingsPanel.SetUsageRange((UsageReportRange)index, DateTimeOffset.UtcNow);
    }

    private void SettingsResetUsage_Click(object sender, RoutedEventArgs e)
    {
        bool confirmed = AppDialog.Confirm(
            this,
            "بازنشانی آمار مصرف",
            SettingsPanelViewModel.UsageResetConfirmMessage,
            defaultYes: false,
            yesText: "بازنشانی آمار",
            noText: "انصراف",
            danger: true);
        if (!confirmed) return;
        bool deleted = _settingsPanel.ResetUsage();
        _settingsPanel.SetNote(
            deleted ? SettingsPanelViewModel.UsageResetDoneMessage : SettingsPanelViewModel.UsageResetEmptyMessage,
            StatusTone.Muted);
    }

    private void SettingsSpeedSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!long.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) || mb <= 0) return;
        _settingsPanel.SetSpeedSizeMb(mb);
    }

    private void SettingsAlwaysOnTop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetAlwaysOnTop(box.IsChecked == true);
    }

    private void SettingsTaskbarProgress_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetTaskbarProgress(box.IsChecked == true);
    }

    private void SettingsStartWithWindows_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetStartWithWindows(box.IsChecked == true);
    }

    private void SettingsStartInTray_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetStartInTray(box.IsChecked == true);
    }

    private void SettingsCloseToTray_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetCloseToTray(box.IsChecked == true);
    }

    private void SettingsTrayClickWindow_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanel.SetTrayClickAction("window");
    }

    private void SettingsTrayClickToggle_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanel.SetTrayClickAction("toggle");
    }

    private void SettingsNotifications_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetNotificationsEnabled(box.IsChecked == true);
    }

    private void SettingsNotificationSound_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetNotificationSound(box.IsChecked == true);
    }

    private void SettingsShowSnooze_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetShowSnooze(box.IsChecked == true);
    }

    private void SettingsAutoConnect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetAutoConnectOnLaunch(box.IsChecked == true);
    }

    private void SettingsSnoozeFeature_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetSnoozeFeature(box.IsChecked == true);
    }

    private void SettingsScheduledRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        _settingsPanel.SetScheduledRefresh(box.IsChecked == true);
    }

    private void SettingsScheduledListHours_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!int.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours)) return;
        _settingsPanel.SetScheduledListRefreshHours(hours);
    }

    private void SettingsScheduledHealthHours_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        if (!int.TryParse(button.CommandParameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours)) return;
        _settingsPanel.SetScheduledHealthTestHours(hours);
    }

    private void SettingsApplyHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsHotkeyBox is null) return;
        _settingsPanel.ApplyHotkey(SettingsHotkeyBox.Text);
        SettingsHotkeyBox.Text = _settingsPanel.Hotkey;
    }

    private void SettingsResetExitChoice_Click(object sender, RoutedEventArgs e)
    {
        var settings = SettingsStore.Load();
        settings.ExitChoice = TrayLogic.ExitChoiceAsk;
        SettingsStore.Save(settings);
        _settingsPanel.ResetExitChoice();
        _settingsPanel.SetNote("انتخاب خروج بازنشانی شد؛ دفعه بعد دوباره پرسیده می شود.", StatusTone.Muted);
    }


    private void SettingsCardMoveUp_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SettingsCardRow row) return;
        _settingsPanel.MoveCard(row.Key, -1);
    }

    private void SettingsCardMoveDown_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SettingsCardRow row) return;
        _settingsPanel.MoveCard(row.Key, 1);
    }

    private void SettingsCardVisible_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || box.DataContext is not SettingsCardRow row) return;
        _settingsPanel.SetCardVisible(row.Key, box.IsChecked == true);
    }

    private void SettingsResetCards_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanel.ResetCards();
    }

    private void SettingsOpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDir, UseShellExecute = true });
            _settingsPanel.SetNote("پوشه داده باز شد.", StatusTone.Muted);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8308", "opening data folder failed: " + ex.GetType().Name);
            _settingsPanel.SetNote("باز کردن پوشه داده ممکن نشد.", StatusTone.Error);
        }
    }

    private void SettingsBackup_Click(object sender, RoutedEventArgs e)
    {
        var settings = SettingsStore.Load();
        _serverPanel.SaveTo(settings);
        _settingsPanel.SaveTo(settings);
        var dialog = new SaveFileDialog
        {
            Title = _settingsPanel.BackupDialogTitle,
            Filter = "JSON|*.json",
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = DataMaintenanceService.BuildBackupFileName(DateTimeOffset.Now),
        };
        try
        {
            if (Directory.Exists(AppPaths.DataDir)) dialog.InitialDirectory = AppPaths.DataDir;
        }
        catch
        {
        }
        if (dialog.ShowDialog(this) != true) return;
        if (DataMaintenanceService.WriteBackupFile(settings, dialog.FileName, out var error))
        {
            _settingsPanel.SetNote(SettingsPanelViewModel.BackupSavedMessage, StatusTone.Muted);
        }
        else
        {
            AppLog.Warn("PC-8310", "backup failed: " + error);
            _settingsPanel.SetNote(SettingsPanelViewModel.BackupFailedMessage, StatusTone.Error);
        }
    }

    private void SettingsRestore_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = _settingsPanel.RestoreDialogTitle,
            Filter = "JSON|*.json",
            CheckFileExists = true,
            Multiselect = false,
        };
        try
        {
            if (Directory.Exists(AppPaths.DataDir)) dialog.InitialDirectory = AppPaths.DataDir;
        }
        catch
        {
        }
        if (dialog.ShowDialog(this) != true) return;
        if (!DataMaintenanceService.TryReadBackupFile(dialog.FileName, out var parsed))
        {
            _settingsPanel.SetNote(
                string.IsNullOrWhiteSpace(parsed.Error) ? SettingsPanelViewModel.RestoreFailedMessage : parsed.Error,
                StatusTone.Error);
            return;
        }
        bool confirmed = AppDialog.Confirm(
            this,
            "بازیابی پشتیبان",
            SettingsPanelViewModel.RestoreConfirmMessage,
            defaultYes: false,
            yesText: "بازیابی",
            noText: "انصراف");
        if (!confirmed) return;
        try
        {
            var restored = parsed.Settings ?? new UiSettings();
            SettingsStore.Save(restored);
            ApplySettingsToWindow(restored);
            _serverPanel.SetFavorites(restored.Favorites);
            _serverPanel.SetRecent(restored.RecentServers);
            SyncServerPanelSource(DateTimeOffset.UtcNow, restored);
            RefreshView();
            _settingsPanel.SetNote(SettingsPanelViewModel.RestoreDoneMessage, StatusTone.Muted);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8311", "restore failed: " + ex.GetType().Name);
            _settingsPanel.SetNote(SettingsPanelViewModel.RestoreFailedMessage, StatusTone.Error);
        }
    }

    private void SettingsResetData_Click(object sender, RoutedEventArgs e)
    {
        bool confirmed = AppDialog.Confirm(
            this,
            "بازنشانی تنظیمات و داده ها",
            SettingsPanelViewModel.ResetConfirmMessage,
            defaultYes: false,
            yesText: "بازنشانی",
            noText: "انصراف",
            danger: true);
        if (!confirmed) return;
        var result = DataMaintenanceService.ResetData(DataFilePaths.Default);
        if (!result.Ok)
        {
            AppLog.Warn("PC-8313", "reset data failed: " + result.Error);
            _settingsPanel.SetNote(SettingsPanelViewModel.ResetFailedMessage, StatusTone.Error);
            return;
        }
        try
        {
            var defaults = SettingsStore.Load();
            ApplySettingsToWindow(defaults);
            _serverPanel.SetFavorites(defaults.Favorites);
            _serverPanel.SetRecent(defaults.RecentServers);
            _healthStore = ServerHealthStore.Load();
            LoadTargetsFromCache();
            SyncServerPanelSource(DateTimeOffset.UtcNow, defaults);
            RefreshView();
            _settingsPanel.SetNote(SettingsPanelViewModel.ResetDoneMessage, StatusTone.Muted);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8313", "reset UI failed: " + ex.GetType().Name);
            _settingsPanel.SetNote(SettingsPanelViewModel.ResetFailedMessage, StatusTone.Error);
        }
    }

    private void ApplySettingsToWindow(UiSettings settings)
    {
        ApplyThemeResources(settings.ThemeMode);
        ApplyCardLayout(settings);
        Topmost = settings.AlwaysOnTop;
        _serverPanel.SetSpeedDownloadBytes(settings.SpeedTestSizeBytes);
        _settingsPanel.LoadFrom(settings);
        if (!ApplyHotkeyRegistration(settings.Hotkey, out var hotkeyError))
        {
            AppLog.Warn("PC-8314", "hotkey registration failed: " + hotkeyError);
        }
        try
        {
            if (!StartupTaskManager.SetEnabled(settings.StartWithWindows, AppPaths.ExePath, out var startupError) &&
                startupError is not null)
            {
                AppLog.Warn("PC-8315", "startup task sync failed: " + startupError);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8315", "startup task sync failed: " + ex.GetType().Name);
        }
        UpdateTaskbarProgress();
        ApplyLayout(initial: false, null, null);
    }

    private async void SettingsDiagnostic_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanel.SetNote(SettingsPanelViewModel.DiagnosticBusyMessage, StatusTone.Muted);
        var result = await DiagnosticReportService.CaptureAsync();
        if (!result.Ok)
        {
            _settingsPanel.SetNote(
                string.IsNullOrWhiteSpace(result.Error) ? SettingsPanelViewModel.DiagnosticFailedMessage : result.Error,
                StatusTone.Error);
            return;
        }
        var dialog = new SaveFileDialog
        {
            Title = _settingsPanel.DiagnosticDialogTitle,
            Filter = "JSON|*.json",
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = DiagnosticReportService.BuildFileName(DateTimeOffset.Now),
        };
        try
        {
            if (Directory.Exists(AppPaths.DataDir)) dialog.InitialDirectory = AppPaths.DataDir;
        }
        catch
        {
        }
        if (dialog.ShowDialog(this) != true)
        {
            _settingsPanel.ClearNote();
            return;
        }
        if (DiagnosticReportService.Save(result.Text, dialog.FileName, out var error))
        {
            _settingsPanel.SetNote(SettingsPanelViewModel.DiagnosticSavedMessage, StatusTone.Muted);
        }
        else
        {
            AppLog.Warn("PC-8312", "diagnostic save failed: " + error);
            _settingsPanel.SetNote(SettingsPanelViewModel.DiagnosticFailedMessage, StatusTone.Error);
        }
    }

    private void SettingsOpenGuide_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string guidePath = Path.Combine(AppPaths.BaseDir, "GUIDE.md");
            if (!File.Exists(guidePath))
            {
                _settingsPanel.SetNote("فایل راهنما پیدا نشد.", StatusTone.Error);
                return;
            }
            Process.Start(new ProcessStartInfo { FileName = guidePath, UseShellExecute = true });
            _settingsPanel.SetNote("راهنمای فارسی باز شد.", StatusTone.Muted);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8309", "opening guide failed: " + ex.GetType().Name);
            _settingsPanel.SetNote("باز کردن راهنما ممکن نشد.", StatusTone.Error);
        }
    }

    private void SettingsOpenIssues_Click(object sender, RoutedEventArgs e)
    {
        _settingsPanel.ShowFeatureUnavailable();
    }

    private async void SettingsCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsPanel.IsCheckingUpdate) return;
        _settingsPanel.BeginUpdateCheck();
        var result = await UpdateChecker.CheckAsync(AppPaths.Version);
        _settingsPanel.ApplyUpdateResult(result);
    }

    private void SettingsOpenUpdate_Click(object sender, RoutedEventArgs e)
    {
        string url = _settingsPanel.UpdateReleaseUrl;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8318", "opening update page failed: " + ex.GetType().Name);
        }
    }

    private void EventsCopy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_eventsPanel.BuildCopyText());
            _eventsPanel.SetNote(EventsPanelViewModel.CopiedMessage, StatusTone.Muted);
        }
        catch
        {
            _eventsPanel.SetNote(EventsPanelViewModel.CopyFailedMessage, StatusTone.Error);
        }
    }

    private void EventsMessages_Click(object sender, RoutedEventArgs e)
    {
        AppDialog.ShowMessageCenter(this);
    }

    private void EventsRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshEventsPanel(resetPage: true);
        _eventsPanel.SetNote(EventsPanelViewModel.RefreshMessage, StatusTone.Muted);
    }

    private void EventsClean_Click(object sender, RoutedEventArgs e)
    {
        int removed = ImportantEvents.CleanOlderThan(null, DateTimeOffset.UtcNow.AddHours(-24));
        RefreshEventsPanel(resetPage: true);
        if (removed > 0)
        {
            _eventsPanel.SetNote(
                "رویدادهای قدیمی حذف شد: " + MainLogic.Ltr(removed.ToString(CultureInfo.InvariantCulture)),
                StatusTone.Muted);
        }
        else
        {
            _eventsPanel.SetNote(EventsPanelViewModel.NothingOldMessage, StatusTone.Muted);
        }
    }

    private void EventsClear_Click(object sender, RoutedEventArgs e)
    {
        RefreshEventsPanel();
        if (_eventsPanel.TotalCount == 0)
        {
            _eventsPanel.SetNote(EventsPanelViewModel.NothingToDeleteMessage, StatusTone.Muted);
            return;
        }
        bool confirmed = AppDialog.Confirm(
            this,
            "حذف همه رویدادها",
            EventsPanelViewModel.ClearConfirmMessage,
            defaultYes: false,
            yesText: "حذف همه",
            noText: "انصراف",
            danger: true);
        if (!confirmed) return;
        int removed = ImportantEvents.Clear(null);
        RefreshEventsPanel(resetPage: true);
        _eventsPanel.SetNote(
            removed > 0 ? EventsPanelViewModel.AllDeletedMessage : EventsPanelViewModel.NothingToDeleteMessage,
            StatusTone.Muted);
    }

    private void EventDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not EventPanelRow row) return;
        int removed = ImportantEvents.Delete(null, new[] { row.Event });
        RefreshEventsPanel();
        _eventsPanel.SetNote(
            removed > 0 ? EventsPanelViewModel.DeleteOneMessage : EventsPanelViewModel.NothingToDeleteMessage,
            StatusTone.Muted);
    }

    private async Task RunHealthDefaultAsync()
    {
        if (_healthTesting || _speedTesting) return;
        var settings = SettingsStore.Load();
        var targets = ServerHealthLogic.BuildDefaultTestSet(
            _allTargets,
            settings.Favorites,
            _healthStore.Records,
            DateTimeOffset.UtcNow,
            ServerHealthLogic.FailureCooldown);
        if (targets.Count == 0)
        {
            _serverPanel.SetHealthStatus("سروری برای تست پیش فرض انتخاب نشد؛ فهرست خالی است یا همه سرورها اخیرا ناموفق بوده اند.");
            return;
        }
        await RunHealthTestsAsync(targets, "تست پیش فرض");
    }

    private async Task RunHealthAllAsync()
    {
        if (_healthTesting || _speedTesting) return;
        var targets = ServerHealthLogic.BuildFullTestSet(_allTargets);
        if (targets.Count == 0)
        {
            _serverPanel.SetHealthStatus("فهرست سرورها خالی است.");
            return;
        }
        bool answer = AppDialog.Confirm(
            this,
            "تست همه",
            "همه " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
            " سرور تست می شوند و ممکن است چند دقیقه طول بکشد. ادامه می دهید؟",
            defaultYes: false,
            yesText: "شروع تست",
            noText: "انصراف");
        if (!answer) return;
        await RunHealthTestsAsync(targets, "تست همه");
    }

    private async Task RunHealthFilteredAsync()
    {
        if (_healthTesting || _speedTesting) return;
        var targets = _serverPanel.FilteredTargets.ToList();
        if (targets.Count == 0)
        {
            _serverPanel.SetHealthStatus("سروری با این فیلترها پیدا نشد.");
            return;
        }
        bool answer = AppDialog.Confirm(
            this,
            "تست فیلترشده",
            MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
            " سرور فیلترشده تست می شوند و ممکن است چند دقیقه طول بکشد. ادامه می دهید؟",
            defaultYes: false,
            yesText: "شروع تست",
            noText: "انصراف");
        if (!answer) return;
        await RunHealthTestsAsync(targets, "تست فیلترشده");
    }

    private void CancelHealthTest()
    {
        if (!_healthTesting) return;
        var cts = _healthCts;
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch
        {
        }
        _serverPanel.SetHealthStatus("در حال لغو تست…");
    }

    private async void FavoritesHealthTest_Click(object sender, RoutedEventArgs e)
    {
        if (_healthTesting || _speedTesting) return;
        var settings = SettingsStore.Load();
        var targets = ServerHealthLogic.SelectFavoriteTargets(_allTargets, settings.Favorites);
        if (targets.Count == 0)
        {
            AppToast.Show("تست علاقه مندی ها", "سروری در علاقه مندی ها نیست یا در فهرست فعلی پیدا نشد.", ToastTone.Warning, 3000);
            return;
        }
        await RunHealthTestsAsync(targets, "تست علاقه مندی ها");
    }

    private async Task RunHealthTestsAsync(List<ServerTarget> targets, string label)
    {
        if (_healthTesting || _speedTesting || targets.Count == 0) return;
        using var testGuard = NamedMutexGuard.TryAcquire(NamedMutexGuard.BackgroundTestMutexName, 0, out _, out _);
        if (testGuard is null)
        {
            _serverPanel.SetHealthStatus("تست خودکار پس زمینه در حال اجراست؛ کمی بعد دوباره تلاش کنید.");
            return;
        }
        _healthTesting = true;
        var cts = new CancellationTokenSource();
        _healthCts = cts;
        _serverPanel.BeginHealthTest(label, targets.Count);
        UpdateTaskbarProgress();
        var progress = new Progress<HealthProgress>(p =>
        {
            _serverPanel.UpdateHealthProgress(label, p);
            UpdateTaskbarProgress();
        });
        List<HealthTestResult> results = new();
        string? errorText = null;
        bool canceled = false;
        try
        {
            var tester = new HealthTester();
            results = await Task.Run(() => tester.RunAsync(targets, progress, cts.Token, 4));
        }
        catch (Exception ex)
        {
            errorText = ex is PiaStepException p ? UserMessages.PersianError(p.Code) : "خطای نامشخص";
            AppLog.Error("PC-6010", "health test run failed: " + ex.GetType().Name);
        }
        finally
        {
            canceled = cts.IsCancellationRequested;
            try { cts.Dispose(); } catch { }
            _healthCts = null;
            _healthTesting = false;
        }
        var now = DateTimeOffset.UtcNow;
        MainWindowService.ApplyHealthResults(_healthStore, results, now);
        _healthStore.Save();
        _serverPanel.UpdateHealth(_healthStore.Records, now);
        _serverPanel.EndHealthTest(MainWindowService.BuildHealthFinalStatus(label, targets.Count, results, errorText, canceled));
        UpdateTaskbarProgress();
        RefreshView();
    }

    private async Task RunGroupSpeedTestAsync()
    {
        if (_healthTesting || _speedTesting) return;
        var targets = MainWindowService.SelectSpeedTargets(
            _allTargets,
            _serverPanel.SpeedSelectionKeys.ToList(),
            _selectedTarget);
        if (targets.Count == 0)
        {
            _serverPanel.SetSpeedStatus("برای تست سرعت یک یا چند سرور را انتخاب کنید.");
            return;
        }
        await RunSpeedTestsAsync(targets);
    }

    private void CancelSpeedTest()
    {
        if (!_speedTesting) return;
        var cts = _speedCts;
        if (cts is null) return;
        try
        {
            cts.Cancel();
        }
        catch
        {
        }
        _serverPanel.SetSpeedStatus("در حال لغو تست سرعت…");
    }

    private async Task RunSpeedTestsAsync(List<ServerTarget> targets)
    {
        if (_speedTesting || _healthTesting || targets.Count == 0) return;
        long bytes = SpeedTester.ClampBytes(_serverPanel.SpeedDownloadBytes);
        var snapshot = _tray?.GetUiSnapshot() ?? ReadStandaloneSnapshot();
        var status = snapshot.Status;
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());
        bool anyNonConnected = targets.Any(t => !MainLogic.MatchesConnectedServer(t, status));
        if (anyNonConnected)
        {
            if (!loggedIn)
            {
                _serverPanel.SetSpeedStatus("برای تست سرورهای دیگر ابتدا وارد حساب کاربری شوید.");
                return;
            }
            if (!File.Exists(Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe")))
            {
                _serverPanel.SetSpeedStatus("ابزار wireproxy-awg.exe در کنار برنامه پیدا نشد.");
                return;
            }
        }
        if (targets.Count > 1)
        {
            string approx = SpeedTester.FormatSizeMb(bytes * targets.Count);
            string transportText = status.Connected
                ? "تست سرور متصل از داخل تونل و تست سرورهای دیگر از مسیر مستقیم بیرون از تونل انجام می شود؛ اتصال فعلی قطع نمی شود."
                : "تست از طریق wireproxy-awg انجام می شود و اتصال فعلی قطع نمی شود.";
            bool go = AppDialog.Confirm(
                this,
                "تست سرعت چند سرور",
                "تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
                " سرور به صورت پشت سر هم انجام می شود." + "\n" +
                "حجم هر سرور: " + MainLogic.Ltr(SpeedTester.FormatSizeMb(bytes)) + " مگابایت" + "\n" +
                "مصرف تقریبی کل: " + MainLogic.Ltr(approx) + " مگابایت" + "\n" +
                transportText + "\n" +
                "ادامه می دهید؟",
                defaultYes: true,
                yesText: "شروع تست",
                noText: "انصراف");
            if (!go) return;
        }
        using var testGuard = NamedMutexGuard.TryAcquire(NamedMutexGuard.BackgroundTestMutexName, 0, out _, out _);
        if (testGuard is null)
        {
            _serverPanel.SetSpeedStatus("تست خودکار پس زمینه در حال اجراست؛ کمی بعد دوباره تلاش کنید.");
            return;
        }
        _speedTesting = true;
        var cts = new CancellationTokenSource();
        _speedCts = cts;
        _serverPanel.BeginSpeedTest(bytes);
        UpdateTaskbarProgress();
        var summary = new List<string>();
        var failures = new List<string>();
        var successesForStore = new List<(ServerTarget Target, SpeedTestResult Result)>();
        bool canceled = false;
        string finalStatus = "";
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                if (cts.IsCancellationRequested)
                {
                    canceled = true;
                    break;
                }
                var target = targets[i];
                int index = i;
                string targetLabel = DisplayNameFor(target) + " — " + target.Server.Ip;
                _serverPanel.SetSpeedBusyTarget(target.Key);
                _serverPanel.SetSpeedStatus(
                    "تست سرعت " + MainLogic.Ltr((i + 1).ToString(CultureInfo.InvariantCulture)) + " از " +
                    MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + ": " +
                    MainLogic.Ltr(targetLabel));
                var progress = new Progress<SpeedTestProgress>(p =>
                {
                    _serverPanel.UpdateSpeedProgress(targetLabel, index, targets.Count, bytes, p);
                    UpdateTaskbarProgress();
                });
                SpeedTestResult result;
                try
                {
                    var token = cts.Token;
                    if (MainLogic.MatchesConnectedServer(target, status))
                    {
                        result = await Task.Run(() => new SpeedTester(bytes).RunAsync(progress, token), token);
                    }
                    else
                    {
                        result = await Task.Run(() => new WireproxySpeedTester(bytes).RunAsync(target, progress, token), token);
                    }
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                    break;
                }
                catch (Exception ex)
                {
                    result = new SpeedTestResult { Ok = false, Error = ex.GetType().Name + ": " + ex.Message };
                }
                if (result.Canceled)
                {
                    canceled = true;
                    break;
                }
                if (result.Ok)
                {
                    summary.Add(MainLogic.Ltr(targetLabel) + ": " +
                                MainLogic.Ltr(result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture) + " Mbps") +
                                " — تاخیر " +
                                MainLogic.Ltr(result.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"));
                    successesForStore.Add((target, result));
                    AppLog.Info("PC-6101", $"speed test ok target={target.RegionId}/{target.Server.Ip} mbps={result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture)} latencyMs={result.LatencyMs}");
                }
                else
                {
                    string err = MainWindowService.DescribeSpeedError(result.Error);
                    failures.Add(MainLogic.Ltr(targetLabel) + ": " + err);
                    AppLog.Warn("PC-6100", $"speed test failed target={target.RegionId}/{target.Server.Ip} error={result.Error}");
                }
                _serverPanel.UpdateSpeedProgress(targetLabel, index, targets.Count, bytes, new SpeedTestProgress
                {
                    Phase = "download",
                    BytesRead = bytes,
                    TotalBytes = bytes,
                    Mbps = result.Ok ? result.DownloadMbps : 0,
                });
                UpdateTaskbarProgress();
            }
        }
        finally
        {
            MainWindowService.ApplySpeedResults(_healthStore, successesForStore, DateTimeOffset.UtcNow);
            if (successesForStore.Count > 0) _healthStore.Save();
            finalStatus = MainWindowService.BuildSpeedSummary(canceled, summary, failures);
            _speedTesting = false;
            _speedCts = null;
            try { cts.Dispose(); } catch { }
            var now = DateTimeOffset.UtcNow;
            _serverPanel.UpdateHealth(_healthStore.Records, now);
            _serverPanel.EndSpeedTest(finalStatus);
            UpdateTaskbarProgress();
            RefreshView();
        }
    }

    private void SelectedFavorite_Click(object sender, RoutedEventArgs e)
    {
        var target = _serverCardTarget;
        if (target is null) return;
        try
        {
            var settings = SettingsStore.Load();
            MainLogic.ToggleFavorite(settings, target);
            SettingsStore.Save(settings);
            _serverPanel.SetFavorites(settings.Favorites);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8307", "mini home favorite toggle failed: " + ex.GetType().Name);
        }
    }

    private void OpenLogin()
    {
        ShowAccountPage();
    }

    public void ShowAccountPage()
    {
        _viewModel.SelectPanelTab(MiniPanelTab.Account);
        SyncAccountPanel(DateTimeOffset.UtcNow);
    }

    public void ShowServersPanel()
    {
        _viewModel.SelectPanelTab(MiniPanelTab.Servers);
    }

    public void ShowEventsPage()
    {
        _viewModel.SelectPanelTab(MiniPanelTab.Events);
        RefreshEventsPanel();
    }

    private void PanelServers_Click(object sender, RoutedEventArgs e) => _viewModel.SelectPanelTab(MiniPanelTab.Servers);
    private void PanelAccount_Click(object sender, RoutedEventArgs e) => _viewModel.SelectPanelTab(MiniPanelTab.Account);
    private void PanelSettings_Click(object sender, RoutedEventArgs e) => _viewModel.SelectPanelTab(MiniPanelTab.Settings);
    private void PanelEvents_Click(object sender, RoutedEventArgs e) => _viewModel.SelectPanelTab(MiniPanelTab.Events);

    private void UpdateWindowIcon(MiniConnectionState state)
    {
        var visual = state switch
        {
            MiniConnectionState.Connected => TrayVisualState.Connected,
            MiniConnectionState.Error => TrayVisualState.Error,
            MiniConnectionState.Connecting or MiniConnectionState.Disconnecting or
                MiniConnectionState.Reconnecting or MiniConnectionState.IncompleteCleanup => TrayVisualState.Connecting,
            _ => TrayVisualState.Ready,
        };
        if (_windowIconState == visual) return;
        var source = TrayIconFactory.CreateImageSource(visual);
        if (source is null) return;
        _windowIconState = visual;
        Icon = source;
    }

    internal static double CardsArrowAngle(bool showCards) => showCards ? 180 : 0;

    private void SetCardsArrowAngle(double angle)
    {
        if (CardsArrowGlyph?.RenderTransform is RotateTransform rotate)
        {
            rotate.Angle = angle;
        }
    }

    private void AnimateCardsArrow(bool showCards)
    {
        if (CardsArrowGlyph?.RenderTransform is not RotateTransform rotate) return;
        double target = MiniHomeWindow.CardsArrowAngle(showCards);
        if (Math.Abs(rotate.Angle - target) < 0.5) return;
        var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        rotate.BeginAnimation(RotateTransform.AngleProperty, animation);
    }

    private void AnimateOpenIfNeeded(FrameworkElement? element, bool open, ref bool wasOpen)
    {
        if (element is null) return;
        if (open && !wasOpen)
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            };
            element.BeginAnimation(OpacityProperty, fade);
        }
        wasOpen = open;
    }

    private void UpdateSpinner(bool spinning)
    {
        if (spinning == _spinRunning) return;
        if (spinning)
        {
            _spinRunning = true;
            var animation = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            var transform = SpinRing.RenderTransform as RotateTransform;
            transform?.BeginAnimation(RotateTransform.AngleProperty, animation);
        }
        else
        {
            StopSpinner();
        }
    }

    private void StopSpinner()
    {
        _spinRunning = false;
        try
        {
            if (SpinRing.RenderTransform is RotateTransform rotate)
            {
                rotate.BeginAnimation(RotateTransform.AngleProperty, null);
                rotate.Angle = 0;
            }
        }
        catch
        {
        }
    }

    private void UpdateMaximizeGlyph()
    {
        if (MaximizeGlyph is null) return;
        MaximizeGlyph.Data = Geometry.Parse(WindowState == WindowState.Maximized
            ? "M 4,2 L 13,2 L 13,11 M 2,4 L 11,4 L 11,13 L 2,13 Z"
            : "M 2,2 L 12,2 L 12,12 L 2,12 Z");
    }

    private void SaveWindowState()
    {
        try
        {
            var settings = SettingsStore.Load();
            Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!bounds.IsEmpty && double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top))
            {
                settings.MiniWindowLeft = bounds.Left;
                settings.MiniWindowTop = bounds.Top;
            }
            settings.NewUiCardsExpanded = _viewModel.CardsExpanded || _viewModel.PanelOpen;
            _serverPanel.SaveTo(settings);
            _settingsPanel.SaveTo(settings);
            SettingsStore.Save(settings);
        }
        catch
        {
            // closing the window must never fail because of settings
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.MaximizeEnabled) return;
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        UpdateMaximizeGlyph();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
