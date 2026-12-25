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
            FontFamily = UiTheme.LoadAppFont();
            FontSize = UiTheme.BaseFontSize;
            Resources.MergedDictionaries.Add(UiTheme.LoadResources());

            var lightBrush = tone switch
            {
                ToastTone.Success => UiTheme.SuccessBrush,
                ToastTone.Error => UiTheme.ErrorBrush,
                _ => UiTheme.AccentBrush,
            };
            var light = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = lightBrush,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 10, 0),
            };
            var titleText = new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.TextBrush,
                FontSize = 14.5,
            };
            var bodyText = new TextBlock
            {
                Text = message,
                Foreground = UiTheme.TextBrush,
                FontSize = 13.5,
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
                Background = UiTheme.PanelBrush,
                BorderBrush = UiTheme.LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14),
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
}
