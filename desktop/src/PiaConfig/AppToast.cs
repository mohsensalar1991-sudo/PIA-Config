using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace PiaConfig;

public enum ToastTone { Success, Error, Warning }

/// <summary>Non-activating themed notification with a colored status light.</summary>
public static class AppToast
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool MessageBeep(uint type);

    public static bool ShouldShowToast(UiSettings? settings)
    {
        return settings is null || settings.NotificationsEnabled;
    }

    public static void Show(string title, string message, ToastTone tone, int durationMs = 4000)
    {
        try
        {
            var app = Application.Current;
            if (app is null) return;
            if (!app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.BeginInvoke(new Action(() => Show(title, message, tone, durationMs)));
                return;
            }
            var settings = SettingsStore.Load();
            if (!ShouldShowToast(settings)) return;
            if (settings.NotificationSound)
            {
                try
                {
                    MessageBeep(tone switch
                    {
                        ToastTone.Success => 0x40,
                        ToastTone.Error => 0x10,
                        _ => 0x30,
                    });
                }
                catch
                {
                }
            }
            var toast = new ToastWindow(title, message, tone, durationMs);
            toast.Show();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8031", "toast notification failed: " + ex.GetType().Name);
        }
    }

    private sealed class ToastWindow : Window
    {
        private readonly DispatcherTimer _timer;

        public ToastWindow(string title, string message, ToastTone tone, int durationMs)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            SizeToContent = SizeToContent.Height;
            Width = 352;
            FlowDirection = FlowDirection.RightToLeft;
            var settings = SettingsStore.Load();
            var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
            var windowBrush = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
            var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
            var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
            var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
            var toneBrush = ResourceBrush(theme, tone switch
            {
                ToastTone.Success => "UiSuccessBrush",
                ToastTone.Error => "UiErrorBrush",
                _ => "UiWarningBrush",
            }, Brushes.Orange);
            var toneColor = toneBrush is SolidColorBrush solid ? solid.Color : Colors.Orange;
            var toneSoft = new SolidColorBrush(Color.FromArgb(41, toneColor.R, toneColor.G, toneColor.B));
            toneSoft.Freeze();
            FontFamily = theme["UiFontFamily"] as FontFamily ?? UiTheme.LoadAppFont();
            FontSize = 12.5;
            Resources.MergedDictionaries.Add(theme);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            var symbol = tone switch
            {
                ToastTone.Success => "✓",
                ToastTone.Error => "!",
                _ => "!",
            };
            var iconBadge = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = toneSoft,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 8, 0),
                Child = new TextBlock
                {
                    Text = symbol,
                    Foreground = toneBrush,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var titleText = new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.Bold,
                Foreground = textBrush,
                FontSize = 12.5,
            };
            var bodyText = new TextBlock
            {
                Text = message,
                Foreground = mutedBrush,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            };
            var textStack = new StackPanel();
            textStack.Children.Add(titleText);
            textStack.Children.Add(bodyText);
            var closeButton = new Button
            {
                Content = "×",
                Style = (Style)FindResource("UiButtonGhost"),
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                FontSize = 14,
                Foreground = mutedBrush,
                VerticalAlignment = VerticalAlignment.Top,
                Focusable = false,
            };
            closeButton.Click += (_, _) => Close();

            var contentGrid = new Grid { Margin = new Thickness(10, 8, 10, 8) };
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(iconBadge, 0);
            contentGrid.Children.Add(iconBadge);
            Grid.SetColumn(textStack, 1);
            contentGrid.Children.Add(textStack);
            Grid.SetColumn(closeButton, 2);
            contentGrid.Children.Add(closeButton);

            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var accentBar = new Border
            {
                Background = toneBrush,
                CornerRadius = new CornerRadius(0, 10, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            Grid.SetColumn(accentBar, 0);
            inner.Children.Add(accentBar);
            Grid.SetColumn(contentGrid, 1);
            inner.Children.Add(contentGrid);

            var card = new Border
            {
                Background = windowBrush,
                BorderBrush = lineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(6),
                ClipToBounds = true,
                Child = inner,
                Cursor = Cursors.Hand,
                RenderTransform = new TranslateTransform(0, 0),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 32,
                    ShadowDepth = 8,
                    Direction = 270,
                    Opacity = 0.4,
                    Color = Colors.Black,
                },
            };
            card.MouseLeftButtonDown += (_, _) => Close();
            Content = card;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs)) };
            _timer.Tick += (_, _) =>
            {
                _timer.Stop();
                Close();
            };
            Loaded += (_, _) =>
            {
                var area = SystemParameters.WorkArea;
                Left = Math.Max(area.Left + 8, area.Right - ActualWidth - 8);
                Top = Math.Max(area.Top + 8, area.Bottom - ActualHeight - 8);
                var duration = TimeSpan.FromMilliseconds(180);
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                if (card.RenderTransform is TranslateTransform translate)
                {
                    translate.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(8, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                }
                card.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _timer.Start();
            };
            Closed += (_, _) => _timer.Stop();
        }
    }

    private static Brush ResourceBrush(ResourceDictionary dictionary, string key, Brush fallback)
    {
        if (dictionary.Contains(key) && dictionary[key] is Brush direct) return direct;
        foreach (var merged in dictionary.MergedDictionaries)
        {
            var value = ResourceBrush(merged, key, null!);
            if (value is not null) return value;
        }
        return fallback;
    }
}
