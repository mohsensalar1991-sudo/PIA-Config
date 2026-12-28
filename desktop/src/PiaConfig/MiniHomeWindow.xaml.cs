using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>
/// Experimental XAML window (design v6.1) behind the NewUi feature flag. Mini Home, cards view and the
/// panel live in this single window so only one main window ever exists; TrayController owns it.
/// </summary>
public partial class MiniHomeWindow : Window
{
    public const double MiniWindowWidth = MiniHomeLayout.MiniWidth;
    public const double MiniWindowHeight = MiniHomeLayout.MiniHeight;

    private readonly TrayController? _tray;
    private readonly MiniHomeViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _ipTimer;
    private ServerHealthStore _healthStore;
    private List<ServerTarget> _allTargets = new();
    private Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private ServerTarget? _selectedTarget;
    private bool _cancelRequested;
    private bool _refreshingTargets;
    private bool _spinRunning;
    private TrayVisualState? _windowIconState;
    private string _publicIp = "";
    private bool _loadingIp;
    private bool _statsLoading;
    private bool _trafficActive;
    private long _rxBytes;
    private long _txBytes;
    private long _prevRx;
    private long _prevTx;
    private DateTimeOffset? _lastStatsUtc;
    private double _downloadSpeed;
    private double _uploadSpeed;
    private IReadOnlyList<double> _trafficSamples = new double[MiniHomeCardsService.TrafficSampleCount];

    public MiniHomeViewModel ViewModel => _viewModel;

