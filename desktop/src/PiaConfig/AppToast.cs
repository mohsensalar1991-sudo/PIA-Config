using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PiaConfig;

public enum ToastTone { Success, Error, Warning, Info }

/// <summary>Non-activating themed notification matching the design v6 toast card.</summary>
public static class AppToast
{
    public const double ToastWidth = 340;
    public const double AccentWidth = 4;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool MessageBeep(uint type);

    public static bool ShouldShowToast(UiSettings? settings)
    {
        return settings is null || settings.NotificationsEnabled;
    }

    internal static string ToneBrushKey(ToastTone tone)
    {
        return tone switch
        {
            ToastTone.Success => "UiSuccessBrush",
            ToastTone.Error => "UiErrorBrush",
            ToastTone.Warning => "UiWarningBrush",
            _ => "UiAccentBrush",
        };
    }

    internal static string ToneIconData(ToastTone tone)
    {
        return tone switch
        {
            ToastTone.Success => "M 2 7 L 5.5 10.5 L 12 3",
            ToastTone.Error or ToastTone.Warning => "M 7 2 L 12.5 12 H 1.5 Z M 7 5.2 V 8.5 M 7 10.2 V 10.4",
            _ => "M 7 2.6 A 4.4 4.4 0 1 0 7 11.4 A 4.4 4.4 0 1 0 7 2.6 M 7 6.3 V 8.6 M 7 9.6 V 9.8",
        };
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
            MessageCenter.Add(title, message, tone);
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
                        ToastTone.Warning => 0x30,
                        _ => 0x40,
                    });
                }
                catch
                {
                }
            }
            var toast = CreateToastWindow(title, message, tone, durationMs);
            toast.Show();
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-8031", "toast notification failed: " + ex.GetType().Name);
        }
    }

    internal static Window CreateToastWindow(string title, string message, ToastTone tone, int durationMs = 4000)
    {
        return new ToastWindow(title, message, tone, durationMs);
    }

    private sealed class ToastWindow : Window
    {
        private readonly DispatcherTimer _timer;
        private readonly Border _card;
        private bool _closing;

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
            Width = ToastWidth;
            FlowDirection = FlowDirection.RightToLeft;
            var settings = SettingsStore.Load();
            var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
            var windowBrush = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
            var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
            var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
            var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
            var toneBrush = ResourceBrush(theme, ToneBrushKey(tone), Brushes.SteelBlue);
            var toneColor = toneBrush is SolidColorBrush solid ? solid.Color : Colors.SteelBlue;
            var toneSoft = new SolidColorBrush(Color.FromArgb(41, toneColor.R, toneColor.G, toneColor.B));
            toneSoft.Freeze();
            FontFamily = theme["UiFontFamily"] as FontFamily ?? UiTheme.LoadAppFont();
            FontSize = 12.5;
            Resources.MergedDictionaries.Add(theme);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            var iconPath = new IconPath
            {
                Width = 14,
                Height = 14,
                Data = Geometry.Parse(ToneIconData(tone)),
                Stroke = toneBrush,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var iconBadge = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = toneSoft,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 8, 0),
                Child = iconPath,
            };
            var titleText = new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.Bold,
                Foreground = textBrush,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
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
            closeButton.Click += (_, _) => BeginFadeOut();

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
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(AccentWidth) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var accentBar = AccentBar.Create(toneBrush, 9);
            Grid.SetColumn(accentBar, 0);
            inner.Children.Add(accentBar);
            Grid.SetColumn(contentGrid, 1);
            inner.Children.Add(contentGrid);

            _card = new Border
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
                    Opacity = 0.38,
                    Color = Colors.Black,
                },
            };
            _card.MouseLeftButtonDown += (_, _) => BeginFadeOut();
            Content = _card;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs)) };
            _timer.Tick += (_, _) =>
            {
                _timer.Stop();
                BeginFadeOut();
            };
            Loaded += (_, _) =>
            {
                var area = SystemParameters.WorkArea;
                Left = Math.Max(area.Left + 8, area.Right - ActualWidth - 8);
                Top = Math.Max(area.Top + 8, area.Bottom - ActualHeight - 8);
                var duration = TimeSpan.FromMilliseconds(180);
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                if (_card.RenderTransform is TranslateTransform translate)
                {
                    translate.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(8, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                }
                _card.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _timer.Start();
            };
            Closed += (_, _) => _timer.Stop();
        }

        private void BeginFadeOut()
        {
            if (_closing) return;
            _closing = true;
            _timer.Stop();
            var duration = TimeSpan.FromMilliseconds(160);
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(0, duration) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                try { Close(); } catch { }
            };
            if (_card.RenderTransform is TranslateTransform translate)
            {
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, duration) { EasingFunction = ease });
            }
            BeginAnimation(OpacityProperty, fade);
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
