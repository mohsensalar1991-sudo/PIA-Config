using System.Windows;

namespace PiaConfig;

/// <summary>
/// Keeps an element's own content (geometry, flag bitmap, chart) in left-to-right coordinates
/// even when it is placed inside a right-to-left WPF layout. RTL mirrors the whole visual subtree;
/// this local FlowDirection isolates icons, flags, numbers and charts from that mirroring while
/// leaving their placement in the RTL layout to the parent.
/// </summary>
public static class NoMirror
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(NoMirror),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static void SetIsEnabled(FrameworkElement element, bool value)
    {
        element.SetValue(IsEnabledProperty, value);
    }

    public static bool GetIsEnabled(FrameworkElement element)
    {
        return (bool)element.GetValue(IsEnabledProperty);
    }

    public static void Apply(FrameworkElement element)
    {
        element.FlowDirection = FlowDirection.LeftToRight;
        element.SetValue(IsEnabledProperty, true);
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is true)
        {
            element.FlowDirection = FlowDirection.LeftToRight;
        }
    }
}