    public MiniHomeWindow(TrayController? tray = null)
    {
        _tray = tray;
        InitializeComponent();
        Resources.MergedDictionaries.Add(UiTheme.LoadThemeResources(UiTheme.DetectSystemTheme()));
        Title = "PiaConfig";
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var windowIcon = UiTheme.LoadWindowIcon();
        if (windowIcon is not null) Icon = windowIcon;
        foreach (var button in new[] { MinimizeButton, MaximizeButton, CloseButton, PanelButton })
        {
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        }
        StateChanged += (_, _) => UpdateMaximizeGlyph();

        _healthStore = ServerHealthStore.Load();
        LoadTargetsFromCache();
        var settings = SettingsStore.Load();
        _viewModel = new MiniHomeViewModel(
            AppPaths.Version,
            connect: ConnectQuickAsync,
            cancelConnect: CancelConnectAsync,
            disconnect: DisconnectAsync,
            openLogin: OpenLogin,
            returnToClassic: ReturnToClassic,
            cardsExpanded: settings.NewUiCardsExpanded);
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        ApplyLayout(initial: true, settings.MiniWindowLeft, settings.MiniWindowTop);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            RefreshView();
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

        Loaded += async (_, _) =>
        {
            RefreshView();
            _timer.Start();
            _ipTimer.Start();
            if (_tray is not null)
            {
                await RefreshTargetsAsync();
                if (_viewModel.ShowCards)
                {
                    _ = RefreshPublicIpAsync();
                    _ = RefreshTunnelStatsAsync();
                }
            }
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
            _ipTimer.Stop();
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            StopSpinner();
        };

        RefreshView();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MiniHomeViewModel.CardsExpanded) or nameof(MiniHomeViewModel.PanelOpen))
        {
            ApplyLayout(initial: false, null, null);
            RefreshView();
            if (_tray is not null && _viewModel.ShowCards)
            {
                _ = RefreshPublicIpAsync();
                _ = RefreshTunnelStatsAsync();
            }
        }
    }

    private void ApplyLayout(bool initial, double? savedLeft, double? savedTop)
    {
        var spec = MiniHomeLayout.Compute(
            _viewModel.CardsExpanded,
            _viewModel.PanelOpen,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);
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
        UpdateMaximizeGlyph();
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
        UpdateCards(snapshot, quick, settings);
    }

    private void UpdateCards(TrayUiSnapshot snapshot, MiniQuickTarget quick, UiSettings settings)
    {
        var status = snapshot.Status;
        var now = DateTimeOffset.UtcNow;
        ServerTarget? selected = null;
        if (status.Connected)
        {
            selected = _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status));
        }
        if (selected is null && quick.Available)
        {
            selected = _allTargets.FirstOrDefault(t =>
                string.Equals(t.RegionId, quick.RegionId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Server.Ip, quick.ServerIp, StringComparison.OrdinalIgnoreCase));
        }
        _selectedTarget = selected;
        if (status.Connected && selected is not null)
        {
            var recentKey = MainLogic.FavoriteKey(selected);
            if (MiniHomeCardsService.RecordRecentServer(settings, recentKey))
            {
                SettingsStore.Save(settings);
            }
        }
        string selectedName = selected is null ? "" : DisplayNameFor(selected);
        var selectedCard = MiniHomeCardsService.BuildSelected(selected, selectedName, _healthStore.Records, now, settings);
        string selectedKey = selected?.Key ?? "";
        var recentTargets = MainLogic.ResolveHomeFavoriteTargets(
            _allTargets, settings.RecentServers, MiniHomeCardsService.MaxRecentServers);
        var favoriteTargets = MainLogic.ResolveHomeFavoriteTargets(
            _allTargets, settings.Favorites, MiniHomeCardsService.MaxFavoriteTiles);
        var recentTiles = recentTargets
            .Select(t => MiniHomeCardsService.BuildTile(t, DisplayNameFor(t), _healthStore.Records, now, selectedKey))
            .ToList();
        var favoriteTiles = favoriteTargets
            .Select(t => MiniHomeCardsService.BuildTile(t, DisplayNameFor(t), _healthStore.Records, now, selectedKey))
            .ToList();
        string publicIp = !string.IsNullOrWhiteSpace(_publicIp)
            ? _publicIp
            : (status.Connected ? status.ExitIp : "");
        bool connected = status.Connected;
        if (!connected && _trafficActive)
        {
            ResetTraffic();
        }
        var cards = new MiniCardsUpdate(
            selectedCard,
            recentTiles,
            favoriteTiles,
            publicIp,
            connected,
            _rxBytes,
            _txBytes,
            _downloadSpeed,
            _uploadSpeed,
            _trafficSamples,
            connected,
            connected,
            MiniHomeCardsService.BuildProtectionToolTip());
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

    private async Task RefreshPublicIpAsync()
    {
        if (_loadingIp || _tray is null) return;
        _loadingIp = true;
        try
        {
            var ip = await ConnectionManager.QueryPublicIpAsync(5000);
            if (!string.IsNullOrEmpty(ip)) _publicIp = ip;
        }
        catch
        {
        }
        finally
        {
            _loadingIp = false;
            if (IsLoaded && IsVisible) RefreshView();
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
            if (IsLoaded && IsVisible) RefreshView();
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

    private async void ServerTile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MiniServerTile tile || _tray is null) return;
        var target = _allTargets.FirstOrDefault(t =>
            string.Equals(t.RegionId, tile.RegionId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Ip, tile.ServerIp, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Server.Cn, tile.ServerCn, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;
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
            RefreshView();
            await _tray.ConnectWithUiAsync(target.RegionId, target.Server.Ip);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8306", "mini home tile connect failed: " + ex.GetType().Name);
        }
        finally
        {
            RefreshView();
        }
    }

    private void SelectedFavorite_Click(object sender, RoutedEventArgs e)
    {
        var target = _selectedTarget;
        if (target is null) return;
        try
        {
            var settings = SettingsStore.Load();
            MainLogic.ToggleFavorite(settings, target);
            SettingsStore.Save(settings);
            RefreshView();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8307", "mini home favorite toggle failed: " + ex.GetType().Name);
        }
    }

    private void OpenLogin()
    {
        if (_tray is not null) _tray.OpenClassicPanel(showLogin: true, disableNewUi: false);
    }

    private void ReturnToClassic()
    {
        _tray?.OpenClassicPanel(showLogin: false, disableNewUi: true);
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
