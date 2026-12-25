using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>
/// Main WPF window in Persian RTL: account (login / PIA session / logout), connection status and
/// public IP, server list with search, favorites filter, per-server health status/latency, sorting,
/// default/full health tests with progress and cancel, and the on-demand speed test.
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly Brush AppBgBrush = Rgb(11, 14, 20);
    private static readonly Brush PanelBrush = Rgb(18, 23, 34);
    private static readonly Brush PanelAltBrush = Rgb(23, 29, 43);
    private static readonly Brush LineBrush = Rgb(35, 43, 58);
    private static readonly Brush TextBrush = Rgb(233, 238, 247);
    private static readonly Brush MutedBrush = Rgb(141, 152, 173);
    private static readonly Brush AccentBrush = Rgb(224, 138, 46);
    private static readonly Brush SuccessBrush = Rgb(59, 178, 124);
    private static readonly Brush ErrorBrush = Rgb(229, 107, 107);
    private static readonly Brush SelectionBrush = Rgb(42, 33, 24);
    private static readonly Brush HoverRowBrush = Rgb(26, 33, 47);

    private const string ThemeXaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <SolidColorBrush x:Key="TB" Color="#E9EEF7"/>
  <SolidColorBrush x:Key="MB" Color="#8D98AD"/>
  <SolidColorBrush x:Key="BB" Color="#232B3A"/>
  <SolidColorBrush x:Key="HB" Color="#1B2333"/>
  <SolidColorBrush x:Key="AB" Color="#E08A2E"/>
  <SolidColorBrush x:Key="AH" Color="#F09C40"/>
  <SolidColorBrush x:Key="AD" Color="#12161F"/>

  <Style x:Key="SecondaryButton" TargetType="Button">
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="Background" Value="#171D2B"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="12,7"/>
    <Setter Property="FontSize" Value="12"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="SnapsToDevicePixels" Value="True"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="{StaticResource HB}"/>
              <Setter TargetName="Bd" Property="BorderBrush" Value="#3A465E"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="Bd" Property="Opacity" Value="0.85"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.45"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="PrimaryButton" TargetType="Button">
    <Setter Property="Foreground" Value="{StaticResource AD}"/>
    <Setter Property="Background" Value="{StaticResource AB}"/>
    <Setter Property="BorderBrush" Value="{StaticResource AB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="FontWeight" Value="SemiBold"/>
    <Setter Property="Padding" Value="12,7"/>
    <Setter Property="FontSize" Value="12"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="SnapsToDevicePixels" Value="True"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="{StaticResource AH}"/>
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AH}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource TB}"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="Bd" Property="Opacity" Value="0.85"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="DangerButton" TargetType="Button">
    <Setter Property="Foreground" Value="#F08A8A"/>
    <Setter Property="Background" Value="#241318"/>
    <Setter Property="BorderBrush" Value="#6E3038"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="10,5"/>
    <Setter Property="FontSize" Value="11"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="SnapsToDevicePixels" Value="True"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="#3A1D21"/>
              <Setter TargetName="Bd" Property="BorderBrush" Value="#8A3D47"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="Bd" Property="Opacity" Value="0.85"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="GhostButton" TargetType="Button">
    <Setter Property="Foreground" Value="{StaticResource MB}"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="BorderBrush" Value="Transparent"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="6,4"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="SnapsToDevicePixels" Value="True"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="{StaticResource HB}"/>
              <Setter Property="Foreground" Value="{StaticResource TB}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="TextBox">
    <Setter Property="Background" Value="#0E131D"/>
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="8,6"/>
    <Setter Property="FontSize" Value="12"/>
    <Setter Property="CaretBrush" Value="{StaticResource AB}"/>
    <Setter Property="SelectionBrush" Value="{StaticResource AB}"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TextBox">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4">
            <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}" VerticalAlignment="Center" Focusable="False" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Hidden"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="PasswordBox">
    <Setter Property="Background" Value="#0E131D"/>
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="8,6"/>
    <Setter Property="FontSize" Value="12"/>
    <Setter Property="CaretBrush" Value="{StaticResource AB}"/>
    <Setter Property="SelectionBrush" Value="{StaticResource AB}"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="PasswordBox">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4">
            <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}" VerticalAlignment="Center" Focusable="False" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Hidden"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="CheckBox">
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="FontSize" Value="12"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel Orientation="Horizontal" Background="Transparent">
            <Border x:Name="Box" Width="16" Height="16" CornerRadius="3" Background="#0E131D" BorderBrush="{StaticResource BB}" BorderThickness="1" VerticalAlignment="Center">
              <Path x:Name="Check" Data="M 3 8 L 6.5 11.5 L 13 4.5" Stroke="{StaticResource AB}" StrokeThickness="2" Visibility="Collapsed"/>
            </Border>
            <ContentPresenter Margin="7,0,0,0" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Check" Property="Visibility" Value="Visible"/>
              <Setter TargetName="Box" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Box" Property="BorderBrush" Value="{StaticResource AH}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ProgressBar">
    <Setter Property="Height" Value="6"/>
    <Setter Property="Background" Value="#1B2231"/>
    <Setter Property="Foreground" Value="{StaticResource AB}"/>
    <Setter Property="BorderThickness" Value="0"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ProgressBar">
          <Grid>
            <Border x:Name="PART_Track" Background="{TemplateBinding Background}" CornerRadius="3"/>
            <Border x:Name="PART_Indicator" Background="{TemplateBinding Foreground}" CornerRadius="3" HorizontalAlignment="Left" VerticalAlignment="Stretch"/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ScrollBar">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Width" Value="8"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollBar">
          <Grid Background="Transparent">
            <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="{x:Static ScrollBar.PageUpCommand}" Focusable="False" Opacity="0">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="{x:Static ScrollBar.PageDownCommand}" Focusable="False" Opacity="0">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Border Background="#2C3648" CornerRadius="4" Margin="1"/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ToolTip">
    <Setter Property="Background" Value="#1B2333"/>
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="8,5"/>
    <Setter Property="FontSize" Value="11"/>
  </Style>
