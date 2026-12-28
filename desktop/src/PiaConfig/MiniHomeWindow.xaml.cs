using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>
/// Experimental Mini Home window (design v6.1) behind the NewUi feature flag. It binds to
/// MiniHomeViewModel, uses the shared UiTheme light/dark palettes and is managed by TrayController
/// so only one main window exists at a time.
/// </summary>
public partial class MiniHomeWindow : Window
{
    public const double MiniWindowWidth = 312;
    public const double MiniWindowHeight = 312;

    private readonly TrayController? _tray;
    private readonly MiniHomeViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private ServerHealthStore _healthStore;
    private List<ServerTarget> _allTargets = new();
    private Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private bool _cancelRequested;
    private bool _refreshingTargets;
    private bool _spinRunning;
    private TrayVisualState? _windowIconState;

    public MiniHomeViewModel ViewModel => _viewModel;

    public MiniHomeWindow(TrayController? tray = null)
    {
        _tray = tray;
        InitializeComponent();
        Resources.MergedDictionaries.Add(UiTheme.LoadThemeResources(UiTheme.DetectSystemTheme()));
        Title = "PiaConfig";
        Width = MiniWindowWidth;
        Height = MiniWindowHeight;
        MinWidth = MiniWindowWidth;
        MaxWidth = MiniWindowWidth;
        MinHeight = MiniWindowHeight;
        MaxHeight = MiniWindowHeight;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var settings = SettingsStore.Load();
        var placement = MainLogic.ClampWindowBounds(
            settings.MiniWindowLeft,
            settings.MiniWindowTop,
            MiniWindowWidth,
            MiniWindowHeight,
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight,
            MiniWindowWidth,
            MiniWindowHeight,
            MiniWindowWidth,
            MiniWindowHeight);
        Left = placement.Left;
        Top = placement.Top;

        var windowIcon = UiTheme.LoadWindowIcon();
        if (windowIcon is not null) Icon = windowIcon;

        foreach (var button in new[] { MinimizeButton, MaximizeButton, CloseButton, PanelButton })
        {
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        }

        _healthStore = ServerHealthStore.Load();
        LoadTargetsFromCache();
        _viewModel = new MiniHomeViewModel(
            AppPaths.Version,
            connect: ConnectQuickAsync,
            cancelConnect: CancelConnectAsync,
            disconnect: DisconnectAsync,
            openPanel: OpenPanel,
            openLogin: OpenLogin,
            returnToClassic: ReturnToClassic);
        DataContext = _viewModel;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => RefreshView();

        Loaded += async (_, _) =>
        {
            RefreshView();
            _timer.Start();
            if (_tray is not null) await RefreshTargetsAsync();
        };
        Activated += (_, _) =>
        {
            ReloadLocalState();
            RefreshView();
        };
        Closing += (_, _) => SaveWindowState();
        Closed += (_, _) =>
        {
            _timer.Stop();
            StopSpinner();
        };

        RefreshView();
    }

    private void RefreshView()
    {
        var snapshot = _tray?.GetUiSnapshot() ?? ReadStandaloneSnapshot();
        if (_cancelRequested && !(snapshot.Busy && snapshot.BusyConnecting))
        {
            _cancelRequested = false;
        }
        var settings = SettingsStore.Load();
        var quick = MiniHomeService.SelectQuickTarget(_allTargets, _healthStore.Records, settings, _displayNames);
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());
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
            DateTimeOffset.UtcNow);
        _viewModel.Update(update);
        UpdateWindowIcon(_viewModel.State);
        UpdateSpinner(_viewModel.IsSpinning);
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
                _allTargets = new List<ServerTarget>();
                _displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                return;
            }
            var regions = PiaApi.ParseServerList(cached.Value.Raw);
            var targets = ServerHealthLogic.Flatten(regions);
            var names = ServerNaming.BuildNames(targets);
            _allTargets = targets;
            _displayNames = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8301", "mini home could not read cached server list: " + ex.GetType().Name);
            _allTargets = new List<ServerTarget>();
            _displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void ReloadLocalState()
    {
        _healthStore = ServerHealthStore.Load();
        LoadTargetsFromCache();
    }

    private async Task RefreshTargetsAsync()
    {
        if (_refreshingTargets) return;
        _refreshingTargets = true;
        try
        {
            var list = await Task.Run(() => PiaApi.GetServerListAsync());
            var loaded = await Task.Run(() =>
            {
                var targets = ServerHealthLogic.Flatten(list.Regions);
                var names = ServerNaming.BuildNames(targets);
                return (Targets: targets, Names: names);
            });
            _allTargets = loaded.Targets;
            _displayNames = new Dictionary<string, string>(loaded.Names, StringComparer.OrdinalIgnoreCase);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8302", "mini home server list refresh failed: " + ex.GetType().Name);
        }
        finally
        {
            _refreshingTargets = false;
        }
    }

    private async Task ConnectQuickAsync()
    {
        if (_tray is null) return;
        _cancelRequested = false;
        RefreshView();
        var settings = SettingsStore.Load();
        var quick = MiniHomeService.SelectQuickTarget(_allTargets, _healthStore.Records, settings, _displayNames);
        if (!quick.Available || string.IsNullOrWhiteSpace(quick.RegionId))
        {
            RefreshView();
            return;
        }
        try
        {
            await _tray.ConnectWithUiAsync(quick.RegionId, string.IsNullOrWhiteSpace(quick.ServerIp) ? null : quick.ServerIp);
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

    private void OpenPanel()
    {
        _tray?.OpenClassicPanel(showLogin: false, disableNewUi: false);
    }

    private void OpenLogin()
    {
        if (_tray is not null) _tray.OpenClassicPanel(showLogin: true, disableNewUi: false);
        else OpenPanel();
    }

    private void ReturnToClassic()
    {
        _tray?.OpenClassicPanel(showLogin: false, disableNewUi: true);
    }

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

    private void UpdateSpinner(bool spinning)
    {
        if (spinning == _spinRunning) return;
        if (spinning)
        {
            _spinRunning = true;
            var animation = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1))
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

    private void SaveWindowState()
    {
        try
        {
            var settings = SettingsStore.Load();
            if (double.IsFinite(Left) && double.IsFinite(Top))
            {
                settings.MiniWindowLeft = Left;
                settings.MiniWindowTop = Top;
                SettingsStore.Save(settings);
            }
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

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
