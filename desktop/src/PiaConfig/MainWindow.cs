using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>Main WPF window in Persian RTL: login, connection status/public IP, country list, search, filter and favorites.</summary>
public sealed class MainWindow : Window
{
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(107, 114, 128));
    private static readonly Brush CardBrush = new SolidColorBrush(Color.FromRgb(243, 244, 246));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(185, 28, 28));
    private static readonly Brush SuccessBrush = new SolidColorBrush(Color.FromRgb(22, 101, 52));

    private readonly TextBlock _statusText;
    private readonly TextBlock _ipText;
    private readonly TextBlock _loginStateText;
    private readonly TextBlock _loginMessage;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passBox;
    private readonly Button _loginButton;
    private readonly TextBox _searchBox;
    private readonly CheckBox _favOnlyCheck;
    private readonly TextBlock _listNote;
    private readonly TextBlock _footerText;
    private readonly StackPanel _rowsPanel;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _ipTimer;

    private List<RegionInfo> _allRegions = new();
    private string _publicIp = "";
    private bool _loadingList;
    private bool _loadingIp;

    public MainWindow()
    {
        Title = "PIA Config";
        Width = 840;
        Height = 660;
        MinWidth = 680;
        MinHeight = 520;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // --- header: title + connection status/public IP
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = "PIA Config", FontSize = 22, FontWeight = FontWeights.Bold });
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
        statusStack.Children.Add(new TextBlock
        {
            Text = "بدون kill-switch: اگر تونل قطع شود ممکن است ترافیک مستقیم برود.",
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
            BorderBrush = BorderBrush,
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

        // --- country/region list
        var listBorder = new Border
        {
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 8, 0, 0),
        };
        var listGrid = new Grid();
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var headerRow = BuildGridRow(44, 190, 0, 110, 90);
        headerRow.Background = CardBrush;
        AddCell(headerRow, 0, "علاقه‌مندی", true);
        AddCell(headerRow, 1, "شناسه", true);
        AddCell(headerRow, 2, "نام", true);
        AddCell(headerRow, 3, "کشور", true);
        AddCell(headerRow, 4, "سرور AWG", true);
        Grid.SetRow(headerRow, 0);
        listGrid.Children.Add(headerRow);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _rowsPanel = new StackPanel();
        scroll.Content = _rowsPanel;
        Grid.SetRow(scroll, 1);
        listGrid.Children.Add(scroll);
        listBorder.Child = listGrid;
        Grid.SetRow(listBorder, 3);
        root.Children.Add(listBorder);

        // --- footer
        _footerText = new TextBlock { Foreground = MutedBrush, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(_footerText, 4);
        root.Children.Add(_footerText);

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
            await LoadRegionsAsync();
            await RefreshPublicIpAsync();
        };
        Closed += (_, _) =>
        {
            _statusTimer.Stop();
            _ipTimer.Stop();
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
            await PiaApi.GetTokenAsync(user, pass);
            CredentialStore.Save(user, pass);
            _passBox.Clear();
            UpdateLoginState();
            SetLoginMessage("ورود موفق بود و رمز به‌صورت رمزنگاری‌شده ذخیره شد.", false, success: true);
        }
        catch (PiaStepException ex)
        {
            SetLoginMessage("ورود ناموفق بود: " + ex.Message, true);
        }
        catch (Exception ex)
        {
            SetLoginMessage("خطا در ورود: " + ex.Message, true);
        }
        finally
        {
            _loginButton.IsEnabled = true;
        }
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
    }

    private async Task LoadRegionsAsync()
    {
        if (_loadingList) return;
        _loadingList = true;
        _listNote.Text = "در حال دریافت فهرست سرورها…";
        try
        {
            var list = await PiaApi.GetServerListAsync();
            _allRegions = list.Regions.Where(r => r.AwgServers.Count > 0).ToList();
            _listNote.Text = list.FromCache ? "فهرست از نسخهٔ ذخیره‌شده بارگذاری شد (دسترسی به لیست آنلاین ممکن نشد)." : "";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _allRegions = new List<RegionInfo>();
            _rowsPanel.Children.Clear();
            _footerText.Text = "منطقه‌ای نمایش داده نشد.";
            _listNote.Text = "دریافت فهرست سرورها ناموفق بود: " + ex.Message;
        }
        finally
        {
            _loadingList = false;
        }
    }

    private void ApplyFilter()
    {
        var settings = SettingsStore.Load();
        bool favOnly = _favOnlyCheck.IsChecked == true;
        var filtered = MainLogic.FilterRegions(_allRegions, _searchBox.Text, favOnly, settings.Favorites);
        _rowsPanel.Children.Clear();
        foreach (var region in filtered)
        {
            _rowsPanel.Children.Add(BuildRow(region, MainLogic.IsFavorite(settings, region.Id)));
        }
        _footerText.Text = "نمایش " + filtered.Count.ToString(CultureInfo.InvariantCulture) + " منطقه از " +
                           _allRegions.Count.ToString(CultureInfo.InvariantCulture) + " | علاقه‌مندی‌ها: " +
                           settings.Favorites.Count.ToString(CultureInfo.InvariantCulture);
    }

    private FrameworkElement BuildRow(RegionInfo region, bool favorite)
    {
        var grid = BuildGridRow(44, 190, 0, 110, 90);
        grid.Margin = new Thickness(4, 3, 4, 3);

        var star = new Button
        {
            Content = favorite ? "★" : "☆",
            Width = 32,
            Height = 24,
            Padding = new Thickness(0),
            Foreground = favorite ? Brushes.Goldenrod : Brushes.Gray,
            ToolTip = favorite ? "حذف از علاقه‌مندی‌ها" : "افزودن به علاقه‌مندی‌ها",
            VerticalAlignment = VerticalAlignment.Center,
        };
        string regionId = region.Id;
        star.Click += (_, _) => ToggleFavorite(regionId);
        Grid.SetColumn(star, 0);
        grid.Children.Add(star);

        AddCell(grid, 1, region.Id);
        AddCell(grid, 2, region.Name);
        AddCell(grid, 3, region.Country);
        AddCell(grid, 4, region.AwgServers.Count.ToString(CultureInfo.InvariantCulture));
        return grid;
    }

    private static Grid BuildGridRow(double fixed0, double fixed1, double starWidth, double fixed3, double fixed4)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fixed0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fixed1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fixed3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fixed4) });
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
