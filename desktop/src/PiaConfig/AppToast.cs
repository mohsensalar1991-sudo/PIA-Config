using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PiaConfig;

public enum ToastTone { Success, Error, Warning }

/// <summary>Non-activating themed notification with a colored status light.</summary>
public static class AppToast
{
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
            Width = 380;
            FlowDirection = FlowDirection.RightToLeft;
            var settings = SettingsStore.Load();
            var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
            var panelBrush = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
            var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
            var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
            var toneBrush = ResourceBrush(theme, tone switch
            {
                ToastTone.Success => "UiSuccessBrush",
                ToastTone.Error => "UiErrorBrush",
                _ => "UiWarningBrush",
            }, Brushes.Orange);
            FontFamily = theme["UiFontFamily"] as FontFamily ?? UiTheme.LoadAppFont();
            FontSize = 12.5;
            Resources.MergedDictionaries.Add(theme);

            var light = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = toneBrush,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 10, 0),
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
                Foreground = textBrush,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            };
            var textStack = new StackPanel();
            textStack.Children.Add(titleText);
            textStack.Children.Add(bodyText);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(light, 0);
            grid.Children.Add(light);
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);
            var card = new Border
            {
                Background = panelBrush,
                BorderBrush = lineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12),
                Margin = new Thickness(6),
                Child = grid,
                Cursor = Cursors.Hand,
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
