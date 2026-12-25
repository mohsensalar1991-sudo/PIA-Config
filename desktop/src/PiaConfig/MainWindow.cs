using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>
/// Main WPF window in Persian RTL: login, connection status/public IP, server list with search,
/// favorites filter, per-server health status/latency, sorting, default/full health tests with
/// progress and cancel.
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(107, 114, 128));
    private static readonly Brush CardBrush = new SolidColorBrush(Color.FromRgb(243, 244, 246));
    private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(185, 28, 28));
    private static readonly Brush SuccessBrush = new SolidColorBrush(Color.FromRgb(22, 101, 52));
    private static readonly Brush SelectionBrush = new SolidColorBrush(Color.FromRgb(219, 234, 254));

    private readonly TextBlock _statusText;
    private readonly TextBlock _ipText;
    private readonly TextBlock _loginStateText;
    private readonly TextBlock _loginMessage;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passBox;
    private readonly Button _loginButton;
    private readonly Button _sessionButton;
    private readonly TextBox _searchBox;
    private readonly CheckBox _favOnlyCheck;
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
    private readonly TextBlock _footerText;
    private readonly Button _refreshButton;
    private readonly TextBlock _lastUpdatedText;
    private readonly TrayController? _tray;
    private readonly Button _connectButton;
    private readonly Button _disconnectButton;
    private readonly TextBlock _selectionHintText;
    private readonly StackPanel _rowsPanel;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _ipTimer;
    private readonly ServerHealthStore _healthStore;
    private readonly Dictionary<string, Border> _rowBorders = new(StringComparer.OrdinalIgnoreCase);

    private List<ServerTarget> _allTargets = new();
    private string _publicIp = "";
    private bool _loadingList;
    private bool _loadingIp;
    private bool _testing;
    private CancellationTokenSource? _testCts;
    private ServerTarget? _selectedTarget;
    private bool _speedTesting;
    private CancellationTokenSource? _speedCts;
    private string _lastSpeedResult = "";
    private DateTimeOffset? _listFetchedAtUtc;
    private bool _listFromCache;
    private bool _connectBusy;

    public MainWindow(TrayController? tray = null)
    {
        _tray = tray;
        _healthStore = ServerHealthStore.Load();
        Title = "PiaConfig — ابزار غیررسمی";
        Width = 960;
        Height = 700;
        MinWidth = 760;
        MinHeight = 560;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // login
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // search/filter
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // tests
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // speed test
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // list
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer

        // --- header: title + connection status/public IP
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = "PiaConfig", FontSize = 22, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock
        {
            Text = "ابزار غیررسمی برای اتصال به سرورهای AmneziaWG — وابسته به Private Internet Access یا تأییدشده توسط آن نیست.",
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        var statusCard = new Border
        {
            Background = CardBrush,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 8, 0, 0),
        };
        var statusStack = new StackPanel();
        _statusText = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Text = "وضعیت اتصال: —" };
        _ipText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Text = "IP عمومی فعلی: —" };
        statusStack.Children.Add(_statusText);
        statusStack.Children.Add(_ipText);
        var connectRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _connectButton = new Button { Content = "اتصال به سرور انتخاب‌شده", Padding = new Thickness(10, 4, 10, 4) };
        _connectButton.Click += ConnectButton_Click;
        connectRow.Children.Add(_connectButton);
        _disconnectButton = new Button { Content = "قطع اتصال", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0) };
        _disconnectButton.Click += DisconnectButton_Click;
        connectRow.Children.Add(_disconnectButton);
        _selectionHintText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Text = "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.",
        };
        connectRow.Children.Add(_selectionHintText);
        statusStack.Children.Add(connectRow);
        statusStack.Children.Add(new TextBlock
        {
            Text = "بدون kill-switch: اگر تونل قطع شود ممکن است ترافیک مستقیم برود. تست سرورها از تونل userspace (wireproxy) استفاده می‌کند و مسیرهای سیستم را تغییر نمی‌دهد.",
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
        });
        statusCard.Child = statusStack;
        header.Children.Add(statusCard);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // --- login section
        var loginCard = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 10, 0, 0),
        };
        var loginStack = new StackPanel();
        _loginStateText = new TextBlock { Text = "وارد نشده‌اید.", FontWeight = FontWeights.SemiBold };
        loginStack.Children.Add(_loginStateText);
        var loginRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        loginRow.Children.Add(new TextBlock { Text = "نام کاربری:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        _userBox = new TextBox { Width = 170, VerticalAlignment = VerticalAlignment.Center };
        loginRow.Children.Add(_userBox);
        loginRow.Children.Add(new TextBlock { Text = "رمز عبور:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        _passBox = new PasswordBox { Width = 170, VerticalAlignment = VerticalAlignment.Center };
        loginRow.Children.Add(_passBox);
        _loginButton = new Button { Content = "ورود", Width = 80, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _loginButton.Click += LoginButton_Click;
        loginRow.Children.Add(_loginButton);
        _sessionButton = new Button
        {
            Content = "ورود با نشست PIA",
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "خواندن توکن از کلاینت رسمی PIA نصب‌شده روی همین سیستم (بدون درخواست شبکه)",
        };
        _sessionButton.Click += SessionButton_Click;
        loginRow.Children.Add(_sessionButton);
        loginStack.Children.Add(loginRow);
        _loginMessage = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12 };
        loginStack.Children.Add(_loginMessage);
        loginCard.Child = loginStack;
        Grid.SetRow(loginCard, 1);
        root.Children.Add(loginCard);

        // --- search + filter
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        searchRow.Children.Add(new TextBlock { Text = "جستجو:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        _searchBox = new TextBox { Width = 240, VerticalAlignment = VerticalAlignment.Center };
        _searchBox.TextChanged += (_, _) => ApplyFilter();
        searchRow.Children.Add(_searchBox);
        _favOnlyCheck = new CheckBox { Content = "فقط علاقه‌مندی‌ها", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        _favOnlyCheck.Checked += (_, _) => ApplyFilter();
        _favOnlyCheck.Unchecked += (_, _) => ApplyFilter();
        searchRow.Children.Add(_favOnlyCheck);
        _listNote = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        searchRow.Children.Add(_listNote);
        Grid.SetRow(searchRow, 2);
        root.Children.Add(searchRow);

        // --- health test toolbar
        var testRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        _testDefaultButton = new Button { Content = "تست پیش‌فرض", Padding = new Thickness(10, 4, 10, 4) };
        _testDefaultButton.Click += TestDefaultButton_Click;
        testRow.Children.Add(_testDefaultButton);
        _testAllButton = new Button { Content = "تست همه", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0) };
        _testAllButton.Click += TestAllButton_Click;
        testRow.Children.Add(_testAllButton);
        _cancelTestButton = new Button { Content = "لغو تست", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
        _cancelTestButton.Click += CancelTestButton_Click;
        testRow.Children.Add(_cancelTestButton);
        _testProgress = new ProgressBar { Width = 200, Height = 14, Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        testRow.Children.Add(_testProgress);
        _testStatusText = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Text = "برای بررسی سلامت سرورها یکی از دکمه‌های تست را بزنید." };
        testRow.Children.Add(_testStatusText);
        Grid.SetRow(testRow, 3);
        root.Children.Add(testRow);

        // --- speed test toolbar (selected server, connected tunnel)
        var speedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _speedTestButton = new Button { Content = "تست سرعت سرور انتخاب‌شده", Padding = new Thickness(10, 4, 10, 4) };
        _speedTestButton.Click += SpeedTestButton_Click;
        speedRow.Children.Add(_speedTestButton);
        _cancelSpeedButton = new Button { Content = "لغو تست سرعت", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
        _cancelSpeedButton.Click += CancelSpeedButton_Click;
        speedRow.Children.Add(_cancelSpeedButton);
        _speedProgress = new ProgressBar { Width = 200, Height = 14, Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        speedRow.Children.Add(_speedProgress);
        _speedStatusText = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Text = "برای تست سرعت یک سرور را از فهرست انتخاب کنید." };
        speedRow.Children.Add(_speedStatusText);
        Grid.SetRow(speedRow, 4);
        root.Children.Add(speedRow);

        // --- server list
        var listBorder = new Border
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 8, 0, 0),
        };
        var listGrid = new Grid();
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var headerRow = BuildGridRow();
        headerRow.Background = CardBrush;
        AddCell(headerRow, 0, "علاقه‌مندی", true);
        AddCell(headerRow, 1, "منطقه", true);
        AddCell(headerRow, 2, "سرور", true);
        AddCell(headerRow, 3, "وضعیت", true);
        AddCell(headerRow, 4, "تأخیر", true);
        AddCell(headerRow, 5, "آخرین تست", true);
        Grid.SetRow(headerRow, 0);
        listGrid.Children.Add(headerRow);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _rowsPanel = new StackPanel();
        scroll.Content = _rowsPanel;
        Grid.SetRow(scroll, 1);
        listGrid.Children.Add(scroll);
        listBorder.Child = listGrid;
        Grid.SetRow(listBorder, 5);
        root.Children.Add(listBorder);

        // --- footer
        var footerRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _footerText = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        footerRow.Children.Add(_footerText);
        _refreshButton = new Button { Content = "به‌روزرسانی فهرست", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _refreshButton.Click += RefreshButton_Click;
        footerRow.Children.Add(_refreshButton);
        _lastUpdatedText = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        footerRow.Children.Add(_lastUpdatedText);
        Grid.SetRow(footerRow, 6);
        root.Children.Add(footerRow);

        Content = root;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _ipTimer.Tick += async (_, _) => { if (IsVisible) await RefreshPublicIpAsync(); };

        Loaded += async (_, _) =>
        {
            UpdateLoginState();
            UpdateStatus();
            _statusTimer.Start();
            _ipTimer.Start();
            await RefreshServersAsync();
            await RefreshPublicIpAsync();
            UpdateSpeedUi();
        };
        Closed += (_, _) =>
        {
            _statusTimer.Stop();
            _ipTimer.Stop();
            try { _testCts?.Cancel(); } catch { }
            try { _speedCts?.Cancel(); } catch { }
        };
        Activated += (_, _) => UpdateStatus();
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
            SetLoginMessage("ورود موفق بود و رمز به‌صورت رمزنگاری‌شده ذخیره شد.", false, success: true);
        }
        catch (PiaStepException ex)
        {
            AppLog.Error("PC-2003", "login failed: " + ex.Message);
            SetLoginMessage("ورود ناموفق بود: " + ex.Message, true);
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8100", "login failed: " + ex.GetType().Name + ": " + ex.Message);
            SetLoginMessage("خطا در ورود: " + ex.Message, true);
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
            SetLoginMessage("ورود با نشست PIA ناموفق بود: " + error, true);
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
            SetLoginMessage("ذخیرهٔ نشست PIA ناموفق بود: " + ex.Message, true);
            return;
        }
        _userBox.Text = session.Username;
        _passBox.Clear();
        UpdateLoginState();
        SetLoginMessage("از نشست کلاینت PIA وارد شدید؛ توکن به‌صورت رمزنگاری‌شده ذخیره شد.", false, success: true);
        AppLog.Info("PC-1000", "PIA client session imported");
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
            if (string.IsNullOrEmpty(username))
            {
                _loginStateText.Text = "وارد نشده‌اید.";
            }
            else
            {
                _loginStateText.Text = "وارد شده‌اید: " + username;
                if (string.IsNullOrWhiteSpace(_userBox.Text)) _userBox.Text = username;
            }
        }
        catch
        {
            _loginStateText.Text = "وضعیت ورود نامشخص است.";
        }
        UpdateConnectionButtons();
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
        _listNote.Text = "در حال به‌روزرسانی فهرست سرورها…";
        try
        {
            var list = await PiaApi.GetServerListAsync();
            _allTargets = ServerHealthLogic.Flatten(list.Regions);
            _listFetchedAtUtc = list.FetchedAtUtc;
            _listFromCache = list.FromCache;
            _listNote.Text = list.FromCache
                ? "به‌روزرسانی آنلاین ناموفق بود؛ آخرین نسخهٔ ذخیره‌شده استفاده شد."
                : "فهرست سرورها به‌روزرسانی شد.";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _listNote.Text = "به‌روزرسانی فهرست سرورها ناموفق بود: " + ex.Message +
                             (_allTargets.Count > 0 ? " — فهرست قبلی حفظ شد." : "");
            if (_allTargets.Count == 0)
            {
                _rowsPanel.Children.Clear();
                _rowBorders.Clear();
                _footerText.Text = "سروری نمایش داده نشد.";
            }
        }
        finally
        {
            _loadingList = false;
            _refreshButton.IsEnabled = true;
            UpdateLastUpdatedText();
        }
    }

    private void UpdateLastUpdatedText()
    {
        var text = "آخرین به‌روزرسانی فهرست: " + MainLogic.FormatLastUpdated(_listFetchedAtUtc);
        if (_listFromCache) text += " (نسخهٔ ذخیره‌شده)";
        _lastUpdatedText.Text = text;
    }

    private void ApplyFilter()
    {
        var settings = SettingsStore.Load();
        bool favOnly = _favOnlyCheck.IsChecked == true;
        var now = DateTimeOffset.UtcNow;
        var filtered = MainLogic.FilterServerTargets(_allTargets, _searchBox.Text, favOnly, settings.Favorites);
        var ordered = ServerHealthLogic.SortForDisplay(filtered, _healthStore.Records, now, ServerHealthLogic.FailureCooldown);
        _rowsPanel.Children.Clear();
        _rowBorders.Clear();
        foreach (var target in ordered)
        {
            _healthStore.Records.TryGetValue(target.Key, out var record);
            _rowsPanel.Children.Add(BuildRow(target, MainLogic.IsFavorite(settings, target.RegionId), record, now));
        }
        _footerText.Text = "نمایش " + ordered.Count.ToString(CultureInfo.InvariantCulture) + " سرور از " +
                           _allTargets.Count.ToString(CultureInfo.InvariantCulture) + " | علاقه‌مندی‌ها: " +
                           settings.Favorites.Count.ToString(CultureInfo.InvariantCulture);
        UpdateSpeedUi();
    }

    private FrameworkElement BuildRow(ServerTarget target, bool favorite, ServerHealthRecord? record, DateTimeOffset now)
    {
        var grid = BuildGridRow();
        grid.Margin = new Thickness(4, 3, 4, 3);

        var star = new Button
        {
            Content = favorite ? "★" : "☆",
            Width = 32,
            Height = 24,
            Padding = new Thickness(0),
            Foreground = favorite ? Brushes.Goldenrod : Brushes.Gray,
            ToolTip = favorite ? "حذف منطقه از علاقه‌مندی‌ها" : "افزودن منطقه به علاقه‌مندی‌ها",
            VerticalAlignment = VerticalAlignment.Center,
        };
        string regionId = target.RegionId;
        star.Click += (_, _) => ToggleFavorite(regionId);
        Grid.SetColumn(star, 0);
        grid.Children.Add(star);

        AddCell(grid, 1, target.RegionId);
        AddCell(grid, 2, target.Server.Ip);

        var status = ServerHealthLogic.GetStatus(record, now, ServerHealthLogic.FailureCooldown);
        var statusText = status switch
        {
            HealthStatus.Healthy => "سالم",
            HealthStatus.Failed => "ناموفق",
            _ => "تست‌نشده",
        };
        var statusColor = status == HealthStatus.Healthy ? SuccessBrush : (status == HealthStatus.Failed ? ErrorBrush : MutedBrush);
        var statusCell = new TextBlock
        {
            Text = statusText,
            Foreground = statusColor,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0),
            ToolTip = record != null && !string.IsNullOrEmpty(record.Error) ? record.Error : null,
        };
        Grid.SetColumn(statusCell, 3);
        grid.Children.Add(statusCell);

        string latency = status == HealthStatus.Healthy && record != null
            ? record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"
            : "—";
        AddCell(grid, 4, latency);

        string lastTest = record != null
            ? record.TestedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : "—";
        AddCell(grid, 5, lastTest);

        bool selected = _selectedTarget != null && string.Equals(_selectedTarget.Key, target.Key, StringComparison.OrdinalIgnoreCase);
        var rowBorder = new Border
        {
            Background = selected ? SelectionBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(4),
            Child = grid,
            Cursor = Cursors.Hand,
        };
        rowBorder.MouseLeftButtonDown += async (_, e) =>
        {
            SelectTarget(target);
            if (e.ClickCount == 2) await ConnectSelectedAsync();
        };
        _rowBorders[target.Key] = rowBorder;
        return rowBorder;
    }

    private static Grid BuildGridRow()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        return grid;
    }

    private static void AddCell(Grid grid, int column, string text, bool bold = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(4, 0, 4, 0),
        };
        Grid.SetColumn(tb, column);
        grid.Children.Add(tb);
    }

    private void ToggleFavorite(string regionId)
    {
        var settings = SettingsStore.Load();
        MainLogic.ToggleFavorite(settings, regionId);
        SettingsStore.Save(settings);
        ApplyFilter();
    }

    private async void TestDefaultButton_Click(object sender, RoutedEventArgs e)
    {
        if (_testing) return;
        var settings = SettingsStore.Load();
        var targets = ServerHealthLogic.BuildDefaultTestSet(_allTargets, settings.Favorites, _healthStore.Records, DateTimeOffset.UtcNow, ServerHealthLogic.FailureCooldown);
        if (targets.Count == 0)
        {
            _testStatusText.Text = "سروری برای تست پیش‌فرض انتخاب نشد (فهرست خالی است یا همهٔ سرورها اخیراً ناموفق بوده‌اند).";
            return;
        }
        await RunHealthTestsAsync(targets, "تست پیش‌فرض");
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
        var answer = MessageBox.Show(
            "همهٔ " + targets.Count.ToString(CultureInfo.InvariantCulture) + " سرور AWG تست می‌شوند؛ ممکن است چند دقیقه طول بکشد. ادامه می‌دهید؟",
            "تست همه",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        if (answer != MessageBoxResult.Yes) return;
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
        if (_testing) return;
        _testing = true;
        _testCts = new CancellationTokenSource();
        _testDefaultButton.IsEnabled = false;
        _testAllButton.IsEnabled = false;
        _cancelTestButton.IsEnabled = true;
        UpdateSpeedUi();
        _testProgress.Maximum = targets.Count;
        _testProgress.Value = 0;
        _testStatusText.Text = label + ": 0 از " + targets.Count.ToString(CultureInfo.InvariantCulture);
        var progress = new Progress<HealthProgress>(p =>
        {
            _testProgress.Value = p.Completed;
            _testStatusText.Text = label + ": " + p.Completed.ToString(CultureInfo.InvariantCulture) + " از " +
                                   p.Total.ToString(CultureInfo.InvariantCulture) + " — سالم: " +
                                   p.HealthyCount.ToString(CultureInfo.InvariantCulture) + "، ناموفق: " +
                                   p.FailedCount.ToString(CultureInfo.InvariantCulture);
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
            errorText = ex is PiaStepException p ? p.Code + ": " + p.Message : ex.Message;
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
            _healthStore.Records[result.Target.Key] = new ServerHealthRecord
            {
                ServerKey = result.Target.Key,
                Healthy = result.Healthy,
                LatencyMs = result.LatencyMs,
                TestedAtUtc = now,
                Error = result.Error,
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
            _testStatusText.Text = "تست لغو شد — نتایج تست‌شده ذخیره شد. سالم: " + healthyCount.ToString(CultureInfo.InvariantCulture) +
                                   "، ناموفق: " + failedCount.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            var notRun = targets.Count - results.Count;
            _testStatusText.Text = label + " پایان یافت — سالم: " + healthyCount.ToString(CultureInfo.InvariantCulture) +
                                   "، ناموفق: " + failedCount.ToString(CultureInfo.InvariantCulture) +
                                   (notRun > 0 ? "، انجام‌نشده: " + notRun.ToString(CultureInfo.InvariantCulture) : "");
        }
        ApplyFilter();
    }

    private void UpdateStatus()
    {
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            _statusText.Text = "وضعیت اتصال: " + TrayLogic.StatusText(status, false);
            var currentIp = string.IsNullOrEmpty(_publicIp) ? "نامشخص" : _publicIp;
            var exitIp = string.IsNullOrEmpty(status.ExitIp) ? "—" : status.ExitIp;
            _ipText.Text = "IP عمومی فعلی: " + currentIp + "  |  IP خروج تونل: " + exitIp;
        }
        catch (Exception ex)
        {
            _statusText.Text = "وضعیت اتصال: نامشخص (" + ex.GetType().Name + ")";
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
        _disconnectButton.IsEnabled = !busy && TrayLogic.NeedsDisconnectPrompt(status);
        if (_connectBusy) return;
        if (_selectedTarget == null)
        {
            _selectionHintText.Text = loggedIn
                ? "برای اتصال، یک سرور را از فهرست انتخاب کنید (یا روی سرور دوبار کلیک کنید)."
                : "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.";
        }
        else if (!loggedIn)
        {
            _selectionHintText.Text = "برای اتصال، ابتدا وارد شوید (نام کاربری و رمز یا «ورود با نشست PIA»).";
        }
        else if (status.Connected)
        {
            _selectionHintText.Text = "متصل: " + status.Region + " / " + status.ServerIp;
        }
        else
        {
            _selectionHintText.Text = "سرور انتخاب‌شده: " + _selectedTarget.RegionId + " / " + _selectedTarget.Server.Ip;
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
            _selectionHintText.Text = "برای اتصال، ابتدا وارد شوید (نام کاربری و رمز یا «ورود با نشست PIA»).";
            return;
        }
        _connectBusy = true;
        UpdateConnectionButtons();
        _selectionHintText.Text = "در حال اتصال به " + target.RegionId + " (" + target.Server.Ip + ")…";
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
                int code = await Task.Run(() => cm.ConnectAsync(target.RegionId, preferredServerIp: target.Server.Ip));
                if (code != 0)
                {
                    var msg = TrayLogic.BestError(output, errors, "اتصال ناموفق بود.");
                    MessageBox.Show(
                        msg + "\n\nجزئیات در %ProgramData%\\PiaConfig\\logs\\pia-config.log",
                        "اتصال ناموفق بود",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning,
                        MessageBoxResult.OK,
                        MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8020", "main window connect failed: " + ex.GetType().Name + ": " + ex.Message);
            MessageBox.Show(ex.Message, "خطا", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }
        finally
        {
            _connectBusy = false;
            UpdateStatus();
        }
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_connectBusy || _testing || _speedTesting) return;
        _connectBusy = true;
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
                    var msg = TrayLogic.LastErrorOrDefault(errors, "قطع کامل انجام نشد.");
                    MessageBox.Show(msg, "قطع اتصال ناقص بود", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
                        MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8021", "main window disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            MessageBox.Show(ex.Message, "خطا", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }
        finally
        {
            _connectBusy = false;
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

    private void SelectTarget(ServerTarget target)
    {
        if (_speedTesting) return;
        _selectedTarget = target;
        _lastSpeedResult = "";
        UpdateSelectionVisuals();
        UpdateSpeedUi();
        UpdateConnectionButtons();
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var kv in _rowBorders)
        {
            bool selected = _selectedTarget != null && string.Equals(_selectedTarget.Key, kv.Key, StringComparison.OrdinalIgnoreCase);
            kv.Value.Background = selected ? SelectionBrush : Brushes.Transparent;
        }
    }

    private void UpdateSpeedUi()
    {
        if (_speedTesting)
        {
            _speedTestButton.IsEnabled = false;
            _cancelSpeedButton.IsEnabled = true;
            return;
        }
        var status = GetStatusSafe();
        bool canRun = false;
        string readiness;
        if (_selectedTarget is null)
        {
            readiness = "برای تست سرعت یک سرور را از فهرست انتخاب کنید.";
        }
        else if (!MainLogic.MatchesConnectedServer(_selectedTarget, status))
        {
            if (!status.Connected)
                readiness = "برای تست سرعت ابتدا به سرور انتخاب‌شده وصل شوید.";
            else
                readiness = "سرور انتخاب‌شده با سرور متصل یکی نیست (متصل: " + status.Region + " / " + status.ServerIp + ").";
        }
        else
        {
            readiness = "آماده برای تست سرعت " + _selectedTarget.RegionId + " (" + _selectedTarget.Server.Ip + ").";
            canRun = true;
        }
        _speedTestButton.IsEnabled = canRun && !_testing;
        _cancelSpeedButton.IsEnabled = false;
        _speedStatusText.Text = string.IsNullOrEmpty(_lastSpeedResult) ? readiness : readiness + " | " + _lastSpeedResult;
    }

    private static string FormatMb(long bytes)
    {
        return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture);
    }

    private async void SpeedTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_speedTesting || _testing) return;
        var target = _selectedTarget;
        if (target is null) return;
        if (!MainLogic.MatchesConnectedServer(target, GetStatusSafe()))
        {
            UpdateSpeedUi();
            return;
        }
        _speedTesting = true;
        _lastSpeedResult = "";
        _speedCts = new CancellationTokenSource();
        _speedTestButton.IsEnabled = false;
        _cancelSpeedButton.IsEnabled = true;
        _testDefaultButton.IsEnabled = false;
        _testAllButton.IsEnabled = false;
        _speedProgress.Maximum = SpeedTester.DefaultDownloadBytes;
        _speedProgress.Value = 0;
        _speedStatusText.Text = "در حال تست سرعت " + target.RegionId + " (" + target.Server.Ip + ")…";
        var progress = new Progress<SpeedTestProgress>(p =>
        {
            if (p.Phase == "download" && p.TotalBytes > 0)
            {
                _speedProgress.Maximum = p.TotalBytes;
                _speedProgress.Value = Math.Min(p.BytesRead, p.TotalBytes);
                _speedStatusText.Text = "در حال دانلود: " + FormatMb(p.BytesRead) + " / " + FormatMb(p.TotalBytes) +
                                        " مگابایت — " + p.Mbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps";
            }
            else if (p.Phase == "connect")
            {
                _speedStatusText.Text = "در حال اتصال به سرور تست سرعت…";
            }
        });
        SpeedTestResult result;
        try
        {
            var cts = _speedCts;
            result = await Task.Run(() => new SpeedTester().RunAsync(progress, cts.Token));
        }
        catch (Exception ex)
        {
            result = new SpeedTestResult { Ok = false, Error = ex.GetType().Name + ": " + ex.Message };
        }
        finally
        {
            _speedTesting = false;
            var oldCts = _speedCts;
            _speedCts = null;
            try { oldCts?.Dispose(); } catch { }
            _cancelSpeedButton.IsEnabled = false;
            _testDefaultButton.IsEnabled = !_testing;
            _testAllButton.IsEnabled = !_testing;
        }
        if (result.Canceled)
        {
            _lastSpeedResult = "تست سرعت لغو شد.";
        }
        else if (!result.Ok)
        {
            _lastSpeedResult = "تست سرعت ناموفق بود: " + result.Error;
        }
        else
        {
            _lastSpeedResult = "نتیجه: دانلود " + result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture) +
                               " Mbps — تأخیر " + result.LatencyMs.ToString(CultureInfo.InvariantCulture) +
                               " ms — " + FormatMb(result.BytesTransferred) + " مگابایت در " +
                               (result.ElapsedMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " ثانیه";
            if (result.BytesTransferred > 0)
            {
                _speedProgress.Maximum = Math.Max(result.BytesTransferred, _speedProgress.Maximum);
                _speedProgress.Value = result.BytesTransferred;
            }
        }
        UpdateSpeedUi();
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

    private async Task RefreshPublicIpAsync()
    {
        if (_loadingIp) return;
        _loadingIp = true;
        try
        {
            var ip = await ConnectionManager.QueryPublicIpAsync(4000);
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
