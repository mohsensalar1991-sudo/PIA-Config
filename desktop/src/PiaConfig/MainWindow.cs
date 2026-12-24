using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PiaConfig;

/// <summary>Minimal main-window shell for Phase 2 milestone 1; the full window comes next.</summary>
public sealed class MainWindow : Window
{
    private readonly TextBlock _statusText;
    private readonly DispatcherTimer _timer;

    public MainWindow()
    {
        Title = "PIA Config";
        Width = 480;
        Height = 250;
        MinWidth = 380;
        MinHeight = 200;
        FlowDirection = FlowDirection.RightToLeft;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var stack = new StackPanel { Margin = new Thickness(18) };
        stack.Children.Add(new TextBlock
        {
            Text = "PIA Config",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 10),
        });
        _statusText = new TextBlock
        {
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        stack.Children.Add(_statusText);
        stack.Children.Add(new TextBlock
        {
            Text = "پنجرهٔ کامل (ورود، وضعیت و IP، فهرست کشورها، جستجو، فیلتر و علاقه‌مندی‌ها) در گام بعدی ساخته می‌شود.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.DimGray,
        });
        var close = new Button
        {
            Content = "بستن",
            Width = 90,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 18, 0, 0),
        };
        close.Click += (_, _) => Close();
        stack.Children.Add(close);
        Content = stack;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => UpdateStatus();
        Loaded += (_, _) => { UpdateStatus(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void UpdateStatus()
    {
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            var text = "وضعیت: " + TrayLogic.StatusText(status, false);
            if (status.Connected && !string.IsNullOrEmpty(status.ServerIp))
            {
                text += " — سرور " + status.ServerIp;
            }
            _statusText.Text = text;
        }
        catch (Exception ex)
        {
            _statusText.Text = "وضعیت: نامشخص (" + ex.GetType().Name + ")";
        }
    }
}
