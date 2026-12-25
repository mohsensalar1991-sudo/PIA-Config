using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>
/// Main WPF window in Persian RTL: dark dashboard theme, custom title bar, account (login / PIA
/// session / logout), connection status and IPs, server list with search, country filter,
/// professional sorting, colored latency, health tests, speed test and an important-events tab.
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
    private static readonly Brush SelectionBrush = Rgb(48, 36, 22);
    private static readonly Brush HoverRowBrush = Rgb(26, 33, 47);
    private static readonly Brush LatencyGoodBrush = Rgb(156, 207, 90);
    private static readonly Brush LatencyMediumBrush = Rgb(224, 169, 62);
    private static readonly Brush LatencySlowBrush = Rgb(229, 138, 69);

    private static readonly string[] SortLabels =
    {
        "پیش فرض",
        "کمترین تاخیر",
        "بیشترین سرعت",
        "نام منطقه",
        "کشور",
    };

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
    <Setter Property="Padding" Value="14,8"/>
    <Setter Property="FontSize" Value="13"/>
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
    <Setter Property="Padding" Value="14,8"/>
    <Setter Property="FontSize" Value="13"/>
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
    <Setter Property="Padding" Value="12,6"/>
    <Setter Property="FontSize" Value="12.5"/>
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

  <Style x:Key="TitleBarButton" TargetType="Button">
    <Setter Property="Width" Value="44"/>
    <Setter Property="Height" Value="34"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="BorderThickness" Value="0"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="{StaticResource HB}"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="Bd" Property="Opacity" Value="0.75"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="TitleBarCloseButton" TargetType="Button" BasedOn="{StaticResource TitleBarButton}">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="#C42B1C"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="Bd" Property="Background" Value="#A02418"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="NavButton" TargetType="Button">
    <Setter Property="Foreground" Value="{StaticResource MB}"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="BorderBrush" Value="Transparent"/>
    <Setter Property="BorderThickness" Value="0,0,0,2"/>
    <Setter Property="Padding" Value="14,6"/>
    <Setter Property="FontSize" Value="13.5"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter Property="Foreground" Value="{StaticResource TB}"/>
              <Setter TargetName="Bd" Property="Background" Value="{StaticResource HB}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="NavButtonActive" TargetType="Button" BasedOn="{StaticResource NavButton}">
    <Setter Property="Foreground" Value="{StaticResource AB}"/>
    <Setter Property="FontWeight" Value="SemiBold"/>
    <Setter Property="BorderBrush" Value="{StaticResource AB}"/>
    <Setter Property="Background" Value="#241C13"/>
  </Style>

  <Style TargetType="TextBox">
    <Setter Property="Background" Value="#0E131D"/>
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="10,8"/>
    <Setter Property="FontSize" Value="13.5"/>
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
    <Setter Property="Padding" Value="10,8"/>
    <Setter Property="FontSize" Value="13.5"/>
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
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel Orientation="Horizontal" Background="Transparent">
            <Border x:Name="Box" Width="17" Height="17" CornerRadius="3" Background="#0E131D" BorderBrush="{StaticResource BB}" BorderThickness="1" VerticalAlignment="Center">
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
    <Setter Property="Height" Value="8"/>
    <Setter Property="Background" Value="#1B2231"/>
    <Setter Property="Foreground" Value="{StaticResource AB}"/>
    <Setter Property="BorderThickness" Value="0"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ProgressBar">
          <Grid>
            <Border x:Name="PART_Track" Background="{TemplateBinding Background}" CornerRadius="4"/>
            <Border x:Name="PART_Indicator" Background="{TemplateBinding Foreground}" CornerRadius="4" HorizontalAlignment="Left" VerticalAlignment="Stretch"/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="ComboToggle" TargetType="ToggleButton">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="ClickMode" Value="Press"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ToggleButton">
          <Border Background="Transparent"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBox">
    <Setter Property="Foreground" Value="{StaticResource TB}"/>
    <Setter Property="Background" Value="#0E131D"/>
    <Setter Property="BorderBrush" Value="{StaticResource BB}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Height" Value="36"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="MaxDropDownHeight" Value="320"/>
    <Setter Property="ItemContainerStyle">
      <Setter.Value>
        <Style TargetType="ComboBoxItem">
          <Setter Property="Foreground" Value="{StaticResource TB}"/>
          <Setter Property="Background" Value="Transparent"/>
          <Setter Property="Padding" Value="10,7"/>
          <Setter Property="FontSize" Value="13"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ComboBoxItem">
                <Border x:Name="Bd" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" CornerRadius="3">
                  <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Right"/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsHighlighted" Value="True">
                    <Setter TargetName="Bd" Property="Background" Value="{StaticResource HB}"/>
                  </Trigger>
                  <Trigger Property="IsSelected" Value="True">
                    <Setter Property="Foreground" Value="{StaticResource AB}"/>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
      </Setter.Value>
    </Setter>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid>
            <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4"/>
            <ToggleButton x:Name="ToggleButton" Style="{StaticResource ComboToggle}" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"/>
            <ContentPresenter x:Name="ContentSite" IsHitTestVisible="False" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}" Margin="12,0,32,0" VerticalAlignment="Center" HorizontalAlignment="Right"/>
            <TextBlock Text="▾" Foreground="{StaticResource MB}" FontSize="12" VerticalAlignment="Center" HorizontalAlignment="Left" Margin="12,0,0,0" IsHitTestVisible="False"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False" PopupAnimation="Fade">
              <Border Background="#121722" BorderBrush="{StaticResource BB}" BorderThickness="1" CornerRadius="4" MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Margin="0,2,0,0">
                <ScrollViewer VerticalScrollBarVisibility="Auto">
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="Bd" Property="Opacity" Value="0.5"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocusWithin" Value="True">
              <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AB}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ScrollBar">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Width" Value="9"/>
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
    <Setter Property="Padding" Value="9,6"/>
    <Setter Property="FontSize" Value="12"/>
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
    private readonly ComboBox _sortCombo;
    private readonly ComboBox _countryCombo;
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
    private bool _updatingCountries;

    public MainWindow(TrayController? tray = null)
    {
        _tray = tray;
        _healthStore = ServerHealthStore.Load();
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(ThemeXaml));
        Title = "PiaConfig";
        Width = 1220;
        Height = 840;
        MinWidth = 1060;
        MinHeight = 720;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = AppBgBrush;
        Foreground = TextBrush;
        FontSize = 13.5;
        FontFamily = LoadAppFont();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        var windowIcon = LoadWindowIcon();
        if (windowIcon is not null) Icon = windowIcon;
        var chrome = new WindowChrome
        {
            CaptionHeight = 46,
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
        var headerGrid = new Grid { Height = 46 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // window buttons
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // app icon + title
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // version
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // drag area
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // tabs

        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _minButton = MakeTitleBarButton(TitleGlyph("M 2,7 L 12,7"), "TitleBarButton", (_, _) => WindowState = WindowState.Minimized, "کوچک کردن پنجره");
        windowButtons.Children.Add(_minButton);
        _maxButton = MakeTitleBarButton(TitleGlyph("M 2,2 L 12,2 L 12,12 L 2,12 Z"), "TitleBarButton", (_, _) => ToggleMaximize(), "بزرگ کردن پنجره");
        windowButtons.Children.Add(_maxButton);
        _closeButton = MakeTitleBarButton(TitleGlyph("M 2,2 L 12,12 M 12,2 L 2,12"), "TitleBarCloseButton", (_, _) => Close(), "بستن پنجره");
        windowButtons.Children.Add(_closeButton);
        Grid.SetColumn(windowButtons, 0);
        headerGrid.Children.Add(windowButtons);

        var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        if (windowIcon is not null)
        {
            brandRow.Children.Add(new Image { Source = windowIcon, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        }
        brandRow.Children.Add(new TextBlock { Text = "PiaConfig", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center });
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
            FontSize = 12.5,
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

        var content = new Grid { Margin = new Thickness(18, 12, 18, 16) };
        Grid.SetRow(content, 1);
        root.Children.Add(content);

        // --- dashboard tab (sidebar + server list)
        _dashboardHost = new Grid();
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _dashboardHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(_dashboardHost);

        // connection status card
        var statusStack = new StackPanel();
        statusStack.Children.Add(Caption("وضعیت اتصال"));
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _statusDot = new Ellipse { Width = 11, Height = 11, Fill = MutedBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        statusRow.Children.Add(_statusDot);
        _statusText = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextBrush, Text = "قطع", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        statusRow.Children.Add(_statusText);
        statusStack.Children.Add(statusRow);

        var ipGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var publicIpLabel = Caption("IP عمومی");
        Grid.SetRow(publicIpLabel, 0);
        Grid.SetColumn(publicIpLabel, 0);
        ipGrid.Children.Add(publicIpLabel);
        _publicIpValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 13.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRow(_publicIpValue, 0);
        Grid.SetColumn(_publicIpValue, 1);
        ipGrid.Children.Add(_publicIpValue);
        var exitIpLabel = Caption("IP خروج تونل");
        exitIpLabel.Margin = new Thickness(0, 5, 0, 0);
        Grid.SetRow(exitIpLabel, 1);
        Grid.SetColumn(exitIpLabel, 0);
        ipGrid.Children.Add(exitIpLabel);
        _exitIpValue = new TextBlock { Text = "—", Foreground = TextBrush, FontSize = 13.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 0) };
        Grid.SetRow(_exitIpValue, 1);
        Grid.SetColumn(_exitIpValue, 1);
        ipGrid.Children.Add(_exitIpValue);
        statusStack.Children.Add(ipGrid);

        var actionGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _connectButton = MakeButton("اتصال به سرور انتخاب شده", "PrimaryButton", ConnectButton_Click);
        _connectButton.FontSize = 14;
        Grid.SetColumn(_connectButton, 0);
        actionGrid.Children.Add(_connectButton);
        _disconnectButton = MakeButton("قطع اتصال", "SecondaryButton", DisconnectButton_Click);
        _disconnectButton.MinWidth = 104;
        _disconnectButton.FontSize = 13.5;
        _disconnectButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_disconnectButton, 1);
        actionGrid.Children.Add(_disconnectButton);
        statusStack.Children.Add(actionGrid);

        _selectionHintText = new TextBlock
        {
            Foreground = MutedBrush,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 11, 0, 0),
            Text = "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.",
        };
        statusStack.Children.Add(_selectionHintText);
        var protectionNote = Caption("اگر اتصال امن قطع شود، ممکن است اینترنت شما به صورت عادی و بدون محافظت ادامه پیدا کند.");
        protectionNote.Margin = new Thickness(0, 9, 0, 0);
        statusStack.Children.Add(protectionNote);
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
            FontSize = 13,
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

        var loginButtons = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        loginButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _loginButton = MakeButton("ورود", "PrimaryButton", LoginButton_Click);
        _loginButton.FontSize = 14;
        Grid.SetColumn(_loginButton, 0);
        loginButtons.Children.Add(_loginButton);
        _sessionButton = MakeButton("ورود با نشست PIA", "SecondaryButton", SessionButton_Click);
        _sessionButton.FontSize = 13;
        _sessionButton.Margin = new Thickness(8, 0, 0, 0);
        _sessionButton.ToolTip = "خواندن توکن از کلاینت رسمی PIA نصب شده روی همین سیستم، بدون درخواست شبکه";
        Grid.SetColumn(_sessionButton, 1);
        loginButtons.Children.Add(_sessionButton);
        _loginFormPanel.Children.Add(loginButtons);
        var sessionHint = Caption("اگر کلاینت رسمی PIA روی همین سیستم وارد شده باشد، بدون اینترنت و رمز وارد می شوید.");
        sessionHint.Margin = new Thickness(0, 9, 0, 0);
        _loginFormPanel.Children.Add(sessionHint);
        accountStack.Children.Add(_loginFormPanel);

        _loginMessage = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 0), FontSize = 12.5, Foreground = MutedBrush };
        accountStack.Children.Add(_loginMessage);
        var accountCard = MakeCard(accountStack);
        accountCard.Margin = new Thickness(0, 14, 0, 0);
        sidebar.Children.Add(accountCard);

        // tools card: health tests + speed test
        var toolsStack = new StackPanel();
        toolsStack.Children.Add(SectionTitle("تست سرورها"));
        var healthLabel = Caption("تست سلامت");
        healthLabel.Margin = new Thickness(0, 9, 0, 0);
        toolsStack.Children.Add(healthLabel);
        var testButtons = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        testButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _testDefaultButton = MakeButton("تست پیش فرض", "SecondaryButton", TestDefaultButton_Click);
        _testDefaultButton.FontSize = 12.5;
        _testDefaultButton.Padding = new Thickness(6, 7, 6, 7);
        Grid.SetColumn(_testDefaultButton, 0);
        testButtons.Children.Add(_testDefaultButton);
        _testAllButton = MakeButton("تست همه", "SecondaryButton", TestAllButton_Click);
        _testAllButton.FontSize = 12.5;
        _testAllButton.Padding = new Thickness(6, 7, 6, 7);
        _testAllButton.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_testAllButton, 1);
        testButtons.Children.Add(_testAllButton);
        _cancelTestButton = MakeButton("لغو تست", "SecondaryButton", CancelTestButton_Click);
        _cancelTestButton.FontSize = 12.5;
        _cancelTestButton.Padding = new Thickness(6, 7, 6, 7);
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
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0),
            Text = "برای بررسی سلامت سرورها یکی از دکمه های تست را بزنید.",
        };
        toolsStack.Children.Add(_testStatusText);

        var divider = new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 15, 0, 13) };
        toolsStack.Children.Add(divider);

        toolsStack.Children.Add(Caption("تست سرعت"));
        var speedButtons = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        speedButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _speedTestButton = MakeButton("تست سرعت سرور انتخاب شده", "SecondaryButton", SpeedTestButton_Click);
        _speedTestButton.FontSize = 12.5;
        _speedTestButton.Padding = new Thickness(6, 7, 6, 7);
        Grid.SetColumn(_speedTestButton, 0);
        speedButtons.Children.Add(_speedTestButton);
        _cancelSpeedButton = MakeButton("لغو تست سرعت", "SecondaryButton", CancelSpeedButton_Click);
        _cancelSpeedButton.FontSize = 12.5;
        _cancelSpeedButton.Padding = new Thickness(6, 7, 6, 7);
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
            FontSize = 12.5,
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
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // search/filter
        listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // sort/country + updated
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
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 10, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(_listNote, 1);
        listHeader.Children.Add(_listNote);
        _refreshButton = MakeButton("بروزرسانی فهرست", "SecondaryButton", RefreshButton_Click);
        _refreshButton.FontSize = 12.5;
        _refreshButton.Padding = new Thickness(11, 6, 11, 6);
        Grid.SetColumn(_refreshButton, 2);
        listHeader.Children.Add(_refreshButton);
        Grid.SetRow(listHeader, 0);
        listGrid.Children.Add(listHeader);

        var searchRow = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var searchLabel = Caption("جستجو");
        searchLabel.FontSize = 12.5;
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
        Grid.SetRow(searchRow, 1);
        listGrid.Children.Add(searchRow);

        var filterRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sortLabel = Caption("مرتب سازی");
        sortLabel.FontSize = 12.5;
        sortLabel.VerticalAlignment = VerticalAlignment.Center;
        sortLabel.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(sortLabel, 0);
        filterRow.Children.Add(sortLabel);
        _sortCombo = new ComboBox { Width = 150, ItemsSource = SortLabels };
        AutomationProperties.SetName(_sortCombo, "مرتب سازی سرورها");
        _sortCombo.SelectedIndex = 0;
        _sortCombo.SelectionChanged += (_, _) =>
        {
            if (_sortCombo.SelectedIndex >= 0) ApplyFilter();
        };
        Grid.SetColumn(_sortCombo, 1);
        filterRow.Children.Add(_sortCombo);
        var countryLabel = Caption("کشور");
        countryLabel.FontSize = 12.5;
        countryLabel.VerticalAlignment = VerticalAlignment.Center;
        countryLabel.Margin = new Thickness(14, 0, 8, 0);
        Grid.SetColumn(countryLabel, 2);
        filterRow.Children.Add(countryLabel);
        _countryCombo = new ComboBox { Width = 165, DisplayMemberPath = "Label" };
        AutomationProperties.SetName(_countryCombo, "فیلتر کشور");
        _countryCombo.SelectionChanged += (_, _) =>
        {
            if (!_updatingCountries && _countryCombo.SelectedIndex >= 0) ApplyFilter();
        };
        Grid.SetColumn(_countryCombo, 3);
        filterRow.Children.Add(_countryCombo);
        _lastUpdatedText = new TextBlock { Foreground = MutedBrush, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        Grid.SetColumn(_lastUpdatedText, 5);
        filterRow.Children.Add(_lastUpdatedText);
        Grid.SetRow(filterRow, 2);
        listGrid.Children.Add(filterRow);

        var headerRow = BuildGridRow();
        headerRow.Background = PanelAltBrush;
        headerRow.Margin = new Thickness(0, 11, 0, 0);
        AddCell(headerRow, 0, "علاقه", true, true);
        AddCell(headerRow, 1, "منطقه", true, true);
        AddCell(headerRow, 2, "سرور", true, true);
        AddCell(headerRow, 3, "وضعیت", true, true);
        AddCell(headerRow, 4, "تاخیر", true, true);
        AddCell(headerRow, 5, "سرعت", true, true);
        AddCell(headerRow, 6, "آخرین تست", true, true);
        Grid.SetRow(headerRow, 3);
        listGrid.Children.Add(headerRow);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 5, 0, 0) };
        _rowsPanel = new StackPanel();
        scroll.Content = _rowsPanel;
        Grid.SetRow(scroll, 4);
        listGrid.Children.Add(scroll);

        var footerGrid = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _footerText = new TextBlock { Foreground = MutedBrush, FontSize = 12.5 };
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
        _logNote.FontSize = 12.5;
        _logNote.VerticalAlignment = VerticalAlignment.Center;
        _logNote.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(_logNote, 1);
        logHeader.Children.Add(_logNote);
        var copyLogButton = MakeButton("کپی گزارش", "SecondaryButton", CopyLogButton_Click);
        copyLogButton.FontSize = 12.5;
        copyLogButton.Padding = new Thickness(11, 6, 11, 6);
        Grid.SetColumn(copyLogButton, 2);
        logHeader.Children.Add(copyLogButton);
        var refreshLogButton = MakeButton("بروزرسانی", "SecondaryButton", RefreshLogButton_Click);
        refreshLogButton.FontSize = 12.5;
        refreshLogButton.Padding = new Thickness(11, 6, 11, 6);
        refreshLogButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(refreshLogButton, 3);
        logHeader.Children.Add(refreshLogButton);
        Grid.SetRow(logHeader, 0);
        _logHost.Children.Add(logHeader);

        var logHint = Caption("رویدادهای اتصال، ورود، خطاها و هشدارهای مهم اینجا نگه داشته می شوند.");
        logHint.FontSize = 12.5;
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
        content.Children.Add(_logHost);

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
            if (_logHost.Visibility == Visibility.Visible) RefreshLogTab();
        };
        Closed += (_, _) =>
        {
            _statusTimer.Stop();
            _ipTimer.Stop();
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
                FontSize = 13,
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
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(time, 1);
        grid.Children.Add(time);
        var text = new TextBlock
        {
            Text = item.Text,
            Foreground = TextBrush,
            FontSize = 13,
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
            return new FontFamily(new Uri("pack://application:,,,/PiaConfig;component/Fonts/"), "./#Vazirmatn");
        }
        catch
        {
            return new FontFamily("Segoe UI");
        }
    }

    private static ImageSource? LoadWindowIcon()
    {
        try
        {
            return BitmapFrame.Create(new Uri("pack://application:,,,/PiaConfig;component/app.ico", UriKind.Absolute));
        }
        catch
        {
            return null;
        }
    }

    private static Path TitleGlyph(string data)
    {
        return new Path
        {
            Data = Geometry.Parse(data),
            Stroke = TextBrush,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true,
        };
    }

    private Button MakeTitleBarButton(Path glyph, string styleKey, RoutedEventHandler click, string automationName)
    {
        var button = new Button
        {
            Content = glyph,
            Style = (Style)FindResource(styleKey),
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
        _maxButton.Content = TitleGlyph(WindowState == WindowState.Maximized
            ? "M 4,2 L 13,2 L 13,11 M 2,4 L 11,4 L 11,13 L 2,13 Z"
            : "M 2,2 L 12,2 L 12,12 L 2,12 Z");
    }

    private Border MakeCard(FrameworkElement content)
    {
        return new Border
        {
            Background = PanelBrush,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(16),
            Child = content,
        };
    }

    private Button MakeButton(string text, string styleKey, RoutedEventHandler click)
    {
        var button = new Button { Content = text, Style = (Style)FindResource(styleKey) };
        button.Click += click;
        return button;
    }

    private static StackPanel LegendItem(string label, Brush color)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        panel.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
        panel.Children.Add(new TextBlock { Text = label, Foreground = MutedBrush, FontSize = 11.5 });
        return panel;
    }

    private static TextBlock SectionTitle(string text)
    {
        return new TextBlock { Text = text, FontSize = 16.5, FontWeight = FontWeights.Bold, Foreground = TextBrush };
    }

    private static TextBlock Caption(string text)
    {
        return new TextBlock { Text = text, FontSize = 12.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    }

    private static TextBlock FieldLabel(string text)
    {
        return new TextBlock { Text = text, FontSize = 12.5, Foreground = MutedBrush, Margin = new Thickness(0, 9, 0, 5) };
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
            UpdateCountryOptions();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-2002", "server list refresh failed in window: " + ex.GetType().Name);
            _listNote.Text = _allTargets.Count > 0
                ? "بروزرسانی فهرست سرورها ناموفق بود؛ فهرست قبلی حفظ شد."
                : "بروزرسانی فهرست سرورها ناموفق بود.";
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

    private void UpdateCountryOptions()
    {
        _updatingCountries = true;
        try
        {
            string selectedCode = (_countryCombo.SelectedItem as MainLogic.CountryOption)?.Code ?? "";
            var options = MainLogic.BuildCountryOptions(_allTargets);
            _countryCombo.ItemsSource = options;
            int index = options.FindIndex(o => string.Equals(o.Code, selectedCode, StringComparison.OrdinalIgnoreCase));
            _countryCombo.SelectedIndex = index >= 0 ? index : 0;
        }
        finally
        {
            _updatingCountries = false;
        }
    }

    private void UpdateLastUpdatedText()
    {
        var text = "آخرین بروزرسانی فهرست: " + MainLogic.Ltr(MainLogic.FormatLastUpdated(_listFetchedAtUtc));
        if (_listFromCache) text += " (نسخه ذخیره شده)";
        _lastUpdatedText.Text = text;
    }

    private void ApplyFilter()
    {
        if (_rowsPanel is null) return;
        var settings = SettingsStore.Load();
        bool favOnly = _favOnlyCheck.IsChecked == true;
        string country = (_countryCombo.SelectedItem as MainLogic.CountryOption)?.Code ?? "";
        var now = DateTimeOffset.UtcNow;
        var filtered = MainLogic.FilterServerTargets(_allTargets, _searchBox.Text, favOnly, settings.Favorites, country);
        var mode = _sortCombo.SelectedIndex switch
        {
            1 => ServerSortMode.Latency,
            2 => ServerSortMode.Speed,
            3 => ServerSortMode.Region,
            4 => ServerSortMode.Country,
            _ => ServerSortMode.Default,
        };
        var ordered = ServerHealthLogic.SortForDisplay(filtered, _healthStore.Records, now, ServerHealthLogic.FailureCooldown, mode);
        _rowsPanel.Children.Clear();
        _rowBorders.Clear();
        foreach (var target in ordered)
        {
            _healthStore.Records.TryGetValue(target.Key, out var record);
            _rowsPanel.Children.Add(BuildRow(target, MainLogic.IsFavorite(settings, target.RegionId), record, now));
        }
        _footerText.Text = "نمایش " + MainLogic.Ltr(ordered.Count.ToString(CultureInfo.InvariantCulture)) + " سرور از " +
                           MainLogic.Ltr(_allTargets.Count.ToString(CultureInfo.InvariantCulture)) + " | علاقه مندی ها: " +
                           MainLogic.Ltr(settings.Favorites.Count.ToString(CultureInfo.InvariantCulture));
        UpdateSpeedUi();
    }

    private FrameworkElement BuildRow(ServerTarget target, bool favorite, ServerHealthRecord? record, DateTimeOffset now)
    {
        var grid = BuildGridRow();
        grid.Margin = new Thickness(4, 0, 4, 0);

        var star = new Button
        {
            Content = favorite ? "★" : "☆",
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            FontSize = 15,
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

        AddCell(grid, 1, MainLogic.Ltr(MainLogic.RegionDisplayName(target)), bold: true);
        AddCell(grid, 2, MainLogic.Ltr(target.Server.Ip), muted: true);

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
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 6, 0),
            ToolTip = record != null && !string.IsNullOrEmpty(record.Error) ? record.Error : null,
        };
        Grid.SetColumn(statusCell, 3);
        grid.Children.Add(statusCell);

        if (status == HealthStatus.Healthy && record != null && record.LatencyMs > 0)
        {
            var latencyCell = new TextBlock
            {
                Text = MainLogic.Ltr(record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms"),
                Foreground = LatencyBrush(record.LatencyMs),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                ToolTip = record.LatencyMs.ToString(CultureInfo.InvariantCulture) + " میلی ثانیه",
            };
            Grid.SetColumn(latencyCell, 4);
            grid.Children.Add(latencyCell);
        }
        else
        {
            AddCell(grid, 4, "—", muted: true);
        }

        if (record != null && record.DownloadMbps > 0)
        {
            var speedCell = new TextBlock
            {
                Text = MainLogic.Ltr(record.DownloadMbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps"),
                Foreground = TextBrush,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 6, 0),
            };
            Grid.SetColumn(speedCell, 5);
            grid.Children.Add(speedCell);
        }
        else
        {
            AddCell(grid, 5, "—", muted: true);
        }

        string lastTest = record != null && record.TestedAtUtc > DateTimeOffset.MinValue
            ? MainLogic.Ltr(record.TestedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
            : "—";
        AddCell(grid, 6, lastTest, muted: true);

        bool selected = IsSelected(target);
        var rowBorder = new Border
        {
            Background = selected ? SelectionBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(3),
            Child = grid,
            Cursor = Cursors.Hand,
            Padding = new Thickness(2, 0, 2, 0),
            MinHeight = 38,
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

    private static Grid BuildGridRow()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
        return grid;
    }

    private static void AddCell(Grid grid, int column, string text, bool bold = false, bool muted = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = muted ? MutedBrush : TextBrush,
            FontSize = 13,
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
        var answer = MessageBox.Show(
            "همه " + MainLogic.Ltr(targets.Count.ToString(CultureInfo.InvariantCulture)) + " سرور تست می شوند و ممکن است چند دقیقه طول بکشد. ادامه می دهید؟",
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
            if (status.Connected)
            {
                _statusText.Text = "متصل";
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
            _exitIpValue.Text = string.IsNullOrEmpty(status.ExitIp) ? "—" : MainLogic.Ltr(status.ExitIp);
        }
        catch
        {
            _statusText.Text = "نامشخص";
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
                ? "برای اتصال، یک سرور را از فهرست انتخاب کنید یا روی سرور دوبار کلیک کنید."
                : "ابتدا وارد شوید، سپس یک سرور را از فهرست انتخاب کنید.";
        }
        else if (!loggedIn)
        {
            _selectionHintText.Text = "برای اتصال، ابتدا با نام کاربری و رمز یا با نشست کلاینت PIA وارد شوید.";
        }
        else if (status.Connected)
        {
            _selectionHintText.Text = "متصل به منطقه " + MainLogic.Ltr(status.Region) + " از سرور " + MainLogic.Ltr(status.ServerIp);
        }
        else
        {
            _selectionHintText.Text = "سرور انتخاب شده: " + MainLogic.Ltr(MainLogic.RegionDisplayName(_selectedTarget)) + " — " + MainLogic.Ltr(_selectedTarget.Server.Ip);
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
        UpdateConnectionButtons();
        _selectionHintText.Text = "در حال اتصال به " + MainLogic.Ltr(MainLogic.RegionDisplayName(target)) + " از سرور " + MainLogic.Ltr(target.Server.Ip) + "…";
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
                    var msg = UserMessages.PersianError(TrayLogic.BestError(output, errors, ""));
                    MessageBox.Show(
                        msg + "\n\nجزییات در بخش رویدادها ثبت شد.",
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
            MessageBox.Show(UserMessages.PersianError("PC-3010"), "خطا", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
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
                    var msg = UserMessages.PersianError(TrayLogic.LastErrorOrDefault(errors, ""));
                    MessageBox.Show(msg, "قطع اتصال ناقص بود", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
                        MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-8021", "main window disconnect failed: " + ex.GetType().Name + ": " + ex.Message);
            MessageBox.Show("قطع اتصال کامل انجام نشد.", "خطا", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK,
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
                readiness = "سرور انتخاب شده با سرور متصل یکی نیست؛ متصل: " + MainLogic.Ltr(status.Region) + " از " + MainLogic.Ltr(status.ServerIp);
        }
        else
        {
            readiness = "آماده برای تست سرعت " + MainLogic.Ltr(MainLogic.RegionDisplayName(_selectedTarget)) + " از سرور " + MainLogic.Ltr(_selectedTarget.Server.Ip);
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
        _speedStatusText.Text = "در حال تست سرعت " + MainLogic.Ltr(MainLogic.RegionDisplayName(target)) + " از سرور " + MainLogic.Ltr(target.Server.Ip) + "…";
        var progress = new Progress<SpeedTestProgress>(p =>
        {
            if (p.Phase == "download" && p.TotalBytes > 0)
            {
                _speedProgress.Maximum = p.TotalBytes;
                _speedProgress.Value = Math.Min(p.BytesRead, p.TotalBytes);
                _speedStatusText.Text = "در حال دانلود: " + MainLogic.Ltr(FormatMb(p.BytesRead) + " / " + FormatMb(p.TotalBytes) + " مگابایت") +
                                        " — " + MainLogic.Ltr(p.Mbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps");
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
        catch (Exception)
        {
            result = new SpeedTestResult { Ok = false, Error = "خطای نامشخص" };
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
            _lastSpeedResult = "تست سرعت ناموفق بود.";
        }
        else
        {
            _lastSpeedResult = "نتیجه: دانلود " + MainLogic.Ltr(result.DownloadMbps.ToString("0.00", CultureInfo.InvariantCulture) + " Mbps") +
                               " — تاخیر " + MainLogic.Ltr(result.LatencyMs.ToString(CultureInfo.InvariantCulture) + " ms") +
                               " — " + MainLogic.Ltr(FormatMb(result.BytesTransferred) + " مگابایت در " +
                               (result.ElapsedMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " ثانیه");
            var existing = _healthStore.Records.TryGetValue(target.Key, out var rec) ? rec : null;
            var updated = existing ?? new ServerHealthRecord { ServerKey = target.Key, TestedAtUtc = DateTimeOffset.MinValue };
            updated.ServerKey = target.Key;
            updated.DownloadMbps = result.DownloadMbps;
            updated.SpeedTestedAtUtc = DateTimeOffset.UtcNow;
            _healthStore.Records[target.Key] = updated;
            _healthStore.Save();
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
