using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Shared RTL-safe accent bar clipped to the card's inner corner curvature.</summary>
internal static class AccentBar
{
    public const double Width = 4;

    public static Border Create(Brush? background, double radius)
    {
        var bar = new Border
        {
            Name = "AccentBar",
            Width = Width,
            Background = background,
            CornerRadius = new CornerRadius(0, radius, radius, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            SnapsToDevicePixels = true,
        };
        NoMirror.Apply(bar);
        return bar;
    }
}

/// <summary>
/// Design v6 status banner: card surface with a 4px tone bar on the right, a circular icon and
/// optional bold title above a muted message. Used for settings, account and events notices so
/// every notice shares the same typography and palette.
/// </summary>
public sealed class StatusBanner : Border
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(StatusBanner),
        new PropertyMetadata("", OnContentChanged));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(StatusBanner),
        new PropertyMetadata("", OnContentChanged));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(StatusTone), typeof(StatusBanner),
        new PropertyMetadata(StatusTone.Muted, OnToneChanged));

    private readonly Border _accentBar;
    private readonly TextBlock _titleText;
    private readonly TextBlock _messageText;
    private readonly Border _iconHost;
    private readonly IconPath _iconPath;

    public StatusBanner()
    {
        CornerRadius = new CornerRadius(10);
        BorderThickness = new Thickness(1);
        FlowDirection = FlowDirection.RightToLeft;
        SnapsToDevicePixels = true;
        SetResourceReference(BackgroundProperty, "UiCardBrush");
        SetResourceReference(BorderBrushProperty, "UiLineBrush");

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _accentBar = AccentBar.Create(null, 9);
        Grid.SetColumn(_accentBar, 0);
        root.Children.Add(_accentBar);

        var content = new Grid { Margin = new Thickness(10, 8, 8, 8) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _iconHost = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        _iconHost.SetResourceReference(BackgroundProperty, "UiWindowBrush");
        _iconPath = new IconPath
        {
            Width = 14,
            Height = 14,
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _iconHost.Child = _iconPath;
        Grid.SetColumn(_iconHost, 0);
        content.Children.Add(_iconHost);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _titleText = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        _titleText.SetResourceReference(TextBlock.ForegroundProperty, "UiTextBrush");
        _messageText = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        _messageText.SetResourceReference(TextBlock.ForegroundProperty, "UiMutedBrush");
        textStack.Children.Add(_titleText);
        textStack.Children.Add(_messageText);
        Grid.SetColumn(textStack, 1);
        content.Children.Add(textStack);

        Grid.SetColumn(content, 1);
        root.Children.Add(content);
        Child = root;
        ApplyTone();
        ApplyContent();
    }

    public string Title
    {
        get => (string?)GetValue(TitleProperty) ?? "";
        set => SetValue(TitleProperty, value ?? "");
    }

    public string Message
    {
        get => (string?)GetValue(MessageProperty) ?? "";
        set => SetValue(MessageProperty, value ?? "");
    }

    public StatusTone Tone
    {
        get => (StatusTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    internal Brush? AccentBrush => _accentBar.Background;
    internal IconPath IconPath => _iconPath;

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is StatusBanner banner) banner.ApplyContent();
    }

    private static void OnToneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is StatusBanner banner) banner.ApplyTone();
    }

    private void ApplyContent()
    {
        string title = (Title ?? "").Trim();
        _titleText.Text = title;
        _titleText.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _messageText.Text = Message ?? "";
        _messageText.Visibility = string.IsNullOrWhiteSpace(Message) && title.Length == 0
            ? Visibility.Collapsed
            : Visibility.Visible;
        _messageText.Margin = title.Length > 0 ? new Thickness(0, 2, 0, 0) : new Thickness(0);
    }

    internal static string ToneResourceKey(StatusTone tone)
    {
        return tone switch
        {
            StatusTone.Success => "UiSuccessBrush",
            StatusTone.Accent => "UiWarningBrush",
            StatusTone.Error => "UiErrorBrush",
            _ => "UiAccentBrush",
        };
    }

    private void ApplyTone()
    {
        string key = ToneResourceKey(Tone);
        _accentBar.SetResourceReference(BackgroundProperty, key);
        _iconPath.SetResourceReference(Shape.StrokeProperty, key);
        _iconPath.Data = Geometry.Parse(Tone switch
        {
            StatusTone.Success => "M 2 7 L 5.5 10.5 L 12 3",
            StatusTone.Accent or StatusTone.Error => "M 7 2 L 12.5 12 H 1.5 Z M 7 5.2 V 8.5 M 7 10.2 V 10.4",
            _ => "M 7 2.6 A 4.4 4.4 0 1 0 7 11.4 A 4.4 4.4 0 1 0 7 2.6 M 7 6.3 V 8.6 M 7 9.6 V 9.8",
        });
    }
}
