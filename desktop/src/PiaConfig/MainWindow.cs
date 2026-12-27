using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using ShapePath = System.Windows.Shapes.Path;

namespace PiaConfig;

/// <summary>
/// Main WPF window in Persian RTL: unified dark dashboard theme, custom title bar, account
/// (login / PIA session / logout), connection status and IPs, server list with compact search,
/// searchable country picker, clickable and resizable column headers, segment based sorting,
/// right-click server actions, colored latency, health tests, speed test and an events tab.
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly Brush AppBgBrush = UiTheme.AppBgBrush;
    private static readonly Brush PanelBrush = UiTheme.PanelBrush;
    private static readonly Brush PanelAltBrush = UiTheme.PanelAltBrush;
    private static readonly Brush LineBrush = UiTheme.LineBrush;
    private static readonly Brush TextBrush = UiTheme.TextBrush;
    private static readonly Brush MutedBrush = UiTheme.MutedBrush;
    private static readonly Brush AccentBrush = UiTheme.AccentBrush;
    private static readonly Brush SuccessBrush = UiTheme.SuccessBrush;
    private static readonly Brush ErrorBrush = UiTheme.ErrorBrush;
    private static readonly Brush SelectionBrush = UiTheme.SelectionBrush;
    private static readonly Brush HoverRowBrush = UiTheme.HoverRowBrush;
    private static readonly Brush LatencyGoodBrush = UiTheme.LatencyGoodBrush;
    private static readonly Brush LatencyMediumBrush = UiTheme.LatencyMediumBrush;
    private static readonly Brush LatencySlowBrush = UiTheme.LatencySlowBrush;

    private const int ColumnCount = 7;
    private static readonly double[] DefaultColumnWidths = MainLogic.DefaultColumnWidths;
    private static readonly double[] MinColumnWidths = MainLogic.MinColumnWidths;

    private static readonly (ServerSortMode Mode, string Label)[] SortButtonDefs =
    {
        (ServerSortMode.Default, "پیش فرض"),
        (ServerSortMode.Latency, "کمترین تاخیر"),
        (ServerSortMode.Speed, "بیشترین سرعت"),
        (ServerSortMode.Country, "کشور"),
    };

    private static readonly (ServerSortMode Mode, string Label)[] HeaderColumnDefs =
    {
        (ServerSortMode.Favorites, "علاقه"),
        (ServerSortMode.Region, "منطقه"),
        (ServerSortMode.Server, "سرور"),
        (ServerSortMode.Default, "وضعیت"),
        (ServerSortMode.Latency, "تاخیر"),
        (ServerSortMode.Speed, "سرعت"),
        (ServerSortMode.LastTest, "آخرین تست"),
    };

    private readonly TextBlock _statusText;
    private readonly Ellipse _statusDot;
    private readonly TextBlock _publicIpValue;
    private readonly TextBlock _downloadValue;
    private readonly TextBlock _uploadValue;
    private readonly TextBlock _loginStateText;
    private readonly TextBlock _loginMessage;
    private readonly StackPanel _loginFormPanel;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passBox;
    private readonly Button _loginButton;
    private readonly Button _sessionButton;
    private readonly Button _logoutButton;
    private readonly TextBox _searchBox;
    private readonly TextBlock _searchPlaceholder;
    private readonly Button _searchClearButton;
    private readonly CheckBox _favOnlyCheck;
    private readonly Dictionary<ServerSortMode, Button> _sortButtons = new();
    private readonly Dictionary<ServerSortMode, Button> _sortHeaderButtons = new();
    private readonly Dictionary<ServerSortMode, string> _sortHeaderLabels = new();
    private readonly Button _countryButton;
    private readonly TextBlock _countryButtonText;
    private readonly Popup _countryPopup;
    private readonly TextBox _countrySearchBox;
    private readonly StackPanel _countryListPanel;
    private readonly TextBlock _listNote;
    private readonly Button _testDefaultButton;
    private readonly Button _testAllButton;
    private readonly Button _cancelTestButton;
    private readonly ProgressBar _testProgress;
    private readonly TextBlock _testStatusText;
    private readonly Button _speedTestButton;
    private readonly Button _cancelSpeedButton;
    private readonly ProgressBar _speedProgress;
    private readonly TextBlock _speedStatusText;
    private readonly TextBox _speedSizeBox;
    private readonly TextBlock _speedUsageText;
    private readonly Dictionary<long, Button> _speedSizeButtons = new();
    private readonly TextBlock _footerText;
    private readonly Button _refreshButton;
    private readonly TextBlock _lastUpdatedText;
    private readonly Button _tabMainButton;
    private readonly Button _tabLogButton;
    private readonly Grid _dashboardHost;
    private readonly Grid _logHost;
    private readonly StackPanel _logStack;
    private readonly TextBlock _logNote;
    private readonly Button _maxButton;
    private readonly Button _minButton;
    private readonly Button _closeButton;
    private readonly TrayController? _tray;
    private readonly Button _connectButton;
    private readonly Button _disconnectButton;
    private readonly TextBlock _selectionHintText;
    private readonly Canvas _rowsCanvas;
    private readonly ScrollViewer _rowsScroll;
    private readonly ScrollViewer _headerScroll;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _ipTimer;
    private readonly DispatcherTimer _statsTimer;
    private bool _statsLoading;
    private readonly ServerHealthStore _healthStore;
    private readonly Dictionary<string, Border> _rowBorders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Grid> _rowGrids = new();
    private readonly Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly double[] _columnWidths = (double[])DefaultColumnWidths.Clone();
    private readonly int[] _columnOrder = { 0, 1, 2, 3, 4, 5, 6 };
    private readonly List<ServerTarget> _orderedTargets = new();
    private List<string> _favorites = new();
    private int _virtualFirst = -1;
    private int _virtualLast = -1;

    private Grid? _headerGrid;
    private List<ServerTarget> _allTargets = new();
    private List<MainLogic.CountryOption> _countryOptions = new();
    private string _selectedCountryCode = "";
    private ServerSortMode _sortMode = ServerSortMode.Default;
    private bool _sortDescending;
    private string _publicIp = "";
    private bool _loadingList;
    private bool _loadingIp;
    private bool _testing;
    private CancellationTokenSource? _testCts;
    private ServerTarget? _selectedTarget;
    private readonly List<string> _speedSelectionKeys = new();
    private long _speedDownloadBytes = SpeedTester.DefaultDownloadBytes;
    private bool _speedTesting;
    private CancellationTokenSource? _speedCts;
    private string _lastSpeedResult = "";
    private DateTimeOffset? _listFetchedAtUtc;
    private bool _listFromCache;
    private bool _connectBusy;
    private bool _connecting;
    private string _connectingTargetName = "";
    private bool _cancelRequested;
    private CancellationTokenSource? _connectCts;
    private TaskCompletionSource<bool>? _connectDone;
    private string? _lastConnectedKey;
    private Grid _vpnHost = new();
    private Grid _homeHost = new();
    private StackPanel _headerTabRow = new();
    private Button _homeNavButton = new();
    private Button _vpnNavButton = new();
    private ShapePath _homeNavIcon = new();
    private ShapePath _vpnNavIcon = new();
    private TextBlock _homeNavLabel = new();
    private TextBlock _vpnNavLabel = new();
    private TextBlock _homeStatusText = new();
    private Ellipse _homeStatusDot = new();
    private Button _homePowerButton = new();
    private ShapePath _homePowerIcon = new();
    private Button _homeCancelButton = new();
    private TextBlock _homeHintText = new();
    private Button _homeVpnActionButton = new();
    private Button _homeLastServerButton = new();
    private TextBlock _homeLastServerText = new();
    private StackPanel _homeFavoritesPanel = new();
    private bool _activePageHome = true;
    private bool _fullMaximized;
    private ServerTarget? _homeTarget;
    private ServerTarget? _homeLastTarget;
    private List<ServerTarget> _homeFavoriteTargets = new();
    private string _homePinnedKey = "";

    public bool IsHomePageActive => _activePageHome;

    public MainWindow(TrayController? tray = null)
    {
        _tray = tray;
        _healthStore = ServerHealthStore.Load();
        var initialSettings = SettingsStore.Load();
        for (int i = 0; i < ColumnCount && i < initialSettings.ColumnWidths.Count; i++)
        {
            _columnWidths[i] = initialSettings.ColumnWidths[i];
        }
        for (int i = 0; i < ColumnCount && i < initialSettings.ColumnOrder.Count; i++)
        {
            _columnOrder[i] = initialSettings.ColumnOrder[i];
        }
        _speedDownloadBytes = SpeedTester.ClampBytes(initialSettings.SpeedTestSizeBytes);
        _fullMaximized = initialSettings.WindowMaximized;
        _activePageHome = true;
        Resources.MergedDictionaries.Add(UiTheme.LoadResources());
        Title = "PiaConfig";
        var placement = MainLogic.ClampWindowBounds(
            initialSettings.WindowLeft,
            initialSettings.WindowTop,
            initialSettings.HomeWindowWidth ?? MainLogic.HomeDefaultWindowWidth,
            initialSettings.HomeWindowHeight ?? MainLogic.HomeDefaultWindowHeight,
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight,
            MainLogic.HomeMinWindowWidth,
            MainLogic.HomeMinWindowHeight,
            MainLogic.HomeDefaultWindowWidth,
            MainLogic.HomeDefaultWindowHeight);
        Width = placement.Width;
        Height = placement.Height;
        Left = placement.Left;
        Top = placement.Top;
        MinWidth = MainLogic.HomeMinWindowWidth;
        MinHeight = MainLogic.HomeMinWindowHeight;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = AppBgBrush;
        Foreground = TextBrush;
        FontSize = UiTheme.BaseFontSize;
        FontFamily = UiTheme.LoadAppFont();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        var windowIcon = UiTheme.LoadWindowIcon();
        if (windowIcon is not null) Icon = windowIcon;
        var chrome = new WindowChrome
        {
            CaptionHeight = 52,
            ResizeBorderThickness = new Thickness(6),
            CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false,
        };
        WindowChrome.SetWindowChrome(this, chrome);
        StateChanged += (_, _) => UpdateMaximizeGlyph();

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // custom header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // content

        // --- custom header: window buttons at the right, title/version next to them, tabs on the left
        var headerGrid = new Grid { Height = 52 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // window buttons
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // app icon + title
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // version
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // drag area
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // tabs

        // LeftToRight keeps the standard Windows order: minimize, maximize, close (close rightmost).
        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, FlowDirection = FlowDirection.LeftToRight };
        _minButton = MakeTitleBarButton("M 2,7 L 12,7", "TitleBarButton", (_, _) => WindowState = WindowState.Minimized, "کوچک کردن پنجره");
        windowButtons.Children.Add(_minButton);
        _maxButton = MakeTitleBarButton("M 2,2 L 12,2 L 12,12 L 2,12 Z", "TitleBarButton", (_, _) => ToggleMaximize(), "بزرگ کردن پنجره");
        windowButtons.Children.Add(_maxButton);
        _closeButton = MakeTitleBarButton("M 2,2 L 12,12 M 12,2 L 2,12", "TitleBarCloseButton", (_, _) => Close(), "بستن پنجره");
        windowButtons.Children.Add(_closeButton);
        Grid.SetColumn(windowButtons, 0);
        headerGrid.Children.Add(windowButtons);

        var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
        if (windowIcon is not null)
        {
            brandRow.Children.Add(new Image { Source = windowIcon, Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
        }
        brandRow.Children.Add(new TextBlock { Text = "PiaConfig", FontSize = 21, FontWeight = FontWeights.Bold, Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(brandRow, 1);
        headerGrid.Children.Add(brandRow);

        var versionBadge = new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(9, 3, 9, 3),
            VerticalAlignment = VerticalAlignment.Center,
        };
        versionBadge.Child = new TextBlock
        {
            Text = MainLogic.Ltr("v" + AppPaths.Version),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = AccentBrush,
        };
        Grid.SetColumn(versionBadge, 2);
        headerGrid.Children.Add(versionBadge);

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 14, 0) };
        _tabMainButton = new Button { Content = "اتصال و سرورها", Style = (Style)FindResource("NavButtonActive") };
        _tabMainButton.Click += (_, _) => SelectTab(false);
        tabRow.Children.Add(_tabMainButton);
        _tabLogButton = new Button { Content = "رویدادها", Style = (Style)FindResource("NavButton"), Margin = new Thickness(6, 0, 0, 0) };
        _tabLogButton.Click += (_, _) => SelectTab(true);
        tabRow.Children.Add(_tabLogButton);
        Grid.SetColumn(tabRow, 4);
        headerGrid.Children.Add(tabRow);
        _headerTabRow = tabRow;

        var headerBorder = new Border
        {
            Background = AppBgBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerGrid,
        };
        Grid.SetRow(headerBorder, 0);
        root.Children.Add(headerBorder);
        foreach (var btn in new[] { _minButton, _maxButton, _closeButton, _tabMainButton, _tabLogButton })
        {
            WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        }

        var bodyGrid = new Grid();
        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

        _vpnHost = new Grid { Margin = new Thickness(18, 12, 18, 16), Visibility = Visibility.Collapsed };
        Grid.SetColumn(_vpnHost, 0);
        bodyGrid.Children.Add(_vpnHost);

        _homeHost = BuildHomeView();
        Grid.SetColumn(_homeHost, 0);
        bodyGrid.Children.Add(_homeHost);

        bodyGrid.Children.Add(BuildNavRail());

        // --- dashboard tab (sidebar + server list)
        _dashboardHost = new Grid();
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MainLogic.SidebarWidth) });
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MainLogic.SidebarGap) });
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _vpnHost.Children.Add(_dashboardHost);

        // connection status card
        var statusStack = new StackPanel();
        statusStack.Children.Add(Caption("وضعیت اتصال"));
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _statusDot = new Ellipse { Width = 12, Height = 12, Fill = MutedBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        statusRow.Children.Add(_statusDot);
        _statusText = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold, Foreground = TextBrush, Text = "قطع", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        statusRow.Children.Add(_statusText);
        statusStack.Children.Add(statusRow);

        var ipGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var publicIpLabel = Caption("IP عمومی");
        Grid.SetRow(publicIpLabel, 0);
        Grid.SetColumn(publicIpLabel, 0);
        ipGrid.Children.Add(publicIpLabel);
        _publicIpValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 14.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRow(_publicIpValue, 0);
        Grid.SetColumn(_publicIpValue, 1);
        ipGrid.Children.Add(_publicIpValue);
        var downloadLabel = Caption("دانلود");
        downloadLabel.Margin = new Thickness(0, 6, 0, 0);
        Grid.SetRow(downloadLabel, 1);
        Grid.SetColumn(downloadLabel, 0);
        ipGrid.Children.Add(downloadLabel);
        _downloadValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 14.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetRow(_downloadValue, 1);
        Grid.SetColumn(_downloadValue, 1);
        ipGrid.Children.Add(_downloadValue);
        var uploadLabel = Caption("آپلود");
        uploadLabel.Margin = new Thickness(0, 6, 0, 0);
        Grid.SetRow(uploadLabel, 2);
        Grid.SetColumn(uploadLabel, 0);
        ipGrid.Children.Add(uploadLabel);
        _uploadValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 14.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetRow(_uploadValue, 2);
        Grid.SetColumn(_uploadValue, 1);
        ipGrid.Children.Add(_uploadValue);
        statusStack.Children.Add(ipGrid);

        var actionGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _connectButton = MakeButton("اتصال", "PrimaryButton", ConnectButton_Click);
        _connectButton.FontSize = 14.5;
        Grid.SetColumn(_connectButton, 0);
        actionGrid.Children.Add(_connectButton);
        _disconnectButton = MakeButton("قطع اتصال", "SecondaryButton", DisconnectButton_Click);
        _disconnectButton.MinWidth = 110;
        _disconnectButton.FontSize = 14;
        _disconnectButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_disconnectButton, 1);
        actionGrid.Children.Add(_disconnectButton);
        statusStack.Children.Add(actionGrid);

        _selectionHintText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 11, 0, 0),
            Text = "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.",
        };
        statusStack.Children.Add(_selectionHintText);
        var statusCard = MakeCard(statusStack);
        var sidebar = new StackPanel();
        sidebar.Children.Add(statusCard);

        // account card
        var accountStack = new StackPanel();
        accountStack.Children.Add(SectionTitle("حساب کاربری"));
        var accountHeader = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        accountHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        accountHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _loginStateText = new TextBlock
        {
            Text = "وارد نشده اید.",
            FontWeight = FontWeights.SemiBold,
            Foreground = MutedBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetColumn(_loginStateText, 0);
        accountHeader.Children.Add(_loginStateText);
        _logoutButton = MakeButton("خروج از حساب", "DangerButton", LogoutButton_Click);
        _logoutButton.Visibility = Visibility.Collapsed;
        _logoutButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_logoutButton, 1);
        accountHeader.Children.Add(_logoutButton);
        accountStack.Children.Add(accountHeader);

        _loginFormPanel = new StackPanel();
        _loginFormPanel.Children.Add(FieldLabel("نام کاربری"));
        _userBox = new TextBox();
        AutomationProperties.SetName(_userBox, "نام کاربری");
        _loginFormPanel.Children.Add(_userBox);
        _loginFormPanel.Children.Add(FieldLabel("رمز عبور"));
        _passBox = new PasswordBox();
        AutomationProperties.SetName(_passBox, "رمز عبور");
        _loginFormPanel.Children.Add(_passBox);
        _userBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _passBox.Focus();
            }
        };
        _passBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                LoginButton_Click(this, new RoutedEventArgs());
            }
        };

        var loginButtons = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _loginButton = MakeButton("ورود", "PrimaryButton", LoginButton_Click);
        _loginButton.FontSize = 14.5;
        Grid.SetColumn(_loginButton, 0);
        loginButtons.Children.Add(_loginButton);
        _sessionButton = MakeButton("ورود با نشست PIA", "SecondaryButton", SessionButton_Click);
        _sessionButton.FontSize = 13.5;
        _sessionButton.Margin = new Thickness(8, 0, 0, 0);
        _sessionButton.ToolTip = "خواندن توکن از کلاینت رسمی PIA نصب شده روی همین سیستم، بدون درخواست شبکه";
        Grid.SetColumn(_sessionButton, 1);
        loginButtons.Children.Add(_sessionButton);
        _loginFormPanel.Children.Add(loginButtons);
        var sessionHint = Caption("اگر کلاینت رسمی PIA روی همین سیستم وارد شده باشد، بدون اینترنت و رمز وارد می شوید.");
        sessionHint.Margin = new Thickness(0, 9, 0, 0);
        _loginFormPanel.Children.Add(sessionHint);
        accountStack.Children.Add(_loginFormPanel);

        _loginMessage = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 0), FontSize = 13, Foreground = MutedBrush };
        accountStack.Children.Add(_loginMessage);
        var accountCard = MakeCard(accountStack);
        accountCard.Margin = new Thickness(0, 14, 0, 0);
        sidebar.Children.Add(accountCard);

        // tools card: ping tests + speed test
        var toolsStack = new StackPanel();
        toolsStack.Children.Add(SectionTitle("تست پینگ"));
        var testButtons = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _testDefaultButton = MakeButton("تست پیش فرض", "SecondaryButton", TestDefaultButton_Click);
        _testDefaultButton.FontSize = 13;
        _testDefaultButton.Padding = new Thickness(6, 8, 6, 8);
        Grid.SetColumn(_testDefaultButton, 0);
        testButtons.Children.Add(_testDefaultButton);
        _testAllButton = MakeButton("تست همه", "SecondaryButton", TestAllButton_Click);
        _testAllButton.FontSize = 13;
        _testAllButton.Padding = new Thickness(6, 8, 6, 8);
        _testAllButton.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_testAllButton, 1);
        testButtons.Children.Add(_testAllButton);
        _cancelTestButton = MakeButton("لغو تست", "SecondaryButton", CancelTestButton_Click);
        _cancelTestButton.FontSize = 13;
        _cancelTestButton.Padding = new Thickness(6, 8, 6, 8);
        _cancelTestButton.Margin = new Thickness(6, 0, 0, 0);
        _cancelTestButton.IsEnabled = false;
        Grid.SetColumn(_cancelTestButton, 2);
        testButtons.Children.Add(_cancelTestButton);
        toolsStack.Children.Add(testButtons);
        _testProgress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 11, 0, 0) };
        toolsStack.Children.Add(_testProgress);
        _testStatusText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0),
            Text = "",
        };
        toolsStack.Children.Add(_testStatusText);

        var divider = new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 15, 0, 13) };
        toolsStack.Children.Add(divider);

        toolsStack.Children.Add(SectionTitle("تست سرعت"));
        var sizeLabel = Caption("حجم دانلود برای هر سرور (مگابایت)");
        sizeLabel.Margin = new Thickness(0, 9, 0, 0);
        toolsStack.Children.Add(sizeLabel);
        var sizeButtons = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        long[] sizeChoices = { 5_000_000, 20_000_000, 50_000_000, 100_000_000 };
        string[] sizeLabels = { "5", "20", "50", "100" };
        for (int i = 0; i < sizeChoices.Length; i++)
        {
            sizeButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            long choice = sizeChoices[i];
            var button = new Button
            {
                Content = sizeLabels[i],
                Style = (Style)FindResource("SegmentedButton"),
                FontSize = 13,
                Padding = new Thickness(4, 7, 4, 7),
                Margin = new Thickness(i == 0 ? 0 : 5, 0, 0, 0),
            };
            AutomationProperties.SetName(button, "حجم تست سرعت " + sizeLabels[i] + " مگابایت");
            button.Click += (_, _) => SetSpeedDownloadBytes(choice, updateBox: true);
            _speedSizeButtons[choice] = button;
            Grid.SetColumn(button, i);
            sizeButtons.Children.Add(button);
        }
        toolsStack.Children.Add(sizeButtons);
        var customSizeRow = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        customSizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        customSizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customSizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var customSizeLabel = Caption("عدد دلخواه:");
        customSizeLabel.VerticalAlignment = VerticalAlignment.Center;
        customSizeLabel.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(customSizeLabel, 0);
        customSizeRow.Children.Add(customSizeLabel);
        _speedSizeBox = new TextBox
        {
            Text = SpeedTester.FormatSizeMb(_speedDownloadBytes),
            Height = 32,
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "عدد بین 1 تا 500 مگابایت",
        };
        AutomationProperties.SetName(_speedSizeBox, "حجم دلخواه تست سرعت به مگابایت");
        _speedSizeBox.TextChanged += (_, _) =>
        {
            if (SpeedTester.TryParseSizeMb(_speedSizeBox.Text, out var parsed)) SetSpeedDownloadBytes(parsed, updateBox: false);
        };
        Grid.SetColumn(_speedSizeBox, 1);
        customSizeRow.Children.Add(_speedSizeBox);
        var sizeUnitLabel = Caption("مگابایت (1 تا 500)");
        sizeUnitLabel.VerticalAlignment = VerticalAlignment.Center;
        sizeUnitLabel.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(sizeUnitLabel, 2);
        customSizeRow.Children.Add(sizeUnitLabel);
        toolsStack.Children.Add(customSizeRow);
        _speedUsageText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0),
        };
        toolsStack.Children.Add(_speedUsageText);
        var speedButtons = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _speedTestButton = MakeButton("تست سرعت سرور انتخاب شده", "SecondaryButton", SpeedTestButton_Click);
        _speedTestButton.FontSize = 13;
        _speedTestButton.Padding = new Thickness(6, 8, 6, 8);
        Grid.SetColumn(_speedTestButton, 0);
        speedButtons.Children.Add(_speedTestButton);
        _cancelSpeedButton = MakeButton("لغو تست سرعت", "SecondaryButton", CancelSpeedButton_Click);
        _cancelSpeedButton.FontSize = 13;
        _cancelSpeedButton.Padding = new Thickness(6, 8, 6, 8);
        _cancelSpeedButton.Margin = new Thickness(6, 0, 0, 0);
        _cancelSpeedButton.IsEnabled = false;
        Grid.SetColumn(_cancelSpeedButton, 1);
        speedButtons.Children.Add(_cancelSpeedButton);
        toolsStack.Children.Add(speedButtons);
        _speedProgress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 11, 0, 0) };
        toolsStack.Children.Add(_speedProgress);
        _speedStatusText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0),
            Text = "برای تست سرعت یک سرور را از فهرست انتخاب کنید.",
        };
        toolsStack.Children.Add(_speedStatusText);
        var toolsCard = MakeCard(toolsStack);
        toolsCard.Margin = new Thickness(0, 14, 0, 0);
        sidebar.Children.Add(toolsCard);

        var sidebarScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = sidebar,
        };
        Grid.SetColumn(sidebarScroll, 0);
        _dashboardHost.Children.Add(sidebarScroll);

        // main card: server list
        var listGrid = new Grid();
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // search/favorites toolbar
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // sorting + country
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // column headers
        listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // rows
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer + legend

        var listHeader = new Grid();
        listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var serversTitle = SectionTitle("سرورها");
        Grid.SetColumn(serversTitle, 0);
        listHeader.Children.Add(serversTitle);
        _listNote = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 10, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(_listNote, 1);
        listHeader.Children.Add(_listNote);
        _refreshButton = MakeButton("بروزرسانی فهرست", "SecondaryButton", RefreshButton_Click);
        _refreshButton.FontSize = 13;
        _refreshButton.Padding = new Thickness(12, 7, 12, 7);
        Grid.SetColumn(_refreshButton, 2);
        listHeader.Children.Add(_refreshButton);
        Grid.SetRow(listHeader, 0);
        listGrid.Children.Add(listHeader);

        // compact search box with inline clear button + favorites checkbox + last update text
        var toolbarRow = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        toolbarRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbarRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbarRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbarRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var searchHost = new Grid { Width = 230, VerticalAlignment = VerticalAlignment.Center };
        searchHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _searchBox = new TextBox { VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_searchBox, "جستجو در سرورها");
        _searchBox.ToolTip = "جستجو در منطقه، کشور، IP یا نام سرور";
        _searchBox.TextChanged += (_, _) =>
        {
            UpdateSearchUi();
            ApplyFilter();
        };
        _searchBox.GotKeyboardFocus += (_, _) => UpdateSearchUi();
        _searchBox.LostKeyboardFocus += (_, _) => UpdateSearchUi();
        Grid.SetColumn(_searchBox, 0);
        searchHost.Children.Add(_searchBox);
        _searchPlaceholder = new TextBlock
        {
            Text = "جستجو در سرورها",
            Foreground = MutedBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
            IsHitTestVisible = false,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(_searchPlaceholder, 0);
        searchHost.Children.Add(_searchPlaceholder);
        _searchClearButton = new Button
        {
            Content = "✕",
            Style = (Style)FindResource("GhostButton"),
            FontSize = 13,
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = "پاک کردن جستجو",
            Visibility = Visibility.Collapsed,
            Focusable = false,
        };
        AutomationProperties.SetName(_searchClearButton, "پاک کردن جستجو");
        _searchClearButton.Click += (_, _) =>
        {
            _searchBox.Text = "";
            _searchBox.Focus();
        };
        Grid.SetColumn(_searchClearButton, 1);
        searchHost.Children.Add(_searchClearButton);
        Grid.SetColumn(searchHost, 0);
        toolbarRow.Children.Add(searchHost);
        _favOnlyCheck = new CheckBox { Content = "فقط علاقه مندی ها", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        _favOnlyCheck.Checked += (_, _) => ApplyFilter();
        _favOnlyCheck.Unchecked += (_, _) => ApplyFilter();
        Grid.SetColumn(_favOnlyCheck, 1);
        toolbarRow.Children.Add(_favOnlyCheck);
        _lastUpdatedText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(_lastUpdatedText, 3);
        toolbarRow.Children.Add(_lastUpdatedText);
        Grid.SetRow(toolbarRow, 1);
        listGrid.Children.Add(toolbarRow);

        // segmented sorting buttons on the right, country picker on the left
        var filterRow = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sortLabel = Caption("مرتب سازی");
        sortLabel.VerticalAlignment = VerticalAlignment.Center;
        sortLabel.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(sortLabel, 0);
        filterRow.Children.Add(sortLabel);
        var sortPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < SortButtonDefs.Length; i++)
        {
            var def = SortButtonDefs[i];
            var button = new Button
            {
                Content = def.Label,
                Style = (Style)FindResource("SegmentedButton"),
                Margin = new Thickness(i == 0 ? 0 : 6, 0, 0, 0),
            };
            AutomationProperties.SetName(button, "مرتب سازی " + def.Label);
            var mode = def.Mode;
            button.Click += (_, _) => SetSortMode(mode);
            _sortButtons[mode] = button;
            sortPanel.Children.Add(button);
        }
        Grid.SetColumn(sortPanel, 1);
        filterRow.Children.Add(sortPanel);

        var countryLabel = Caption("کشور");
        countryLabel.VerticalAlignment = VerticalAlignment.Center;
        countryLabel.Margin = new Thickness(12, 0, 8, 0);
        Grid.SetColumn(countryLabel, 3);
        filterRow.Children.Add(countryLabel);
        _countryButtonText = new TextBlock
        {
            Text = "همه کشورها",
            FontSize = 13.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _countryButton = new Button
        {
            Content = _countryButtonText,
            Style = (Style)FindResource("SecondaryButton"),
            MinWidth = 190,
            MaxWidth = 250,
            Padding = new Thickness(12, 7, 12, 7),
            ToolTip = "انتخاب کشور برای فیلتر سرورها",
        };
        AutomationProperties.SetName(_countryButton, "فیلتر کشور");
        _countryButton.Click += CountryButton_Click;
        Grid.SetColumn(_countryButton, 4);
        filterRow.Children.Add(_countryButton);
        Grid.SetRow(filterRow, 2);
        listGrid.Children.Add(filterRow);

        // country picker popup with its own search box
        _countrySearchBox = new TextBox { Style = (Style)FindResource(typeof(TextBox)), Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(_countrySearchBox, "جستجوی کشور");
        _countrySearchBox.ToolTip = "جستجوی کشور به فارسی یا انگلیسی";
        _countrySearchBox.TextChanged += (_, _) => RefreshCountryList();
        _countryListPanel = new StackPanel();
        var countryListScroll = new ScrollViewer
        {
            Content = _countryListPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 300,
        };
        var popupGrid = new Grid();
        popupGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        popupGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_countrySearchBox, 0);
        popupGrid.Children.Add(_countrySearchBox);
        Grid.SetRow(countryListScroll, 1);
        popupGrid.Children.Add(countryListScroll);
        var popupRoot = new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8),
            Width = 310,
            Child = popupGrid,
            FlowDirection = FlowDirection.RightToLeft,
        };
        TextElement.SetFontFamily(popupRoot, UiTheme.LoadAppFont());
        TextElement.SetFontSize(popupRoot, UiTheme.BaseFontSize);
        popupRoot.Resources.MergedDictionaries.Add(UiTheme.LoadResources());
        _countryPopup = new Popup
        {
            PlacementTarget = _countryButton,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            VerticalOffset = 4,
            Child = popupRoot,
        };
        _countrySearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _countryPopup.IsOpen = false;
                e.Handled = true;
            }
        };

        // table header: sortable buttons + mouse resizable column splitters
        _headerGrid = BuildGridRow(isHeader: true);
        _headerGrid.MinHeight = 44;
        _headerGrid.Background = Brushes.Transparent;
        for (int i = 0; i < HeaderColumnDefs.Length; i++)
        {
            int logical = i;
            var def = HeaderColumnDefs[logical];
            var headerText = new TextBlock
            {
                Text = def.Label,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var button = new Button
            {
                Content = headerText,
                Style = (Style)FindResource("ColumnHeaderButton"),
                ToolTip = "برای مرتب سازی کلیک کنید؛ راست کلیک برای جابه‌جایی ستون",
            };
            AutomationProperties.SetName(button, "مرتب سازی بر اساس " + def.Label);
            var mode = def.Mode;
            button.Click += (_, _) => OnHeaderSortClicked(mode);
            var moveMenu = new ContextMenu
            {
                FlowDirection = FlowDirection.RightToLeft,
                Style = (Style)FindResource(typeof(ContextMenu)),
                FontFamily = UiTheme.LoadAppFont(),
                FontSize = UiTheme.BaseFontSize,
            };
            var moveBefore = new MenuItem { Header = "انتقال به قبل", Style = (Style)FindResource(typeof(MenuItem)), FlowDirection = FlowDirection.RightToLeft };
            moveBefore.Click += (_, _) => MoveColumn(logical, -1);
            moveMenu.Items.Add(moveBefore);
            var moveAfter = new MenuItem { Header = "انتقال به بعد", Style = (Style)FindResource(typeof(MenuItem)), FlowDirection = FlowDirection.RightToLeft };
            moveAfter.Click += (_, _) => MoveColumn(logical, 1);
            moveMenu.Items.Add(moveAfter);
            button.ContextMenu = moveMenu;
            _sortHeaderButtons[mode] = button;
            _sortHeaderLabels[mode] = def.Label;
            Grid.SetColumn(button, DataColumn(VisualColumn(logical)));
            _headerGrid.Children.Add(button);
        }
        for (int i = 1; i < ColumnCount; i++)
        {
            var splitter = new GridSplitter
            {
                Style = (Style)FindResource(typeof(GridSplitter)),
                ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                Focusable = false,
                ToolTip = "برای تغییر عرض ستون بکشید",
            };
            Grid.SetColumn(splitter, i * 2 - 1);
            splitter.DragDelta += (_, _) => SyncColumnWidthsFromHeader();
            splitter.DragCompleted += (_, _) => SyncColumnWidthsFromHeader();
            _headerGrid.Children.Add(splitter);
        }
        _headerScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Content = _headerGrid,
        };
        var tableHeaderBorder = new Border
        {
            Background = PanelAltBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 12, 0, 0),
            Child = _headerScroll,
            ClipToBounds = true,
        };
        Grid.SetRow(tableHeaderBorder, 3);
        listGrid.Children.Add(tableHeaderBorder);

        _rowsCanvas = new Canvas();
        _rowsScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 4, 0, 0),
            Content = _rowsCanvas,
        };
        _rowsScroll.ScrollChanged += (_, e) =>
        {
            if (Math.Abs(e.HorizontalChange) > 0.01)
            {
                _headerScroll.ScrollToHorizontalOffset(e.HorizontalOffset);
            }
            UpdateVirtualRows(false);
        };
        _rowsScroll.SizeChanged += (_, _) => UpdateVirtualRows(false);
        Grid.SetRow(_rowsScroll, 4);
        listGrid.Children.Add(_rowsScroll);

        var footerGrid = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _footerText = new TextBlock { Foreground = MutedBrush, FontSize = 13 };
        Grid.SetColumn(_footerText, 0);
        footerGrid.Children.Add(_footerText);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        legend.Children.Add(LegendItem("سریع", SuccessBrush));
        legend.Children.Add(LegendItem("متوسط", LatencyMediumBrush));
        legend.Children.Add(LegendItem("کند", ErrorBrush));
        Grid.SetColumn(legend, 1);
        footerGrid.Children.Add(legend);
        Grid.SetRow(footerGrid, 5);
        listGrid.Children.Add(footerGrid);

        var listCard = MakeCard(listGrid);
        Grid.SetColumn(listCard, 2);
        _dashboardHost.Children.Add(listCard);
        UpdateRowsCanvasSize();

        // --- events (log) tab
        _logHost = new Grid { Visibility = Visibility.Collapsed };
        _logHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _logHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _logHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var logHeader = new Grid();
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        logHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logTitle = SectionTitle("رویدادهای مهم");
        Grid.SetColumn(logTitle, 0);
        logHeader.Children.Add(logTitle);
        _logNote = Caption("فقط رویدادهای مهم برنامه نمایش داده می شوند.");
        _logNote.VerticalAlignment = VerticalAlignment.Center;
        _logNote.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(_logNote, 1);
        logHeader.Children.Add(_logNote);
        var copyLogButton = MakeButton("کپی گزارش", "SecondaryButton", CopyLogButton_Click);
        copyLogButton.FontSize = 13;
        copyLogButton.Padding = new Thickness(12, 7, 12, 7);
        Grid.SetColumn(copyLogButton, 2);
        logHeader.Children.Add(copyLogButton);
        var refreshLogButton = MakeButton("بروزرسانی", "SecondaryButton", RefreshLogButton_Click);
        refreshLogButton.FontSize = 13;
        refreshLogButton.Padding = new Thickness(12, 7, 12, 7);
        refreshLogButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(refreshLogButton, 3);
        logHeader.Children.Add(refreshLogButton);
        Grid.SetRow(logHeader, 0);
        _logHost.Children.Add(logHeader);

        var logHint = Caption("رویدادهای اتصال، ورود، خطاها و هشدارهای مهم اینجا نگه داشته می شوند.");
        logHint.Margin = new Thickness(0, 8, 0, 0);
        Grid.SetRow(logHint, 1);
        _logHost.Children.Add(logHint);

        var logScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _logStack = new StackPanel();
        logScroll.Content = _logStack;
        var logCard = MakeCard(logScroll);
        logCard.Margin = new Thickness(0, 12, 0, 0);
        Grid.SetRow(logCard, 2);
        _logHost.Children.Add(logCard);
        _vpnHost.Children.Add(_logHost);

        Content = root;

        if (Enum.TryParse<ServerSortMode>(initialSettings.SortMode, true, out var restoredSort) && Enum.IsDefined(restoredSort))
        {
            _sortMode = restoredSort;
            _sortDescending = initialSettings.SortDescending;
        }
        _selectedCountryCode = initialSettings.SelectedCountryCode;
        _searchBox.Text = initialSettings.SearchText;
        _favOnlyCheck.IsChecked = initialSettings.FavoritesOnly;
        UpdateSearchUi();
        UpdateSortIndicators();
        if (initialSettings.ShowLogTab) SelectTab(true);
        if (initialSettings.WindowMaximized && !_activePageHome) WindowState = WindowState.Maximized;
        UpdatePageVisibility();
        UpdateHomeServers();
        UpdateHomeView();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _ipTimer.Tick += async (_, _) => { if (IsVisible) await RefreshPublicIpAsync(); };
        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statsTimer.Tick += async (_, _) => { if (IsVisible) await RefreshTunnelStatsAsync(); };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                _ = RefreshServersAsync();
                e.Handled = true;
            }
        };

        Loaded += async (_, _) =>
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (!IsLoaded) return;
            UpdateLoginState();
            UpdateStatus();
            UpdateSearchUi();
            UpdateSortIndicators();
            _statusTimer.Start();
            _ipTimer.Start();
            _statsTimer.Start();
            await Task.WhenAll(RefreshServersAsync(), RefreshPublicIpAsync(), RefreshTunnelStatsAsync());
            UpdateSpeedUi();
            if (_logHost.Visibility == Visibility.Visible) RefreshLogTab();
        };
        Closing += (_, _) => SaveUiState();
        Closed += (_, _) =>
        {
            _statusTimer.Stop();
            _ipTimer.Stop();
            _statsTimer.Stop();
            try { _testCts?.Cancel(); } catch { }
            try { _speedCts?.Cancel(); } catch { }
        };
        Activated += (_, _) =>
        {
            UpdateStatus();
            if (_logHost.Visibility == Visibility.Visible) RefreshLogTab();
        };
    }

    public void ShowLogTab()
    {
        SelectTab(true);
    }

    private Grid BuildHomeView()
    {
        var host = new Grid { Margin = new Thickness(18, 8, 18, 14) };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        var stack = new StackPanel();

        var statusRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 8),
        };
        _homeStatusDot = new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = MutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9, 0),
        };
        _homeStatusText = new TextBlock
        {
            Text = "قطع",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        };
        statusRow.Children.Add(_homeStatusDot);
        statusRow.Children.Add(_homeStatusText);
        stack.Children.Add(statusRow);

        _homePowerIcon = new ShapePath
        {
            Data = Geometry.Parse("M 12,2 L 12,12 M 18.36,6.64 A 9,9 0 1 1 5.64,6.64"),
            Stroke = AccentBrush,
            StrokeThickness = 2.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 46,
            Height = 46,
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true,
        };
        _homePowerButton = new Button
        {
            Style = (Style)FindResource("PowerButton"),
            Content = _homePowerIcon,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 4),
        };
        AutomationProperties.SetName(_homePowerButton, "دکمه اتصال");
        _homePowerButton.Click += async (_, _) => await HomePowerAsync();
        stack.Children.Add(_homePowerButton);

        _homeCancelButton = MakeButton("قطع اتصال", "SecondaryButton", async (_, _) => await DisconnectAsyncCore());
        _homeCancelButton.HorizontalAlignment = HorizontalAlignment.Center;
        _homeCancelButton.MinWidth = 120;
        _homeCancelButton.Margin = new Thickness(0, 2, 0, 0);
        _homeCancelButton.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(_homeCancelButton, "قطع اتصال");
        stack.Children.Add(_homeCancelButton);

        _homeHintText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
            Text = "در حال بارگذاری وضعیت…",
        };
        stack.Children.Add(_homeHintText);

        _homeVpnActionButton = MakeButton("رفتن به بخش VPN", "SecondaryButton", (_, _) => ShowPage(false));
        _homeVpnActionButton.HorizontalAlignment = HorizontalAlignment.Center;
        _homeVpnActionButton.Margin = new Thickness(0, 8, 0, 0);
        _homeVpnActionButton.Visibility = Visibility.Collapsed;
        stack.Children.Add(_homeVpnActionButton);

        var lastCaption = Caption("آخرین سرور متصل شده");
        lastCaption.Margin = new Thickness(2, 16, 2, 0);
        stack.Children.Add(lastCaption);
        _homeLastServerText = new TextBlock
        {
            Text = "—",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _homeLastServerButton = new Button
        {
            Content = _homeLastServerText,
            Style = (Style)FindResource("SegmentedButton"),
            Margin = new Thickness(0, 7, 0, 0),
            Padding = new Thickness(10, 9, 10, 9),
            IsEnabled = false,
        };
        AutomationProperties.SetName(_homeLastServerButton, "آخرین سرور متصل شده");
        _homeLastServerButton.Click += (_, _) => SelectHomeTarget(_homeLastTarget);
        stack.Children.Add(_homeLastServerButton);

        var favCaption = Caption("سرورهای منتخب شما");
        favCaption.Margin = new Thickness(2, 14, 2, 0);
        stack.Children.Add(favCaption);
        _homeFavoritesPanel = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        stack.Children.Add(_homeFavoritesPanel);
        scroll.Content = stack;
        host.Children.Add(scroll);
        return host;
    }

    private Border BuildNavRail()
    {
        var border = new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
        Grid.SetColumn(border, 1);
        var stack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6, 14, 6, 0),
        };
        _homeNavButton = BuildRailButton("Home", "M 12,2 L 12,12 M 18.36,6.64 A 9,9 0 1 1 5.64,6.64",
            (_, _) => ShowPage(true), "صفحه Home", out _homeNavIcon, out _homeNavLabel);
        _vpnNavButton = BuildRailButton("VPN", "M 7,11 L 7,7 A 5,5 0 0 1 17,7 L 17,11 M 5,11 L 19,11 L 19,20 L 5,20 Z",
            (_, _) => ShowPage(false), "بخش VPN", out _vpnNavIcon, out _vpnNavLabel);
        stack.Children.Add(_homeNavButton);
        stack.Children.Add(_vpnNavButton);
        border.Child = stack;
        return border;
    }

    private Button BuildRailButton(string label, string geometry, RoutedEventHandler click, string automationName, out ShapePath icon, out TextBlock labelText)
    {
        var iconPath = new ShapePath
        {
            Data = Geometry.Parse(geometry),
            Stroke = MutedBrush,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 22,
            Height = 22,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            SnapsToDevicePixels = true,
        };
        var text = new TextBlock
        {
            Text = label,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = MutedBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        };
        var content = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        content.Children.Add(iconPath);
        content.Children.Add(text);
        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource("GhostButton"),
            Width = 64,
            Height = 72,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, automationName);
        button.Click += click;
        icon = iconPath;
        labelText = text;
        return button;
    }

    private void UpdateNavSelection()
    {
        if (_homeNavButton is null || _vpnNavButton is null) return;
        SetRailState(_homeNavButton, _homeNavIcon, _homeNavLabel, _activePageHome);
        SetRailState(_vpnNavButton, _vpnNavIcon, _vpnNavLabel, !_activePageHome);
    }

    private static void SetRailState(Button button, ShapePath icon, TextBlock label, bool active)
    {
        button.Background = active ? SelectionBrush : Brushes.Transparent;
        button.BorderBrush = active ? AccentBrush : Brushes.Transparent;
        icon.Stroke = active ? AccentBrush : MutedBrush;
        label.Foreground = active ? AccentBrush : MutedBrush;
    }

    private void UpdatePageVisibility()
    {
        if (_homeHost is null || _vpnHost is null) return;
        _homeHost.Visibility = _activePageHome ? Visibility.Visible : Visibility.Collapsed;
        _vpnHost.Visibility = _activePageHome ? Visibility.Collapsed : Visibility.Visible;
        if (_headerTabRow is not null)
        {
            _headerTabRow.Visibility = _activePageHome ? Visibility.Collapsed : Visibility.Visible;
        }
        UpdateNavSelection();
    }

    private void ShowPage(bool home)
    {
        try
        {
            if (_activePageHome == home)
            {
                UpdatePageVisibility();
                if (home) { UpdateHomeServers(); UpdateHomeView(); }
                return;
            }
            Rect current = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (current.IsEmpty || current.Width <= 0 || current.Height <= 0)
            {
                current = new Rect(Left, Top, Width, Height);
            }
            SaveUiState();
            var settings = SettingsStore.Load();
            _fullMaximized = settings.WindowMaximized;
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            _activePageHome = home;
            double targetW, targetH, minW, minH, defW, defH;
            if (home)
            {
                minW = MainLogic.HomeMinWindowWidth;
                minH = MainLogic.HomeMinWindowHeight;
                defW = MainLogic.HomeDefaultWindowWidth;
                defH = MainLogic.HomeDefaultWindowHeight;
                targetW = settings.HomeWindowWidth ?? defW;
                targetH = settings.HomeWindowHeight ?? defH;
            }
            else
            {
                minW = MainLogic.MinWindowWidth;
                minH = MainLogic.MinWindowHeight;
                defW = MainLogic.DefaultWindowWidth;
                defH = MainLogic.DefaultWindowHeight;
                targetW = settings.WindowWidth ?? defW;
                targetH = settings.WindowHeight ?? defH;
            }
            MinWidth = minW;
            MinHeight = minH;
            var placement = MainLogic.ClampWindowBounds(
                current.Left, current.Top, targetW, targetH,
                SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight,
                minW, minH, defW, defH);
            Left = placement.Left;
            Top = placement.Top;
            Width = placement.Width;
            Height = placement.Height;
            if (!home && _fullMaximized) WindowState = WindowState.Maximized;
            UpdatePageVisibility();
            if (home)
            {
                UpdateHomeServers();
                UpdateHomeView();
            }
            else
            {
                UpdateSortIndicators();
                UpdateStatus();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8001", "switching page failed: " + ex.GetType().Name);
        }
    }

    private void UpdateHomeServers()
    {
        if (_homeLastServerButton is null || _homeFavoritesPanel is null) return;
        var settings = SettingsStore.Load();
        var lastRegion = !string.IsNullOrWhiteSpace(settings.LastServerRegion) ? settings.LastServerRegion : settings.LastRegion;
        _homeLastTarget = MainLogic.ResolveLastConnectedTarget(_allTargets, lastRegion, settings.LastServerIp, settings.LastServerCn);
        if (_homeLastTarget is null)
        {
            var status = GetStatusSafe();
            if (status.Connected)
            {
                _homeLastTarget = _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status));
            }
        }
        _homeFavoriteTargets = MainLogic.ResolveHomeFavoriteTargets(_allTargets, settings.Favorites, 4);
        if (_homePinnedKey.Length > 0)
        {
            var candidates = new List<ServerTarget>();
            if (_homeLastTarget is not null) candidates.Add(_homeLastTarget);
            candidates.AddRange(_homeFavoriteTargets);
            var pinned = candidates.FirstOrDefault(t => string.Equals(t.Key, _homePinnedKey, StringComparison.OrdinalIgnoreCase));
            if (pinned is not null) _homeTarget = pinned;
            else { _homePinnedKey = ""; _homeTarget = null; }
        }
        if (string.IsNullOrEmpty(_homePinnedKey) || _homeTarget is null)
        {
            _homeTarget = _homeLastTarget ?? _homeFavoriteTargets.FirstOrDefault();
        }
        bool lastSelected = _homeLastTarget is not null && _homeTarget is not null &&
                            string.Equals(_homeLastTarget.Key, _homeTarget.Key, StringComparison.OrdinalIgnoreCase);
        _homeLastServerButton.IsEnabled = _homeLastTarget is not null;
        _homeLastServerButton.Style = (Style)FindResource(lastSelected ? "SegmentedButtonActive" : "SegmentedButton");
        _homeLastServerText.Text = _homeLastTarget is null ? "—" : MainLogic.Ltr(DisplayNameFor(_homeLastTarget));
        _homeFavoritesPanel.Children.Clear();
        if (_homeFavoriteTargets.Count == 0)
        {
            _homeFavoritesPanel.Children.Add(new TextBlock
            {
                Text = "هنوز سروری در بخش VPN ستاره نکرده اید.",
                Foreground = MutedBrush,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4),
            });
        }
        else
        {
            foreach (var target in _homeFavoriteTargets)
            {
                bool selected = _homeTarget is not null && string.Equals(target.Key, _homeTarget.Key, StringComparison.OrdinalIgnoreCase);
                var button = new Button
                {
                    Style = (Style)FindResource(selected ? "SegmentedButtonActive" : "SegmentedButton"),
                    Margin = new Thickness(0, 0, 0, 6),
                    Padding = new Thickness(10, 8, 10, 8),
                    Content = new TextBlock
                    {
                        Text = MainLogic.Ltr(DisplayNameFor(target)),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                };
                AutomationProperties.SetName(button, "انتخاب سرور " + DisplayNameFor(target));
                var captured = target;
                button.Click += (_, _) => SelectHomeTarget(captured);
                _homeFavoritesPanel.Children.Add(button);
            }
        }
        UpdateHomeControls(GetStatusSafe());
    }

    private void SelectHomeTarget(ServerTarget? target)
    {
        if (target is null) return;
        _homePinnedKey = target.Key;
        _homeTarget = target;
        SelectTarget(target);
        UpdateHomeServers();
        UpdateHomeView();
    }

    private async Task HomePowerAsync()
    {
        if (_connectBusy && _connecting)
        {
            await DisconnectAsyncCore();
            return;
        }
        if (_connectBusy) return;
        var status = GetStatusSafe();
        if (status.Connected || TrayLogic.NeedsDisconnectPrompt(status))
        {
            await DisconnectAsyncCore();
            return;
        }
        if (string.IsNullOrEmpty(CredentialStore.LoadUsername()))
        {
            ShowPage(false);
            return;
        }
        var target = _homeTarget;
        if (target is null)
        {
            ShowPage(false);
            return;
        }
        SelectTarget(target);
        await ConnectSelectedAsync();
    }

    private void UpdateHomeView()
    {
        if (_homePowerButton is null) return;
        UpdateHomeControls(GetStatusSafe());
    }

    private void UpdateHomeControls(QuickStatus status)
    {
        if (_homePowerButton is null) return;
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());
        bool connecting = _connectBusy && _connecting;
        bool disconnecting = _connectBusy && !_connecting;
        bool hasConnection = status.Connected || TrayLogic.NeedsDisconnectPrompt(status);
        bool powerEnabled = connecting ? !_cancelRequested
            : (disconnecting ? false
            : (hasConnection ? true : (loggedIn && _homeTarget is not null)));
        Brush stateBrush = connecting ? AccentBrush
            : (status.Connected ? SuccessBrush
            : (TrayLogic.NeedsDisconnectPrompt(status) ? AccentBrush
            : (powerEnabled ? AccentBrush : MutedBrush)));
        _homePowerButton.IsEnabled = powerEnabled;
        _homePowerButton.BorderBrush = stateBrush;
        _homePowerIcon.Stroke = stateBrush;
        _homePowerButton.ToolTip = connecting ? "لغو اتصال"
            : (disconnecting ? "در حال قطع اتصال"
            : (hasConnection ? "قطع اتصال"
            : (powerEnabled ? "اتصال"
            : (!loggedIn ? "برای اتصال وارد شوید" : (_homeTarget is null ? "سروری انتخاب نشده است" : "اتصال")))));
        _homeCancelButton.Visibility = connecting ? Visibility.Visible : Visibility.Collapsed;
        _homeCancelButton.IsEnabled = connecting && !_cancelRequested;
        _homeCancelButton.Content = _cancelRequested ? "در حال لغو اتصال…" : "قطع اتصال";
        if (connecting)
        {
            _homeHintText.Text = _cancelRequested ? "در حال لغو اتصال…" : "برای لغو اتصال دکمه قطع اتصال را بزنید.";
        }
        else if (disconnecting)
        {
            _homeHintText.Text = "در حال قطع اتصال…";
        }
        else if (status.Connected)
        {
            _homeHintText.Text = "";
        }
        else if (TrayLogic.NeedsDisconnectPrompt(status))
        {
            _homeHintText.Text = "باقیمانده اتصال قبلی باید پاک شود؛ دکمه Power را بزنید.";
        }
        else if (!loggedIn)
        {
            _homeHintText.Text = "برای اتصال ابتدا وارد حساب کاربری شوید.";
        }
        else if (_homeTarget is null)
        {
            _homeHintText.Text = "سروری انتخاب نشده است. در بخش VPN یک سرور انتخاب کنید یا آن را ستاره کنید.";
        }
        else
        {
            _homeHintText.Text = "سرور انتخاب شده: " + MainLogic.Ltr(DisplayNameFor(_homeTarget));
        }
        bool needVpnAction = !connecting && !disconnecting && !status.Connected && !TrayLogic.NeedsDisconnectPrompt(status) &&
                             (!loggedIn || _homeTarget is null);
        _homeVpnActionButton.Visibility = needVpnAction ? Visibility.Visible : Visibility.Collapsed;
        _homeVpnActionButton.Content = !loggedIn ? "ورود در بخش VPN" : "انتخاب سرور در VPN";
    }

    private void SelectTab(bool showLog)
    {
        _logHost.Visibility = showLog ? Visibility.Visible : Visibility.Collapsed;
        _dashboardHost.Visibility = showLog ? Visibility.Collapsed : Visibility.Visible;
        _tabMainButton.Style = (Style)FindResource(showLog ? "NavButton" : "NavButtonActive");
        _tabLogButton.Style = (Style)FindResource(showLog ? "NavButtonActive" : "NavButton");
        if (showLog)
        {
            RefreshLogTab();
        }
    }

    private void RefreshLogTab()
    {
        _logStack.Children.Clear();
        var events = ImportantEvents.LoadRecent(null, 150);
        if (events.Count == 0)
        {
            _logStack.Children.Add(new TextBlock
            {
                Text = "رویداد مهمی ثبت نشده است.",
                Foreground = MutedBrush,
                FontSize = 14,
                Margin = new Thickness(4, 8, 4, 8),
            });
            return;
        }
        foreach (var item in events)
        {
            _logStack.Children.Add(BuildEventRow(item));
        }
    }

    private FrameworkElement BuildEventRow(ImportantEvent item)
    {
        var color = item.Level == "ERR" ? ErrorBrush : (item.Level == "WARN" ? AccentBrush : SuccessBrush);
        var grid = new Grid { Margin = new Thickness(4, 0, 4, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var dot = new Ellipse { Width = 9, Height = 9, Fill = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(dot, 0);
        grid.Children.Add(dot);
        var time = new TextBlock
        {
            Text = MainLogic.Ltr(item.TimeUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            Foreground = MutedBrush,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(time, 1);
        grid.Children.Add(time);
        var text = new TextBlock
        {
            Text = item.Text,
            Foreground = TextBrush,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(text, 2);
        grid.Children.Add(text);
        return new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(2, 9, 2, 9),
            Child = grid,
        };
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        var events = ImportantEvents.LoadRecent(null, 150);
        var lines = events
            .Select(ev => ev.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " | " + ev.Text)
            .ToList();
        try
        {
            Clipboard.SetText(lines.Count > 0 ? string.Join(Environment.NewLine, lines) : "رویداد مهمی ثبت نشده است.");
            _logNote.Text = "گزارش رویدادها کپی شد.";
        }
        catch
        {
            _logNote.Text = "کپی کردن گزارش ممکن نشد.";
        }
    }

    private void RefreshLogButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshLogTab();
        _logNote.Text = "فقط رویدادهای مهم برنامه نمایش داده می شوند.";
    }

    private Button MakeTitleBarButton(string glyphData, string styleKey, RoutedEventHandler click, string automationName)
    {
        var button = new Button
        {
            Content = UiTheme.TitleGlyph(glyphData),
            Style = (Style)FindResource(styleKey),
            Width = 46,
            Height = 36,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(button, automationName);
        button.Click += click;
        return button;
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateMaximizeGlyph()
    {
        if (_maxButton is null) return;
        _maxButton.Content = UiTheme.TitleGlyph(WindowState == WindowState.Maximized
            ? "M 4,2 L 13,2 L 13,11 M 2,4 L 11,4 L 11,13 L 2,13 Z"
            : "M 2,2 L 12,2 L 12,12 L 2,12 Z");
    }

    private Border MakeCard(FrameworkElement content)
    {
        return UiTheme.Card(content);
    }

    private Button MakeButton(string text, string styleKey, RoutedEventHandler click)
    {
        return UiTheme.MakeButton(this, text, styleKey, click);
    }

    private static StackPanel LegendItem(string label, Brush color)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        panel.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
        panel.Children.Add(new TextBlock { Text = label, Foreground = MutedBrush, FontSize = 12.5 });
        return panel;
    }

    private static TextBlock SectionTitle(string text)
    {
        return new TextBlock { Text = text, FontSize = 17.5, FontWeight = FontWeights.Bold, Foreground = TextBrush };
    }

    private static TextBlock Caption(string text)
    {
        return UiTheme.Caption(text);
    }

    private static TextBlock FieldLabel(string text)
    {
        return UiTheme.FieldLabel(text);
    }

    private async void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        string user = _userBox.Text.Trim();
        string pass = _passBox.Password;
        if (user.Length == 0 || pass.Length == 0)
        {
            SetLoginMessage("نام کاربری و رمز عبور را وارد کنید.", true);
            return;
        }
        _loginButton.IsEnabled = false;
        SetLoginMessage("در حال بررسی نام کاربری و رمز عبور…", false);
        try
        {
            await PiaSession.GetTokenAsync(user, pass, forceRefresh: true);
            CredentialStore.Save(user, pass);
            _passBox.Clear();
            UpdateLoginState();
            SetLoginMessage("ورود موفق بود و رمز به صورت رمزنگاری شده ذخیره شد.", false, success: true);
        }
        catch (PiaStepException ex)
        {
            AppLog.Error("PC-2003", "login failed: " + ex.Message);
            SetLoginMessage(UserMessages.LoginFailure(ex), true);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8100", "login failed: " + ex.GetType().Name + ": " + ex.Message);
            SetLoginMessage("خطا در ورود. جزییات در بخش رویدادها ثبت شد.", true);
        }
        finally
        {
            _loginButton.IsEnabled = true;
        }
    }

    private void SessionButton_Click(object sender, RoutedEventArgs e)
    {
        var session = PiaClientSession.TryRead(null, out var error);
        if (session is null)
        {
            AppLog.Warn("PC-1002", "PIA client session import failed: " + error);
            SetLoginMessage("ورود با نشست PIA ناموفق بود: " + UserMessages.SessionImportError(error), true);
            return;
        }
        try
        {
            TokenStore.Save(session.Username, session.Token);
            CredentialStore.SaveSession(session.Username);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8101", "saving PIA client session failed: " + ex.GetType().Name + ": " + ex.Message);
            SetLoginMessage("ذخیره نشست PIA ناموفق بود.", true);
            return;
        }
        _userBox.Text = session.Username;
        _passBox.Clear();
        UpdateLoginState();
        SetLoginMessage("", false);
        AppLog.Info("PC-1000", "PIA client session imported");
    }

    private void LogoutButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CredentialStore.Clear();
            TokenStore.Delete();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-1004", "logout failed: " + ex.GetType().Name + ": " + ex.Message);
        }
        _passBox.Clear();
        UpdateLoginState();
        SetLoginMessage("از حساب خارج شدید.", false);
        AppLog.Info("PC-1000", "logged out");
    }

    private void SetLoginMessage(string text, bool isError, bool success = false)
    {
        _loginMessage.Text = text;
        _loginMessage.Foreground = isError ? ErrorBrush : (success ? SuccessBrush : MutedBrush);
    }

    private void UpdateLoginState()
    {
        try
        {
            var username = CredentialStore.LoadUsername();
            bool loggedIn = !string.IsNullOrEmpty(username);
            if (!loggedIn)
            {
                _loginStateText.Text = "وارد نشده اید.";
                _loginStateText.Foreground = MutedBrush;
            }
            else
            {
                _loginStateText.Text = "وارد شده اید: " + MainLogic.Ltr(username!);
                _loginStateText.Foreground = TextBrush;
                if (string.IsNullOrWhiteSpace(_userBox.Text)) _userBox.Text = username!;
            }
            _loginFormPanel.Visibility = loggedIn ? Visibility.Collapsed : Visibility.Visible;
            _logoutButton.Visibility = loggedIn ? Visibility.Visible : Visibility.Collapsed;
        }
        catch
        {
            _loginStateText.Text = "وضعیت ورود نامشخص است.";
        }
        UpdateConnectionButtons();
        UpdateHomeView();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshServersAsync();
    }

    private async Task RefreshServersAsync()
    {
        if (_loadingList) return;
        _loadingList = true;
        _refreshButton.IsEnabled = false;
        _listNote.Text = "در حال بروزرسانی فهرست سرورها…";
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
            _displayNames.Clear();
            foreach (var pair in loaded.Names)
            {
                _displayNames[pair.Key] = pair.Value;
            }
            var settings = SettingsStore.Load();
            if (MainLogic.MigrateFavorites(settings, _allTargets))
            {
                SettingsStore.Save(settings);
            }
            _lastConnectedKey = null;
            _listFetchedAtUtc = list.FetchedAtUtc;
            _listFromCache = list.FromCache && !list.UsingFreshCache;
            _listNote.Text = !list.FromCache
                ? "فهرست سرورها بروزرسانی شد."
                : (list.UsingFreshCache
                    ? "فهرست سرورها از نسخه ذخیره شده تازه بارگذاری شد."
                    : "بروزرسانی آنلاین ناموفق بود؛ آخرین نسخه ذخیره شده استفاده شد.");
            UpdateCountryOptions();
            ApplyFilter();
            UpdateStatus();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-2002", "server list refresh failed in window: " + ex.GetType().Name);
            _listNote.Text = _allTargets.Count > 0
                ? "بروزرسانی فهرست سرورها ناموفق بود؛ فهرست قبلی حفظ شد."
                : "بروزرسانی فهرست سرورها ناموفق بود.";
            if (_allTargets.Count == 0)
            {
                _orderedTargets.Clear();
                _rowsCanvas.Children.Clear();
                _rowBorders.Clear();
                _rowGrids.Clear();
                _virtualFirst = -1;
                _virtualLast = -1;
                UpdateRowsCanvasSize();
                _footerText.Text = "سروری نمایش داده نشد.";
            }
        }
        finally
        {
            _loadingList = false;
            _refreshButton.IsEnabled = true;
            UpdateLastUpdatedText();
            UpdateHomeServers();
        }
    }

    private void UpdateCountryOptions()
    {
        _countryOptions = MainLogic.BuildCountryOptions(_allTargets);
        if (_selectedCountryCode.Length > 0 && !_countryOptions.Any(o => string.Equals(o.Code, _selectedCountryCode, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedCountryCode = "";
        }
        UpdateCountryButtonLabel();
        if (_countryPopup.IsOpen) RefreshCountryList();
    }

    private void UpdateCountryButtonLabel()
    {
        var selected = _countryOptions.FirstOrDefault(o => string.Equals(o.Code, _selectedCountryCode, StringComparison.OrdinalIgnoreCase));
        if (selected is null || selected.Code.Length == 0)
        {
            _countryButtonText.Text = "همه کشورها";
            return;
        }
        _countryButtonText.Text = MainLogic.Ltr(selected.Label);
    }

    private void CountryButton_Click(object sender, RoutedEventArgs e)
    {
        _countryPopup.IsOpen = !_countryPopup.IsOpen;
        if (_countryPopup.IsOpen)
        {
            _countrySearchBox.Text = "";
            RefreshCountryList();
            _countrySearchBox.Focus();
        }
    }

    private void RefreshCountryList()
    {
        if (_countryListPanel is null) return;
        _countryListPanel.Children.Clear();
        var options = MainLogic.FilterCountryOptions(_countryOptions, _countrySearchBox.Text);
        if (options.Count == 0)
        {
            _countryListPanel.Children.Add(new TextBlock
            {
                Text = "کشوری پیدا نشد.",
                Foreground = MutedBrush,
                FontSize = 13,
                Margin = new Thickness(10, 8, 10, 8),
            });
            return;
        }
        foreach (var option in options)
        {
            bool active = string.Equals(option.Code, _selectedCountryCode, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Style = (Style)FindResource(active ? "OptionButtonActive" : "OptionButton"),
                Content = new TextBlock
                {
                    Text = option.Code.Length == 0 ? option.Label : MainLogic.Ltr(option.Label),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            var captured = option;
            button.Click += (_, _) =>
            {
                _selectedCountryCode = captured.Code;
                _countryPopup.IsOpen = false;
                UpdateCountryButtonLabel();
                ApplyFilter();
            };
            _countryListPanel.Children.Add(button);
        }
    }

    private void UpdateSearchUi()
    {
        if (_searchClearButton is null || _searchBox is null || _searchPlaceholder is null) return;
        bool empty = string.IsNullOrEmpty(_searchBox.Text);
        _searchClearButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        _searchPlaceholder.Visibility = empty && !_searchBox.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateLastUpdatedText()
    {
        var text = "بروزرسانی: " + MainLogic.Ltr(MainLogic.FormatLastUpdated(_listFetchedAtUtc));
        if (_listFromCache) text += " (ذخیره شده)";
        _lastUpdatedText.Text = text;
        _lastUpdatedText.ToolTip = "آخرین بروزرسانی فهرست سرورها: " + MainLogic.Ltr(MainLogic.FormatLastUpdated(_listFetchedAtUtc)) +
                                   (_listFromCache ? " (نسخه ذخیره شده)" : "");
    }

    private void SetSortMode(ServerSortMode mode)
    {
        _sortMode = mode;
        _sortDescending = DefaultDescending(mode);
        ApplyFilter();
    }

    private void OnHeaderSortClicked(ServerSortMode mode)
    {
        if (_sortMode == mode)
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _sortMode = mode;
            _sortDescending = DefaultDescending(mode);
        }
        ApplyFilter();
    }

    private static bool DefaultDescending(ServerSortMode mode)
    {
        return mode is ServerSortMode.Speed or ServerSortMode.LastTest;
    }

    private void UpdateSortIndicators()
    {
        foreach (var kv in _sortHeaderButtons)
        {
            bool active = kv.Key == _sortMode;
            string label = _sortHeaderLabels[kv.Key];
            kv.Value.Content = new TextBlock
            {
                Text = active ? label + (_sortDescending ? " ▼" : " ▲") : label,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = active ? AccentBrush : TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            kv.Value.ToolTip = active
                ? (_sortDescending ? "مرتب سازی نزولی فعال است؛ برای صعودی کلیک کنید" : "مرتب سازی صعودی فعال است؛ برای نزولی کلیک کنید")
                : "برای مرتب سازی روی عنوان کلیک کنید";
        }
        foreach (var kv in _sortButtons)
        {
            kv.Value.Style = (Style)FindResource(kv.Key == _sortMode ? "SegmentedButtonActive" : "SegmentedButton");
        }
    }

    private void ApplyFilter()
    {
        if (_rowsCanvas is null) return;
        var settings = SettingsStore.Load();
        _favorites = settings.Favorites?.ToList() ?? new List<string>();
        bool favOnly = _favOnlyCheck.IsChecked == true;
        var now = DateTimeOffset.UtcNow;
        var filtered = MainLogic.FilterServerTargets(_allTargets, _searchBox.Text, favOnly, _favorites, _selectedCountryCode);
        var ordered = ServerHealthLogic.SortForDisplay(
            filtered,
            _healthStore.Records,
            now,
            ServerHealthLogic.FailureCooldown,
            _sortMode,
            _favorites,
            _sortDescending);
        _orderedTargets.Clear();
        _orderedTargets.AddRange(ordered);
        UpdateRowsCanvasSize();
        UpdateVirtualRows(true);
        _footerText.Text = "نمایش " + MainLogic.Ltr(ordered.Count.ToString(CultureInfo.InvariantCulture)) + " سرور از " +
                           MainLogic.Ltr(_allTargets.Count.ToString(CultureInfo.InvariantCulture)) + " | علاقه مندی ها: " +
                           MainLogic.Ltr(_favorites.Count.ToString(CultureInfo.InvariantCulture));
        UpdateSortIndicators();
        UpdateSpeedUi();
    }

    private void UpdateRowsCanvasSize()
    {
        if (_rowsCanvas is null) return;
        double width = MainLogic.TableWidth(_columnWidths, MainLogic.SplitterWidth);
        _rowsCanvas.Width = width;
        _rowsCanvas.Height = _orderedTargets.Count * MainLogic.RowSlotHeight;
        if (_headerGrid is not null) _headerGrid.Width = width;
    }

    private void UpdateVirtualRows(bool force)
    {
        if (_rowsCanvas is null) return;
        double viewport = _rowsScroll?.ViewportHeight ?? 0;
        double offset = _rowsScroll?.VerticalOffset ?? 0;
        var (first, last) = MainLogic.VisibleRowRange(offset, viewport, MainLogic.RowSlotHeight, _orderedTargets.Count, 3);
        if (!force && first == _virtualFirst && last == _virtualLast) return;
        _virtualFirst = first;
        _virtualLast = last;
        _rowsCanvas.Children.Clear();
        _rowBorders.Clear();
        _rowGrids.Clear();
        if (_orderedTargets.Count == 0) return;
        var now = DateTimeOffset.UtcNow;
        for (int i = first; i < last && i < _orderedTargets.Count; i++)
        {
            var target = _orderedTargets[i];
            _healthStore.Records.TryGetValue(target.Key, out var record);
            var row = BuildRow(target, MainLogic.IsFavoriteTarget(_favorites, target), record, now);
            row.Width = _rowsCanvas.Width;
            Canvas.SetLeft(row, 0);
            Canvas.SetTop(row, i * MainLogic.RowSlotHeight);
            _rowsCanvas.Children.Add(row);
        }
    }

    private int DataColumn(int logicalColumn) => logicalColumn * 2;

    private int VisualColumn(int logicalColumn)
    {
        for (int i = 0; i < _columnOrder.Length; i++)
        {
            if (_columnOrder[i] == logicalColumn) return i;
        }
        return logicalColumn;
    }

    private Grid BuildGridRow(bool isHeader = false)
    {
        var grid = new Grid { Width = MainLogic.TableWidth(_columnWidths, MainLogic.SplitterWidth) };
        for (int visual = 0; visual < ColumnCount; visual++)
        {
            int logical = _columnOrder[visual];
            if (visual > 0)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MainLogic.SplitterWidth) });
            }
            var column = new ColumnDefinition { Width = new GridLength(_columnWidths[logical]) };
            if (isHeader) column.MinWidth = MinColumnWidths[logical];
            grid.ColumnDefinitions.Add(column);
        }
        return grid;
    }

    private void SyncColumnWidthsFromHeader()
    {
        if (_headerGrid is null) return;
        for (int visual = 0; visual < ColumnCount; visual++)
        {
            int logical = _columnOrder[visual];
            var def = _headerGrid.ColumnDefinitions[DataColumn(visual)];
            double width = def.Width.IsAbsolute ? def.Width.Value : def.ActualWidth;
            _columnWidths[logical] = Math.Max(MinColumnWidths[logical], width);
            if (!def.Width.IsAbsolute || Math.Abs(def.Width.Value - _columnWidths[logical]) > 0.01)
            {
                def.Width = new GridLength(_columnWidths[logical]);
            }
        }
        UpdateRowsCanvasSize();
        foreach (var grid in _rowGrids)
        {
            ApplyColumnWidths(grid);
            grid.Width = _rowsCanvas.Width;
        }
        foreach (var border in _rowBorders.Values)
        {
            border.Width = _rowsCanvas.Width;
        }
    }

    private void ApplyColumnWidths(Grid grid)
    {
        for (int visual = 0; visual < ColumnCount; visual++)
        {
            int logical = _columnOrder[visual];
            grid.ColumnDefinitions[DataColumn(visual)].Width = new GridLength(_columnWidths[logical]);
        }
    }

    private void MoveColumn(int logical, int delta)
    {
        int visual = VisualColumn(logical);
        int target = visual + delta;
        if (target < 0 || target >= ColumnCount) return;
        int other = _columnOrder[target];
        _columnOrder[visual] = other;
        _columnOrder[target] = logical;
        if (_headerGrid is not null)
        {
            for (int v = 0; v < ColumnCount; v++)
            {
                int l = _columnOrder[v];
                var def = _headerGrid.ColumnDefinitions[DataColumn(v)];
                def.MinWidth = MinColumnWidths[l];
                def.Width = new GridLength(_columnWidths[l]);
            }
            for (int i = 0; i < HeaderColumnDefs.Length; i++)
            {
                var mode = HeaderColumnDefs[i].Mode;
                if (_sortHeaderButtons.TryGetValue(mode, out var button))
                {
                    Grid.SetColumn(button, DataColumn(VisualColumn(i)));
                }
            }
        }
        _virtualFirst = -1;
        _virtualLast = -1;
        UpdateRowsCanvasSize();
        UpdateVirtualRows(true);
        SaveUiState();
    }

    private FrameworkElement BuildRow(ServerTarget target, bool favorite, ServerHealthRecord? record, DateTimeOffset now)
    {
        var grid = BuildGridRow();
        _rowGrids.Add(grid);

        var star = new Button
        {
            Content = favorite ? "★" : "☆",
            Width = 34,
            Height = 30,
            Padding = new Thickness(0),
            FontSize = 17,
            Style = (Style)FindResource("GhostButton"),
            Foreground = favorite ? AccentBrush : MutedBrush,
            ToolTip = favorite ? "حذف سرور از علاقه مندی ها" : "افزودن سرور به علاقه مندی ها",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        star.Click += (_, _) => ToggleFavorite(target);
        Grid.SetColumn(star, DataColumn(VisualColumn(0)));
        grid.Children.Add(star);

        AddCell(grid, 1, MainLogic.Ltr(DisplayNameFor(target)), bold: true, fontSize: 14);
        AddCell(grid, 2, MainLogic.Ltr(target.Server.Ip), muted: true, fontSize: 13.5);

        var status = ServerHealthLogic.GetStatus(record, now, ServerHealthLogic.FailureCooldown);
        var statusText = status switch
        {
            HealthStatus.Healthy => "سالم",
            HealthStatus.Failed => "ناموفق",
            _ => "تست نشده",
        };
        var statusColor = status == HealthStatus.Healthy ? SuccessBrush : (status == HealthStatus.Failed ? ErrorBrush : MutedBrush);
        var statusCell = new TextBlock
        {
            Text = statusText,
            Foreground = statusColor,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(5, 0, 5, 0),
            ToolTip = record != null && !string.IsNullOrEmpty(record.Error) ? record.Error : null,
        };
        Grid.SetColumn(statusCell, DataColumn(VisualColumn(3)));
        grid.Children.Add(statusCell);

        if (status == HealthStatus.Healthy && record != null && record.LatencyMs > 0)
        {
            var latencyCell = new TextBlock
            {
                Text = MainLogic.Ltr(record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"),
                Foreground = LatencyBrush(record.LatencyMs),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 5, 0),
                ToolTip = record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " میلی ثانیه",
            };
            Grid.SetColumn(latencyCell, DataColumn(VisualColumn(4)));
            grid.Children.Add(latencyCell);
        }
        else
        {
            AddCell(grid, 4, "—", muted: true, fontSize: 13.5);
        }

        if (record != null && record.DownloadMbps > 0)
        {
            var speedCell = new TextBlock
            {
                Text = MainLogic.Ltr(record.DownloadMbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps"),
                Foreground = TextBrush,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(5, 0, 5, 0),
            };
            Grid.SetColumn(speedCell, DataColumn(VisualColumn(5)));
            grid.Children.Add(speedCell);
        }
        else
        {
            AddCell(grid, 5, "—", muted: true, fontSize: 13.5);
        }

        string lastTest = MainLogic.FormatTestTime(record?.TestedAtUtc);
        AddCell(grid, 6, lastTest, muted: true, fontSize: 13);

        bool selected = IsSelected(target);
        bool speedSelected = IsSpeedSelected(target);
        var rowBorder = new Border
        {
            Background = selected ? SelectionBrush : (speedSelected ? PanelAltBrush : Brushes.Transparent),
            CornerRadius = new CornerRadius(4),
            Child = grid,
            Cursor = Cursors.Hand,
            Padding = new Thickness(0),
            Height = MainLogic.RowMinHeight,
            MinHeight = MainLogic.RowMinHeight,
            Margin = new Thickness(0, 1, 0, 1),
        };
        rowBorder.MouseEnter += (_, _) =>
        {
            if (!IsSelected(target)) rowBorder.Background = HoverRowBrush;
        };
        rowBorder.MouseLeave += (_, _) =>
        {
            rowBorder.Background = IsSelected(target) ? SelectionBrush : (IsSpeedSelected(target) ? PanelAltBrush : Brushes.Transparent);
        };
        rowBorder.MouseLeftButtonDown += async (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                ToggleSpeedSelection(target);
                e.Handled = true;
                return;
            }
            SelectTarget(target);
            if (e.ClickCount == 2) await ConnectSelectedAsync();
        };
        rowBorder.MouseRightButtonDown += (_, _) =>
        {
            SelectTarget(target, clearSpeedSelection: false);
            rowBorder.ContextMenu = BuildRowContextMenu(target);
        };
        _rowBorders[target.Key] = rowBorder;
        return rowBorder;
    }

    private ContextMenu BuildRowContextMenu(ServerTarget target)
    {
        var menu = new ContextMenu
        {
            FlowDirection = FlowDirection.RightToLeft,
            Style = (Style)FindResource(typeof(ContextMenu)),
            FontFamily = UiTheme.LoadAppFont(),
            FontSize = UiTheme.BaseFontSize,
        };
        var status = GetStatusSafe();
        bool busy = _connectBusy || _testing || _speedTesting;
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());

        MenuItem Item(string header, bool enabled, RoutedEventHandler? click)
        {
            var item = new MenuItem
            {
                Header = header,
                Style = (Style)FindResource(typeof(MenuItem)),
                IsEnabled = enabled,
                FlowDirection = FlowDirection.RightToLeft,
            };
            if (click is not null) item.Click += click;
            return item;
        }

        void AddSeparator()
        {
            menu.Items.Add(new Separator { Style = (Style)FindResource(typeof(Separator)) });
        }

        menu.Items.Add(Item(MainLogic.Ltr(DisplayNameFor(target)) + " — " + MainLogic.Ltr(target.Server.Ip), false, null));
        AddSeparator();
        menu.Items.Add(Item("اتصال به این سرور", !busy && loggedIn && !status.Connected, async (_, _) =>
        {
            SelectTarget(target);
            await ConnectSelectedAsync();
        }));
        menu.Items.Add(Item("قطع اتصال", !busy && TrayLogic.NeedsDisconnectPrompt(status), async (_, _) =>
        {
            await DisconnectAsyncCore();
        }));
        AddSeparator();
        var settings = SettingsStore.Load();
        bool favorite = MainLogic.IsFavorite(settings, target);
        menu.Items.Add(Item(favorite ? "حذف از علاقه مندی ها" : "افزودن به علاقه مندی ها", !busy, (_, _) => ToggleFavorite(target)));
        bool speedSelected = IsSpeedSelected(target);
        menu.Items.Add(Item(speedSelected ? "حذف از انتخاب تست سرعت" : "افزودن به انتخاب تست سرعت", !busy, (_, _) =>
        {
            if (!_speedTesting) ToggleSpeedSelection(target);
        }));
        menu.Items.Add(Item("تست پینگ این سرور", !busy, async (_, _) =>
        {
            await RunHealthTestsAsync(
                new List<ServerTarget> { target },
                "تست پینگ " + MainLogic.Ltr(DisplayNameFor(target)));
        }));
        bool canSpeed = !busy && (MainLogic.MatchesConnectedServer(target, status) || loggedIn);
        menu.Items.Add(Item("تست سرعت این سرور", canSpeed, async (_, _) =>
        {
            SelectTarget(target);
            await RunSpeedTestsAsync(new List<ServerTarget> { target });
        }));
        AddSeparator();
        menu.Items.Add(Item("کپی آدرس سرور", true, (_, _) =>
        {
            try
            {
                Clipboard.SetText(target.Server.Ip);
                _selectionHintText.Text = "آدرس سرور کپی شد: " + MainLogic.Ltr(target.Server.Ip);
            }
            catch
            {
            }
        }));
        return menu;
    }

    private static Brush LatencyBrush(long latencyMs)
    {
        return MainLogic.LatencyBucket(latencyMs) switch
        {
            0 => SuccessBrush,
            1 => LatencyGoodBrush,
            2 => LatencyMediumBrush,
            3 => LatencySlowBrush,
            _ => ErrorBrush,
        };
    }

    private bool IsSelected(ServerTarget target)
    {
        return _selectedTarget != null && string.Equals(_selectedTarget.Key, target.Key, StringComparison.OrdinalIgnoreCase);
    }

    private void AddCell(Grid grid, int logicalColumn, string text, bool bold = false, bool muted = false, double fontSize = 14)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = muted ? MutedBrush : TextBrush,
            FontSize = fontSize,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(5, 0, 5, 0),
        };
        Grid.SetColumn(tb, DataColumn(VisualColumn(logicalColumn)));
        grid.Children.Add(tb);
    }

    private void ToggleFavorite(ServerTarget target)
    {
        var settings = SettingsStore.Load();
        MainLogic.ToggleFavorite(settings, target);
        SettingsStore.Save(settings);
        ApplyFilter();
        UpdateHomeServers();
    }

    private async void TestDefaultButton_Click(object sender, RoutedEventArgs e)
    {
        if (_testing) return;
        var settings = SettingsStore.Load();
        var targets = ServerHealthLogic.BuildDefaultTestSet(_allTargets, settings.Favorites, _healthStore.Records, DateTimeOffset.UtcNow, ServerHealthLogic.FailureCooldown);
        if (targets.Count == 0)
        {
            _testStatusText.Text = "سروری برای تست پیش فرض انتخاب نشد؛ فهرست خالی است یا همه سرورها اخیرا ناموفق بوده اند.";
            return;
        }
        await RunHealthTestsAsync(targets, "تست پیش فرض");
    }

    private async void TestAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (_testing) return;
        var targets = ServerHealthLogic.BuildFullTestSet(_allTargets);
        if (targets.Count == 0)
        {
            _testStatusText.Text = "فهرست سرورها خالی است.";
            return;
        }
        var answer = AppDialog.Confirm(
            this,
            "تست همه",
            "همه " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور تست می شوند و ممکن است چند دقیقه طول بکشد. ادامه می دهید؟",
            defaultYes: false,
            yesText: "شروع تست",
            noText: "انصراف");
        if (!answer) return;
        await RunHealthTestsAsync(targets, "تست همه");
    }

    private void CancelTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_testing) return;
        var cts = _testCts;
        if (cts is null) return;
        _cancelTestButton.IsEnabled = false;
        _testStatusText.Text = "در حال لغو تست…";
        try { cts.Cancel(); } catch { }
    }

    private async Task RunHealthTestsAsync(List<ServerTarget> targets, string label)
    {
        if (_testing || _speedTesting) return;
        _testing = true;
        _testCts = new CancellationTokenSource();
        _testDefaultButton.IsEnabled = false;
        _testAllButton.IsEnabled = false;
        _cancelTestButton.IsEnabled = true;
        UpdateSpeedUi();
        _testProgress.Maximum = targets.Count;
        _testProgress.Value = 0;
        _testStatusText.Text = label + ": 0 از " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture));
        var progress = new Progress<HealthProgress>(p =>
        {
            _testProgress.Value = p.Completed;
            _testStatusText.Text = label + ": " + MainLogic.Ltr(p.Completed.ToString(CultureInfo.InvariantCulture)) + " از " +
                                   MainLogic.Ltr(p.Total.ToString(CultureInfo.InvariantCulture)) + " — سالم: " +
                                   MainLogic.Ltr(p.HealthyCount.ToString(CultureInfo.InvariantCulture)) + "، ناموفق: " +
                                   MainLogic.Ltr(p.FailedCount.ToString(CultureInfo.InvariantCulture));
        });
        List<HealthTestResult> results = new();
        string? errorText = null;
        bool canceled = false;
        try
        {
            var tester = new HealthTester();
            results = await Task.Run(() => tester.RunAsync(targets, progress, _testCts.Token, 4));
        }
        catch (Exception ex)
        {
            errorText = ex is PiaStepException p ? UserMessages.PersianError(p.Code) : "خطای نامشخص";
            AppLog.Error("PC-6010", "health test run failed: " + ex.GetType().Name);
        }
        finally
        {
            canceled = _testCts.IsCancellationRequested;
            _testCts.Dispose();
            _testCts = null;
            _testing = false;
            _testDefaultButton.IsEnabled = true;
            _testAllButton.IsEnabled = true;
            _cancelTestButton.IsEnabled = false;
            UpdateSpeedUi();
        }
        var now = DateTimeOffset.UtcNow;
        foreach (var result in results)
        {
            _healthStore.Records.TryGetValue(result.Target.Key, out var previous);
            _healthStore.Records[result.Target.Key] = new ServerHealthRecord
            {
                ServerKey = result.Target.Key,
                Healthy = result.Healthy,
                LatencyMs = result.LatencyMs,
                TestedAtUtc = now,
                Error = result.Error,
                DownloadMbps = previous?.DownloadMbps ?? 0,
                SpeedTestedAtUtc = previous?.SpeedTestedAtUtc,
            };
        }
        _healthStore.Save();
        var healthyCount = results.Count(r => r.Healthy);
        var failedCount = results.Count - healthyCount;
        if (errorText != null)
        {
            _testStatusText.Text = label + " ناموفق بود: " + errorText;
        }
        else if (canceled)
        {
            _testStatusText.Text = "تست لغو شد و نتایج تست شده ذخیره شد. سالم: " + MainLogic.Ltr(healthyCount.ToString(CultureInfo.InvariantCulture)) +
                                   "، ناموفق: " + MainLogic.Ltr(failedCount.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            var notRun = targets.Count - results.Count;
            _testStatusText.Text = label + " پایان یافت — سالم: " + MainLogic.Ltr(healthyCount.ToString(CultureInfo.InvariantCulture)) +
                                   "، ناموفق: " + MainLogic.Ltr(failedCount.ToString(CultureInfo.InvariantCulture)) +
                                   (notRun > 0 ? "، انجام نشده: " + MainLogic.Ltr(notRun.ToString(CultureInfo.InvariantCulture)) : "");
        }
        ApplyFilter();
    }

    private void UpdateStatus()
    {
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            if (_connectBusy && _connecting)
            {
                _statusText.Text = string.IsNullOrWhiteSpace(_connectingTargetName)
                    ? "در حال اتصال…"
                    : "در حال اتصال به " + MainLogic.Ltr(_connectingTargetName);
                _statusDot.Fill = AccentBrush;
            }
            else if (status.Connected)
            {
                _statusText.Text = TrayLogic.ConnectedLabel(status, DisplayNameForStatus(status));
                _statusDot.Fill = SuccessBrush;
            }
            else if (TrayLogic.NeedsDisconnectPrompt(status))
            {
                _statusText.Text = "قطع — باقیمانده اتصال قبلی";
                _statusDot.Fill = AccentBrush;
            }
            else
            {
                _statusText.Text = "قطع";
                _statusDot.Fill = MutedBrush;
            }
            _statusText.Foreground = TextBrush;
            _publicIpValue.Text = string.IsNullOrEmpty(_publicIp) ? "—" : MainLogic.Ltr(_publicIp);
            if (!status.Connected)
            {
                _downloadValue.Text = "—";
                _uploadValue.Text = "—";
            }

            string connectedKey = status.Connected
                ? (status.Region ?? "").Trim().ToLowerInvariant() + "|" + (status.ServerIp ?? "").Trim()
                : "";
            bool connectionChanged = status.Connected && !string.Equals(connectedKey, _lastConnectedKey, StringComparison.Ordinal);
            if (status.Connected && !_speedTesting && connectionChanged)
            {
                // A new connection was established: select its exact server row so tests apply to it.
                var match = _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status));
                if (match is not null && !IsSelected(match))
                {
                    _selectedTarget = match;
                    _lastSpeedResult = "";
                    UpdateSelectionVisuals();
                }
            }
            _lastConnectedKey = connectedKey;
            if (connectionChanged) UpdateHomeServers();
        }
        catch
        {
            _statusText.Text = "نامشخص";
            _statusDot.Fill = ErrorBrush;
        }
        if (_homeStatusText is not null)
        {
            _homeStatusText.Text = _statusText.Text;
            _homeStatusDot.Fill = _statusDot.Fill;
        }
        UpdateSpeedUi();
        UpdateConnectionButtons();
    }

    private void UpdateConnectionButtons()
    {
        var status = GetStatusSafe();
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());
        bool busy = _connectBusy || _testing || _speedTesting;
        _connectButton.IsEnabled = !busy && loggedIn && _selectedTarget != null && !status.Connected;
        bool canCancelConnect = _connectBusy && _connecting && !_cancelRequested;
        _disconnectButton.IsEnabled = canCancelConnect || (!busy && TrayLogic.NeedsDisconnectPrompt(status));
        UpdateHomeControls(status);
        if (_connectBusy) return;
        if (_selectedTarget == null)
        {
            _selectionHintText.Text = loggedIn
                ? "برای اتصال، یک سرور را از فهرست انتخاب کنید یا روی سرور دوبار کلیک کنید."
                : "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.";
        }
        else if (!loggedIn)
        {
            _selectionHintText.Text = "برای اتصال، ابتدا با نام کاربری و رمز یا با نشست کلاینت PIA وارد شوید.";
        }
        else if (status.Connected)
        {
            _selectionHintText.Text = "";
        }
        else
        {
            _selectionHintText.Text = "سرور انتخاب شده: " + MainLogic.Ltr(DisplayNameFor(_selectedTarget)) + " — " + MainLogic.Ltr(_selectedTarget.Server.Ip);
        }
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        await ConnectSelectedAsync();
    }

    private async Task ConnectSelectedAsync()
    {
        if (_connectBusy || _testing || _speedTesting) return;
        var target = _selectedTarget;
        if (target is null)
        {
            _selectionHintText.Text = "برای اتصال، یک سرور را از فهرست انتخاب کنید.";
            return;
        }
        if (CredentialStore.Load() is null)
        {
            _selectionHintText.Text = "برای اتصال، ابتدا با نام کاربری و رمز یا با نشست کلاینت PIA وارد شوید.";
            return;
        }
        _connectBusy = true;
        _connecting = true;
        _cancelRequested = false;
        _connectingTargetName = DisplayNameFor(target);
        var cts = new CancellationTokenSource();
        _connectCts = cts;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _connectDone = done;
        UpdateStatus();
        _selectionHintText.Text = "در حال اتصال به " + MainLogic.Ltr(DisplayNameFor(target)) + " از سرور " + MainLogic.Ltr(target.Server.Ip) + "…";
        try
        {
            if (_tray is not null)
            {
                await _tray.ConnectWithUiAsync(target.RegionId, target.Server.Ip);
            }
            else
            {
                var output = new List<string>();
                var errors = new List<string>();
                var cm = new ConnectionManager(output.Add, errors.Add);
                int code = await Task.Run(() => cm.ConnectAsync(target.RegionId, preferredServerIp: target.Server.Ip, cancelToken: cts.Token));
                if (code == 2 || cts.IsCancellationRequested)
                {
                    _selectionHintText.Text = code == 2 ? "اتصال لغو شد." : "اتصال لغو شد؛ برخی منابع ممکن است باقی مانده باشند.";
                    if (code != 2)
                    {
                        var msg = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
                        AppDialog.Warning(this, "لغو اتصال ناقص بود", msg);
                    }
                }
                else if (code != 0)
                {
                    var msg = UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
                    AppDialog.Warning(this, "اتصال ناموفق بود", msg + "\n\nجزییات در بخش رویدادها ثبت شد.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            _selectionHintText.Text = "اتصال لغو شد.";
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8020", "main window connect failed: " + ex.GetType().Name + ": " + ex.Message);
            AppDialog.Error(this, "خطا", UserMessages.PersianError("PC-3010"));
        }
        finally
        {
            try { _connectCts?.Dispose(); } catch { }
            _connectCts = null;
            _connectDone = null;
            _connectBusy = false;
            _connecting = false;
            _connectingTargetName = "";
            _cancelRequested = false;
            done.TrySetResult(true);
            UpdateStatus();
        }
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        await DisconnectAsyncCore();
    }

    private async Task DisconnectAsyncCore()
    {
        if (_testing || _speedTesting) return;
        if (_connectBusy && _connecting)
        {
            if (_cancelRequested) return;
            _cancelRequested = true;
            _selectionHintText.Text = "در حال لغو اتصال…";
            UpdateConnectionButtons();
            if (_tray is not null)
            {
                await _tray.CancelConnectingAsync();
                var doneTray = _connectDone;
                if (doneTray is not null) await doneTray.Task;
            }
            else
            {
                try { _connectCts?.Cancel(); } catch { }
                var done = _connectDone;
                if (done is not null) await done.Task;
            }
            return;
        }
        if (_connectBusy) return;
        _connectBusy = true;
        _connecting = false;
        UpdateConnectionButtons();
        _selectionHintText.Text = "در حال قطع اتصال…";
        try
        {
            if (_tray is not null)
            {
                await _tray.DisconnectWithUiAsync();
            }
            else
            {
                var output = new List<string>();
                var errors = new List<string>();
                var cm = new ConnectionManager(output.Add, errors.Add);
                int code = await Task.Run(() => cm.DisconnectAsync());
                if (code != 0)
                {
                    var msg = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
                    AppDialog.Warning(this, "قطع اتصال ناقص بود", msg);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8021", "main window disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            AppDialog.Warning(this, "خطا", "قطع اتصال کامل انجام نشد.");
        }
        finally
        {
            _connectBusy = false;
            _connecting = false;
            UpdateStatus();
        }
    }

    private QuickStatus GetStatusSafe()
    {
        try
        {
            return new ConnectionManager().GetQuickStatus();
        }
        catch
        {
            return new QuickStatus();
        }
    }

    private string DisplayNameFor(ServerTarget target)
    {
        if (_displayNames.TryGetValue(target.Key, out var name) && name.Length > 0) return name;
        return ServerNaming.SingleName(target);
    }

    private string DisplayNameForStatus(QuickStatus status)
    {
        var match = _allTargets.FirstOrDefault(t => MainLogic.MatchesConnectedServer(t, status));
        if (match is not null && _displayNames.TryGetValue(match.Key, out var name) && name.Length > 0) return name;
        var resolved = ServerNaming.ResolveDisplayName(status.Region ?? "", status.ServerIp ?? "", status.ServerCn ?? "");
        if (resolved.Length > 0) return resolved;
        var country = ServerNaming.ResolveCountryName(status.Region ?? "");
        return country.Length > 0 ? country : MainLogic.CleanRegionName(status.Region);
    }

    private void SaveUiState()
    {
        try
        {
            var settings = SettingsStore.Load();
            Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0 &&
                double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top) &&
                double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height))
            {
                settings.WindowLeft = bounds.Left;
                settings.WindowTop = bounds.Top;
                if (_activePageHome)
                {
                    settings.HomeWindowWidth = bounds.Width;
                    settings.HomeWindowHeight = bounds.Height;
                }
                else
                {
                    settings.WindowWidth = bounds.Width;
                    settings.WindowHeight = bounds.Height;
                }
            }
            if (!_activePageHome)
            {
                settings.WindowMaximized = WindowState == WindowState.Maximized;
                _fullMaximized = settings.WindowMaximized;
            }
            settings.ColumnWidths = _columnWidths.ToList();
            settings.ColumnOrder = _columnOrder.ToList();
            settings.SortMode = _sortMode.ToString();
            settings.SortDescending = _sortDescending;
            settings.SearchText = _searchBox.Text ?? "";
            settings.FavoritesOnly = _favOnlyCheck.IsChecked == true;
            settings.SelectedCountryCode = _selectedCountryCode;
            settings.ShowLogTab = _logHost.Visibility == Visibility.Visible;
            settings.SpeedTestSizeBytes = _speedDownloadBytes;
            SettingsStore.Save(settings);
        }
        catch
        {
            // best effort; closing the window must never fail because of settings
        }
    }

    private void SelectTarget(ServerTarget target, bool clearSpeedSelection = true)
    {
        if (_speedTesting) return;
        if (clearSpeedSelection) _speedSelectionKeys.Clear();
        _selectedTarget = target;
        _lastSpeedResult = "";
        UpdateSelectionVisuals();
        UpdateSpeedUi();
        UpdateConnectionButtons();
    }

    private void ToggleSpeedSelection(ServerTarget target)
    {
        if (_speedTesting) return;
        string key = target.Key;
        int idx = _speedSelectionKeys.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _speedSelectionKeys.RemoveAt(idx);
        else _speedSelectionKeys.Add(key);
        if (_selectedTarget is null) _selectedTarget = target;
        _lastSpeedResult = "";
        UpdateSelectionVisuals();
        UpdateSpeedUi();
    }

    private bool IsSpeedSelected(ServerTarget target) => IsSpeedSelectedKey(target.Key);

    private bool IsSpeedSelectedKey(string key)
    {
        if (string.IsNullOrEmpty(key) || _speedSelectionKeys.Count == 0) return false;
        return _speedSelectionKeys.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
    }

    private List<ServerTarget> GetSpeedTargets()
    {
        var result = new List<ServerTarget>();
        if (_speedSelectionKeys.Count > 0)
        {
            foreach (var key in _speedSelectionKeys)
            {
                var match = _allTargets.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
                if (match is not null) result.Add(match);
            }
            if (result.Count > 0) return result;
        }
        if (_selectedTarget is not null) result.Add(_selectedTarget);
        return result;
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var kv in _rowBorders)
        {
            bool selected = _selectedTarget != null && string.Equals(_selectedTarget.Key, kv.Key, StringComparison.OrdinalIgnoreCase);
            bool speedSelected = IsSpeedSelectedKey(kv.Key);
            kv.Value.Background = selected ? SelectionBrush : (speedSelected ? PanelAltBrush : Brushes.Transparent);
        }
    }

    private void SetSpeedDownloadBytes(long bytes, bool updateBox)
    {
        _speedDownloadBytes = SpeedTester.ClampBytes(bytes);
        if (updateBox && _speedSizeBox is not null)
        {
            _speedSizeBox.Text = SpeedTester.FormatSizeMb(_speedDownloadBytes);
        }
        UpdateSpeedUi();
    }

    private void UpdateSpeedUi()
    {
        if (_speedTesting)
        {
            _speedTestButton.IsEnabled = false;
            _cancelSpeedButton.IsEnabled = true;
            return;
        }
        foreach (var kv in _speedSizeButtons)
        {
            kv.Value.Style = (Style)FindResource(kv.Key == _speedDownloadBytes ? "SegmentedButtonActive" : "SegmentedButton");
        }
        var status = GetStatusSafe();
        var targets = GetSpeedTargets();
        bool loggedIn = !string.IsNullOrEmpty(CredentialStore.LoadUsername());
        bool wireproxyExists = File.Exists(System.IO.Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe"));
        bool singleConnected = targets.Count == 1 && MainLogic.MatchesConnectedServer(targets[0], status);
        bool canRun = false;
        string readiness;
        if (targets.Count == 0)
        {
            readiness = "برای تست سرعت یک یا چند سرور را انتخاب کنید.";
        }
        else if (singleConnected)
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(DisplayNameFor(targets[0])) + " از سرور " +
                        MainLogic.Ltr(targets[0].Server.Ip) + " از داخل تونل فعلی";
            canRun = true;
        }
        else if (!loggedIn)
        {
            readiness = "برای تست سرعت سرورهای دیگر ابتدا وارد حساب کاربری شوید.";
        }
        else if (!wireproxyExists)
        {
            readiness = "ابزار wireproxy-awg.exe در کنار برنامه پیدا نشد.";
        }
        else if (targets.Count == 1)
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(DisplayNameFor(targets[0])) + " از سرور " +
                        MainLogic.Ltr(targets[0].Server.Ip) + " از طریق wireproxy (اتصال فعلی قطع نمی شود)";
            canRun = true;
        }
        else
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
                        " سرور به صورت پشت سر هم از طریق wireproxy (اتصال فعلی قطع نمی شود)";
            canRun = true;
        }
        _speedTestButton.Content = targets.Count > 1
            ? "تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور"
            : "تست سرعت سرور انتخاب شده";
        _speedTestButton.IsEnabled = canRun && !_testing;
        _cancelSpeedButton.IsEnabled = false;
        long totalBytes = _speedDownloadBytes * Math.Max(1, targets.Count);
        string usage = targets.Count > 1
            ? "مصرف تقریبی برای " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور: " +
              MainLogic.Ltr(SpeedTester.FormatSizeMb(totalBytes)) + " مگابایت (هر سرور " +
              MainLogic.Ltr(SpeedTester.FormatSizeMb(_speedDownloadBytes)) + " مگابایت)"
            : "مصرف تقریبی هر تست: " + MainLogic.Ltr(SpeedTester.FormatSizeMb(_speedDownloadBytes)) + " مگابایت";
        if (targets.Count <= 1) usage += " | برای انتخاب چند سرور، Ctrl را نگه دارید و روی سرورها کلیک کنید.";
        _speedUsageText.Text = usage;
        _speedStatusText.Text = string.IsNullOrEmpty(_lastSpeedResult) ? readiness : readiness + " | " + _lastSpeedResult;
    }

    private static string FormatMb(long bytes)
    {
        return (bytes / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string DescribeSpeedError(string? error)
    {
        var raw = (error ?? "").Trim();
        if (raw.Length == 0) return "خطای نامشخص";
        if (raw.Contains("PC-6001", StringComparison.OrdinalIgnoreCase)) return "ابزار wireproxy-awg.exe پیدا نشد.";
        if (raw.Contains("PC-1001", StringComparison.OrdinalIgnoreCase)) return "برای تست سرورهای دیگر ابتدا وارد حساب کاربری شوید.";
        if (raw.Contains("PC-6004", StringComparison.OrdinalIgnoreCase)) return "پورت خالی برای تست سرعت پیدا نشد.";
        if (raw.Contains("PC-6002", StringComparison.OrdinalIgnoreCase)) return "wireproxy-awg برای تست سرعت شروع نشد.";
        if (raw.StartsWith("PC-6003:", StringComparison.OrdinalIgnoreCase))
        {
            return "اتصال تست از طریق wireproxy برقرار نشد: " + raw.Substring(raw.IndexOf(':') + 1).Trim();
        }
        return raw;
    }

    private async void SpeedTestButton_Click(object sender, RoutedEventArgs e)
    {
        var targets = GetSpeedTargets();
        if (targets.Count == 0)
        {
            _speedStatusText.Text = "برای تست سرعت یک یا چند سرور را انتخاب کنید.";
            return;
        }
        await RunSpeedTestsAsync(targets);
    }

    private async Task RunSpeedTestsAsync(List<ServerTarget> targets)
    {
        if (_speedTesting || _testing) return;
        if (targets.Count == 0) return;
        if (!SpeedTester.TryParseSizeMb(_speedSizeBox.Text, out var bytes))
        {
            _speedStatusText.Text = "حجم دانلود را عددی بین 1 تا 500 مگابایت وارد کنید.";
            return;
        }
        SetSpeedDownloadBytes(bytes, updateBox: true);
        var status = GetStatusSafe();
        bool singleConnected = targets.Count == 1 && MainLogic.MatchesConnectedServer(targets[0], status);
        if (!singleConnected)
        {
            if (string.IsNullOrEmpty(CredentialStore.LoadUsername()))
            {
                _speedStatusText.Text = "برای تست سرورهای دیگر ابتدا وارد حساب کاربری شوید.";
                return;
            }
            if (!File.Exists(System.IO.Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe")))
            {
                _speedStatusText.Text = "ابزار wireproxy-awg.exe در کنار برنامه پیدا نشد.";
                return;
            }
        }
        if (targets.Count > 1)
        {
            string approx = SpeedTester.FormatSizeMb(bytes * targets.Count);
            bool go = AppDialog.Confirm(
                this,
                "تست سرعت چند سرور",
                "تست سرعت " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور به صورت پشت سر هم انجام می شود." + "\n" +
                "حجم هر سرور: " + MainLogic.Ltr(SpeedTester.FormatSizeMb(bytes)) + " مگابایت" + "\n" +
                "مصرف تقریبی کل: " + MainLogic.Ltr(approx) + " مگابایت" + "\n" +
                "تست از طریق wireproxy-awg انجام می شود و اتصال فعلی قطع نمی شود." + "\n" +
                "ادامه می دهید؟",
                defaultYes: true,
                yesText: "شروع تست",
                noText: "انصراف");
            if (!go) return;
        }
        _speedTesting = true;
        _lastSpeedResult = "";
        _speedCts = new CancellationTokenSource();
        _speedTestButton.IsEnabled = false;
        _cancelSpeedButton.IsEnabled = true;
        _testDefaultButton.IsEnabled = false;
        _testAllButton.IsEnabled = false;
        _speedSizeBox.IsEnabled = false;
        foreach (var kv in _speedSizeButtons) kv.Value.IsEnabled = false;
        _speedProgress.Maximum = (double)bytes * targets.Count;
        _speedProgress.Value = 0;
        _speedStatusText.Text = "در حال آماده سازی تست سرعت…";
        var summary = new List<string>();
        var failures = new List<string>();
        var successesForStore = new List<(ServerTarget Target, SpeedTestResult Result)>();
        bool canceled = false;
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                if (_speedCts.IsCancellationRequested)
                {
                    canceled = true;
                    break;
                }
                var target = targets[i];
                int index = i;
                string targetLabel = DisplayNameFor(target) + " — " + target.Server.Ip;
                _speedStatusText.Text = "تست سرعت " + MainLogic.Ltr((i + 1).ToString(CultureInfo.InvariantCulture)) + " از " +
                                        MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + ": " + MainLogic.Ltr(targetLabel);
                double baseBytes = (double)bytes * i;
                var progress = new Progress<SpeedTestProgress>(p =>
                {
                    if (p.BytesRead > 0)
                    {
                        _speedProgress.Value = Math.Min(_speedProgress.Maximum, baseBytes + Math.Min(p.BytesRead, bytes));
                    }
                    string source = string.IsNullOrEmpty(p.SourceHost) ? "" : " — منبع " + MainLogic.Ltr(p.SourceHost);
                    if (p.Phase == "download")
                    {
                        _speedStatusText.Text = "سرور " + MainLogic.Ltr((index + 1).ToString(CultureInfo.InvariantCulture)) + "/" +
                                                MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + source + " — دانلود " +
                                                MainLogic.Ltr(FormatMb(p.BytesRead) + " / " + FormatMb(p.TotalBytes) + " مگابایت") +
                                                " — " + MainLogic.Ltr(p.Mbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps");
                    }
                    else if (p.Phase == "connect")
                    {
                        _speedStatusText.Text = "سرور " + MainLogic.Ltr((index + 1).ToString(CultureInfo.InvariantCulture)) + "/" +
                                                MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) +
                                                (string.IsNullOrEmpty(p.SourceHost) ? " — در حال اتصال…" : source);
                    }
                });
                SpeedTestResult result;
                try
                {
                    var token = _speedCts.Token;
                    if (singleConnected)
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
                    summary.Add(MainLogic.Ltr(targetLabel) + ": " + MainLogic.Ltr(result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture) + " Mbps") +
                                " — تاخیر " + MainLogic.Ltr(result.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"));
                    successesForStore.Add((target, result));
                    AppLog.Info("PC-6101", $"speed test ok target={target.RegionId}/{target.Server.Ip} mbps={result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture)} latencyMs={result.LatencyMs}");
                }
                else
                {
                    string err = DescribeSpeedError(result.Error);
                    failures.Add(MainLogic.Ltr(targetLabel) + ": " + err);
                    AppLog.Warn("PC-6100", $"speed test failed target={target.RegionId}/{target.Server.Ip} error={result.Error}");
                }
                _speedProgress.Value = Math.Min(_speedProgress.Maximum, (double)bytes * (i + 1));
            }
            foreach (var item in successesForStore)
            {
                var existing = _healthStore.Records.TryGetValue(item.Target.Key, out var rec) ? rec : null;
                var updated = existing ?? new ServerHealthRecord { ServerKey = item.Target.Key, TestedAtUtc = DateTimeOffset.MinValue };
                updated.ServerKey = item.Target.Key;
                updated.DownloadMbps = item.Result.DownloadMbps;
                updated.SpeedTestedAtUtc = DateTimeOffset.UtcNow;
                _healthStore.Records[item.Target.Key] = updated;
            }
            if (successesForStore.Count > 0) _healthStore.Save();
            var parts = new List<string>();
            if (canceled) parts.Add("تست لغو شد.");
            if (summary.Count > 0) parts.Add("موفق: " + string.Join(" | ", summary));
            if (failures.Count > 0) parts.Add("ناموفق: " + string.Join(" | ", failures));
            _lastSpeedResult = parts.Count > 0 ? string.Join(" | ", parts) : (canceled ? "تست لغو شد." : "نتیجه ای ثبت نشد.");
        }
        finally
        {
            _speedTesting = false;
            var oldCts = _speedCts;
            _speedCts = null;
            try { oldCts?.Dispose(); } catch { }
            _cancelSpeedButton.IsEnabled = false;
            _speedSizeBox.IsEnabled = true;
            foreach (var kv in _speedSizeButtons) kv.Value.IsEnabled = true;
            _testDefaultButton.IsEnabled = !_testing;
            _testAllButton.IsEnabled = !_testing;
        }
        UpdateSpeedUi();
        ApplyFilter();
    }

    private void CancelSpeedButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_speedTesting) return;
        var cts = _speedCts;
        if (cts is null) return;
        _cancelSpeedButton.IsEnabled = false;
        _speedStatusText.Text = "در حال لغو تست سرعت…";
        try { cts.Cancel(); } catch { }
    }

    private async Task RefreshTunnelStatsAsync()
    {
        if (_statsLoading) return;
        _statsLoading = true;
        try
        {
            var status = GetStatusSafe();
            if (!status.Connected)
            {
                _downloadValue.Text = "—";
                _uploadValue.Text = "—";
                return;
            }
            var stats = await TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, 1000);
            if (stats.Available)
            {
                _downloadValue.Text = MainLogic.Ltr(MainLogic.FormatBytes(stats.RxBytes));
                _uploadValue.Text = MainLogic.Ltr(MainLogic.FormatBytes(stats.TxBytes));
            }
            else
            {
                _downloadValue.Text = "—";
                _uploadValue.Text = "—";
            }
        }
        catch
        {
            _downloadValue.Text = "—";
            _uploadValue.Text = "—";
        }
        finally
        {
            _statsLoading = false;
        }
    }

    private async Task RefreshPublicIpAsync()
    {
        if (_loadingIp) return;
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
            UpdateStatus();
        }
    }
}