</ResourceDictionary>
""";

    private readonly TextBlock _statusText;
    private readonly Ellipse _statusDot;
    private readonly TextBlock _publicIpValue;
    private readonly TextBlock _exitIpValue;
    private readonly TextBlock _loginStateText;
    private readonly TextBlock _loginMessage;
    private readonly StackPanel _loginFormPanel;
    private readonly TextBox _userBox;
    private readonly PasswordBox _passBox;
    private readonly Button _loginButton;
    private readonly Button _sessionButton;
    private readonly Button _logoutButton;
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
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(ThemeXaml));
        Title = "PiaConfig — ابزار غیررسمی";
        Width = 1120;
        Height = 780;
        MinWidth = 940;
        MinHeight = 640;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = AppBgBrush;
        Foreground = TextBrush;
        FontFamily = LoadAppFont();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var root = new Grid { Margin = new Thickness(18, 14, 18, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // body

        // --- header: title + subtitle + version badge
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = "PiaConfig", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = TextBrush });
        titleStack.Children.Add(new TextBlock
        {
            Text = "ابزار غیررسمی برای اتصال به سرورهای AmneziaWG — وابسته به Private Internet Access نیست",
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        Grid.SetColumn(titleStack, 0);
        header.Children.Add(titleStack);
        var versionBadge = new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Top,
        };
        versionBadge.Child = new TextBlock
        {
            Text = "v" + AppPaths.Version,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = AccentBrush,
        };
        Grid.SetColumn(versionBadge, 1);
        header.Children.Add(versionBadge);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // --- body: right sidebar (in RTL the first column is on the right) + main server list
        var body = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(372) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // connection status card
        var statusStack = new StackPanel();
        statusStack.Children.Add(Caption("وضعیت اتصال"));
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _statusDot = new Ellipse { Width = 10, Height = 10, Fill = MutedBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        statusRow.Children.Add(_statusDot);
        _statusText = new TextBlock { FontSize = 17, FontWeight = FontWeights.Bold, Foreground = TextBrush, Text = "قطع", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        statusRow.Children.Add(_statusText);
        statusStack.Children.Add(statusRow);

        var ipGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var publicIpLabel = Caption("IP عمومی");
        Grid.SetRow(publicIpLabel, 0);
        Grid.SetColumn(publicIpLabel, 0);
        ipGrid.Children.Add(publicIpLabel);
        _publicIpValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRow(_publicIpValue, 0);
        Grid.SetColumn(_publicIpValue, 1);
        ipGrid.Children.Add(_publicIpValue);
        var exitIpLabel = Caption("IP خروج تونل");
        exitIpLabel.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(exitIpLabel, 1);
        Grid.SetColumn(exitIpLabel, 0);
        ipGrid.Children.Add(exitIpLabel);
        _exitIpValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        Grid.SetRow(_exitIpValue, 1);
        Grid.SetColumn(_exitIpValue, 1);
        ipGrid.Children.Add(_exitIpValue);
        statusStack.Children.Add(ipGrid);

        var actionGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _connectButton = MakeButton("اتصال به سرور انتخاب شده", "PrimaryButton", ConnectButton_Click);
        Grid.SetColumn(_connectButton, 0);
        actionGrid.Children.Add(_connectButton);
        _disconnectButton = MakeButton("قطع اتصال", "SecondaryButton", DisconnectButton_Click);
        _disconnectButton.MinWidth = 92;
        _disconnectButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_disconnectButton, 1);
        actionGrid.Children.Add(_disconnectButton);
        statusStack.Children.Add(actionGrid);

        _selectionHintText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
            Text = "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.",
        };
        statusStack.Children.Add(_selectionHintText);
        var killSwitchNote = Caption("بدون kill-switch: اگر تونل قطع شود ممکن است ترافیک مستقیم برود.");
        killSwitchNote.Margin = new Thickness(0, 8, 0, 0);
        statusStack.Children.Add(killSwitchNote);
        var statusCard = MakeCard(statusStack);
        var sidebar = new StackPanel();
        sidebar.Children.Add(statusCard);

        // account card
        var accountStack = new StackPanel();
        accountStack.Children.Add(SectionTitle("حساب کاربری"));
        var accountHeader = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        accountHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        accountHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _loginStateText = new TextBlock
        {
            Text = "وارد نشده اید.",
            FontWeight = FontWeights.SemiBold,
            Foreground = MutedBrush,
            FontSize = 12,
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
                LoginButton_Click(_loginButton, new RoutedEventArgs());
            }
        };

        var loginButtons = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _loginButton = MakeButton("ورود", "PrimaryButton", LoginButton_Click);
        Grid.SetColumn(_loginButton, 0);
        loginButtons.Children.Add(_loginButton);
        _sessionButton = MakeButton("ورود با نشست PIA", "SecondaryButton", SessionButton_Click);
        _sessionButton.Margin = new Thickness(8, 0, 0, 0);
        _sessionButton.ToolTip = "خواندن توکن از کلاینت رسمی PIA نصب شده روی همین سیستم (بدون درخواست شبکه)";
        Grid.SetColumn(_sessionButton, 1);
        loginButtons.Children.Add(_sessionButton);
        _loginFormPanel.Children.Add(loginButtons);
        var sessionHint = Caption("اگر کلاینت رسمی PIA روی همین سیستم وارد شده باشد، بدون اینترنت و رمز وارد می شوید.");
        sessionHint.Margin = new Thickness(0, 8, 0, 0);
        _loginFormPanel.Children.Add(sessionHint);
        accountStack.Children.Add(_loginFormPanel);

        _loginMessage = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontSize = 11, Foreground = MutedBrush };
        accountStack.Children.Add(_loginMessage);
        var accountCard = MakeCard(accountStack);
        accountCard.Margin = new Thickness(0, 12, 0, 0);
        sidebar.Children.Add(accountCard);

        // tools card: health tests + speed test
        var toolsStack = new StackPanel();
        toolsStack.Children.Add(SectionTitle("تست سرورها"));
        var healthLabel = Caption("تست سلامت");
        healthLabel.Margin = new Thickness(0, 8, 0, 0);
        toolsStack.Children.Add(healthLabel);
        var testButtons = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _testDefaultButton = MakeButton("تست پیش فرض", "SecondaryButton", TestDefaultButton_Click);
        _testDefaultButton.FontSize = 11;
        _testDefaultButton.Padding = new Thickness(6, 6, 6, 6);
        Grid.SetColumn(_testDefaultButton, 0);
        testButtons.Children.Add(_testDefaultButton);
        _testAllButton = MakeButton("تست همه", "SecondaryButton", TestAllButton_Click);
        _testAllButton.FontSize = 11;
        _testAllButton.Padding = new Thickness(6, 6, 6, 6);
        _testAllButton.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_testAllButton, 1);
        testButtons.Children.Add(_testAllButton);
        _cancelTestButton = MakeButton("لغو تست", "SecondaryButton", CancelTestButton_Click);
        _cancelTestButton.FontSize = 11;
        _cancelTestButton.Padding = new Thickness(6, 6, 6, 6);
        _cancelTestButton.Margin = new Thickness(6, 0, 0, 0);
        _cancelTestButton.IsEnabled = false;
        Grid.SetColumn(_cancelTestButton, 2);
        testButtons.Children.Add(_cancelTestButton);
        toolsStack.Children.Add(testButtons);
        _testProgress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 10, 0, 0) };
        toolsStack.Children.Add(_testProgress);
        _testStatusText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Text = "برای بررسی سلامت سرورها یکی از دکمه های تست را بزنید.",
        };
        toolsStack.Children.Add(_testStatusText);

        var divider = new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 14, 0, 12) };
        toolsStack.Children.Add(divider);

        toolsStack.Children.Add(Caption("تست سرعت"));
        var speedButtons = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _speedTestButton = MakeButton("تست سرعت سرور انتخاب شده", "SecondaryButton", SpeedTestButton_Click);
        _speedTestButton.FontSize = 11;
        _speedTestButton.Padding = new Thickness(6, 6, 6, 6);
        Grid.SetColumn(_speedTestButton, 0);
        speedButtons.Children.Add(_speedTestButton);
        _cancelSpeedButton = MakeButton("لغو تست سرعت", "SecondaryButton", CancelSpeedButton_Click);
        _cancelSpeedButton.FontSize = 11;
        _cancelSpeedButton.Padding = new Thickness(6, 6, 6, 6);
        _cancelSpeedButton.Margin = new Thickness(6, 0, 0, 0);
        _cancelSpeedButton.IsEnabled = false;
        Grid.SetColumn(_cancelSpeedButton, 1);
        speedButtons.Children.Add(_cancelSpeedButton);
        toolsStack.Children.Add(speedButtons);
        _speedProgress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 10, 0, 0) };
        toolsStack.Children.Add(_speedProgress);
        _speedStatusText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Text = "برای تست سرعت یک سرور را از فهرست انتخاب کنید.",
        };
        toolsStack.Children.Add(_speedStatusText);
        var toolsCard = MakeCard(toolsStack);
        toolsCard.Margin = new Thickness(0, 12, 0, 0);
        sidebar.Children.Add(toolsCard);

        var sidebarScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = sidebar,
        };
        Grid.SetColumn(sidebarScroll, 0);
        body.Children.Add(sidebarScroll);

        // main card: server list
        var listGrid = new Grid();
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // search/filter
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // column headers
        listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // rows
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer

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
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 10, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(_listNote, 1);
        listHeader.Children.Add(_listNote);
        _refreshButton = MakeButton("بروزرسانی فهرست", "SecondaryButton", RefreshButton_Click);
        _refreshButton.FontSize = 11;
        _refreshButton.Padding = new Thickness(10, 5, 10, 5);
        Grid.SetColumn(_refreshButton, 2);
        listHeader.Children.Add(_refreshButton);
        Grid.SetRow(listHeader, 0);
        listGrid.Children.Add(listHeader);

        var searchRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var searchLabel = Caption("جستجو");
        searchLabel.VerticalAlignment = VerticalAlignment.Center;
        searchLabel.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(searchLabel, 0);
        searchRow.Children.Add(searchLabel);
        _searchBox = new TextBox { VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_searchBox, "جستجو در سرورها");
        _searchBox.ToolTip = "جستجو در منطقه، کشور، IP یا نام سرور";
        _searchBox.TextChanged += (_, _) => ApplyFilter();
        Grid.SetColumn(_searchBox, 1);
        searchRow.Children.Add(_searchBox);
        _favOnlyCheck = new CheckBox { Content = "فقط علاقه مندی ها", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        _favOnlyCheck.Checked += (_, _) => ApplyFilter();
        _favOnlyCheck.Unchecked += (_, _) => ApplyFilter();
        Grid.SetColumn(_favOnlyCheck, 2);
        searchRow.Children.Add(_favOnlyCheck);
        _lastUpdatedText = new TextBlock { Foreground = MutedBrush, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        Grid.SetColumn(_lastUpdatedText, 3);
        searchRow.Children.Add(_lastUpdatedText);
        Grid.SetRow(searchRow, 1);
        listGrid.Children.Add(searchRow);

        var headerRow = BuildGridRow();
        headerRow.Background = PanelAltBrush;
        headerRow.Margin = new Thickness(0, 10, 0, 0);
        AddCell(headerRow, 0, "علاقه", true, true);
        AddCell(headerRow, 1, "منطقه", true, true);
        AddCell(headerRow, 2, "سرور", true, true);
        AddCell(headerRow, 3, "وضعیت", true, true);
        AddCell(headerRow, 4, "تاخیر", true, true);
        AddCell(headerRow, 5, "آخرین تست", true, true);
        Grid.SetRow(headerRow, 2);
        listGrid.Children.Add(headerRow);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 4, 0, 0) };
        _rowsPanel = new StackPanel();
        scroll.Content = _rowsPanel;
        Grid.SetRow(scroll, 3);
        listGrid.Children.Add(scroll);

        _footerText = new TextBlock { Foreground = MutedBrush, FontSize = 11, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(_footerText, 4);
        listGrid.Children.Add(_footerText);

        var listCard = MakeCard(listGrid);
        Grid.SetColumn(listCard, 2);
        body.Children.Add(listCard);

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

    private static Brush Rgb(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static FontFamily LoadAppFont()
    {
        try
        {
            return new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Vazirmatn");
        }
        catch
        {
            return new FontFamily("Segoe UI");
        }
    }

    private Border MakeCard(FrameworkElement content)
    {
        return new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(14),
            Child = content,
        };
    }

    private Button MakeButton(string text, string styleKey, RoutedEventHandler click)
    {
        var button = new Button { Content = text, Style = (Style)FindResource(styleKey) };
        button.Click += click;
        return button;
    }

    private static TextBlock SectionTitle(string text)
    {
        return new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = TextBrush };
    }

    private static TextBlock Caption(string text)
    {
        return new TextBlock { Text = text, FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    }

    private static TextBlock FieldLabel(string text)
    {
        return new TextBlock { Text = text, FontSize = 11, Foreground = MutedBrush, Margin = new Thickness(0, 8, 0, 4) };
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
            SetLoginMessage(LoginFailureText(ex), true);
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

    private static string LoginFailureText(PiaStepException ex)
    {
        if (string.Equals(ex.Message, "invalid username or password", StringComparison.OrdinalIgnoreCase))
        {
            return "ورود ناموفق بود: نام کاربری یا رمز عبور نادرست است.";
        }
        if (ex.Message.StartsWith("token request failed", StringComparison.OrdinalIgnoreCase))
        {
            return "ورود ناموفق بود: اتصال به سرورهای ورود PIA برقرار نشد. چند لحظه بعد دوباره تلاش کنید. جزئیات در لاگ برنامه ثبت شد.";
        }
        return "ورود ناموفق بود: " + ex.Message;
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
            SetLoginMessage("ذخیره نشست PIA ناموفق بود: " + ex.Message, true);
            return;
        }
        _userBox.Text = session.Username;
        _passBox.Clear();
        UpdateLoginState();
        SetLoginMessage("از نشست کلاینت PIA وارد شدید؛ توکن به صورت رمزنگاری شده ذخیره شد.", false, success: true);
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
                _loginStateText.Text = "وارد شده اید: " + username;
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
            var list = await PiaApi.GetServerListAsync();
            _allTargets = ServerHealthLogic.Flatten(list.Regions);
            _listFetchedAtUtc = list.FetchedAtUtc;
            _listFromCache = list.FromCache;
            _listNote.Text = list.FromCache
                ? "بروزرسانی آنلاین ناموفق بود؛ آخرین نسخه ذخیره شده استفاده شد."
                : "فهرست سرورها بروزرسانی شد.";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _listNote.Text = "بروزرسانی فهرست سرورها ناموفق بود: " + ex.Message +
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
        var text = "آخرین بروزرسانی فهرست: " + MainLogic.FormatLastUpdated(_listFetchedAtUtc);
        if (_listFromCache) text += " (نسخه ذخیره شده)";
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
                           _allTargets.Count.ToString(CultureInfo.InvariantCulture) + " | علاقه مندی ها: " +
                           settings.Favorites.Count.ToString(CultureInfo.InvariantCulture);
        UpdateSpeedUi();
    }

    private FrameworkElement BuildRow(ServerTarget target, bool favorite, ServerHealthRecord? record, DateTimeOffset now)
    {
        var grid = BuildGridRow();
        grid.Margin = new Thickness(4, 0, 4, 0);

        var star = new Button
        {
            Content = favorite ? "★" : "☆",
            Width = 30,
            Height = 24,
            Padding = new Thickness(0),
            FontSize = 13,
            Style = (Style)FindResource("GhostButton"),
            Foreground = favorite ? AccentBrush : MutedBrush,
            ToolTip = favorite ? "حذف منطقه از علاقه مندی ها" : "افزودن منطقه به علاقه مندی ها",
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        string regionId = target.RegionId;
        star.Click += (_, _) => ToggleFavorite(regionId);
        Grid.SetColumn(star, 0);
        grid.Children.Add(star);

        AddCell(grid, 1, target.RegionId, bold: true);
        AddCell(grid, 2, target.Server.Ip, muted: true);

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
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 6, 0),
            ToolTip = record != null && !string.IsNullOrEmpty(record.Error) ? record.Error : null,
        };
        Grid.SetColumn(statusCell, 3);
        grid.Children.Add(statusCell);

        string latency = status == HealthStatus.Healthy && record != null
            ? record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"
            : "—";
        AddCell(grid, 4, latency, muted: status != HealthStatus.Healthy);

        string lastTest = record != null
            ? record.TestedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : "—";
        AddCell(grid, 5, lastTest, muted: true);

        bool selected = IsSelected(target);
        var rowBorder = new Border
        {
            Background = selected ? SelectionBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(3),
            Child = grid,
            Cursor = Cursors.Hand,
            Padding = new Thickness(2, 0, 2, 0),
            MinHeight = 32,
        };
        rowBorder.MouseEnter += (_, _) =>
        {
            if (!IsSelected(target)) rowBorder.Background = HoverRowBrush;
        };
        rowBorder.MouseLeave += (_, _) =>
        {
            rowBorder.Background = IsSelected(target) ? SelectionBrush : Brushes.Transparent;
        };
        rowBorder.MouseLeftButtonDown += async (_, e) =>
        {
            SelectTarget(target);
            if (e.ClickCount == 2) await ConnectSelectedAsync();
        };
        _rowBorders[target.Key] = rowBorder;
        return rowBorder;
    }

    private bool IsSelected(ServerTarget target)
    {
        return _selectedTarget != null && string.Equals(_selectedTarget.Key, target.Key, StringComparison.OrdinalIgnoreCase);
    }

    private static Grid BuildGridRow()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
        return grid;
    }

    private static void AddCell(Grid grid, int column, string text, bool bold = false, bool muted = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = muted ? MutedBrush : TextBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 6, 0),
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
            _testStatusText.Text = "سروری برای تست پیش فرض انتخاب نشد (فهرست خالی است یا همه سرورها اخیرا ناموفق بوده اند).";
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
        var answer = MessageBox.Show(
            "همه " + targets.Count.ToString(CultureInfo.InvariantCulture) + " سرور AWG تست می شوند؛ ممکن است چند دقیقه طول بکشد. ادامه می دهید؟",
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
            _testStatusText.Text = "تست لغو شد — نتایج تست شده ذخیره شد. سالم: " + healthyCount.ToString(CultureInfo.InvariantCulture) +
                                   "، ناموفق: " + failedCount.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            var notRun = targets.Count - results.Count;
            _testStatusText.Text = label + " پایان یافت — سالم: " + healthyCount.ToString(CultureInfo.InvariantCulture) +
                                   "، ناموفق: " + failedCount.ToString(CultureInfo.InvariantCulture) +
                                   (notRun > 0 ? "، انجام نشده: " + notRun.ToString(CultureInfo.InvariantCulture) : "");
        }
        ApplyFilter();
    }

    private void UpdateStatus()
    {
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            _statusText.Text = TrayLogic.StatusText(status, false);
            if (status.Connected)
            {
                _statusDot.Fill = SuccessBrush;
            }
            else if (TrayLogic.NeedsDisconnectPrompt(status))
            {
                _statusDot.Fill = AccentBrush;
            }
            else
            {
                _statusDot.Fill = MutedBrush;
            }
            _statusText.Foreground = TextBrush;
            _publicIpValue.Text = string.IsNullOrEmpty(_publicIp) ? "—" : _publicIp;
            _exitIpValue.Text = string.IsNullOrEmpty(status.ExitIp) ? "—" : status.ExitIp;
        }
        catch (Exception ex)
        {
            _statusText.Text = "نامشخص (" + ex.GetType().Name + ")";
            _statusDot.Fill = ErrorBrush;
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
            _selectionHintText.Text = "برای اتصال، ابتدا وارد شوید (نام کاربری و رمز یا ورود با نشست PIA).";
        }
        else if (status.Connected)
        {
            _selectionHintText.Text = "متصل: " + status.Region + " / " + status.ServerIp;
        }
        else
        {
            _selectionHintText.Text = "سرور انتخاب شده: " + _selectedTarget.RegionId + " / " + _selectedTarget.Server.Ip;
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
            _selectionHintText.Text = "برای اتصال، ابتدا وارد شوید (نام کاربری و رمز یا ورود با نشست PIA).";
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
                readiness = "برای تست سرعت ابتدا به سرور انتخاب شده وصل شوید.";
            else
                readiness = "سرور انتخاب شده با سرور متصل یکی نیست (متصل: " + status.Region + " / " + status.ServerIp + ").";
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
                               " Mbps — تاخیر " + result.LatencyMs.ToString(CultureInfo.InvariantCulture) +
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
