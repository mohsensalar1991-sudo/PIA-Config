using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Dark themed message dialog that matches the rest of the app (replaces the system MessageBox).</summary>
public static class AppDialog
{
    private enum Tone { Info, Warning, Error, Question }

    private sealed record ButtonSpec(string Text, string StyleKey, int Result, bool IsDefault);

    public static void Info(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Info, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0);
    }

    public static void Warning(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Warning, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0);
    }

    public static void Error(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Error, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0);
    }

    public static bool Confirm(Window? owner, string title, string message, bool defaultYes = true, string? yesText = null, string? noText = null, bool danger = false)
    {
        var specs = defaultYes
            ? new[]
            {
                new ButtonSpec(yesText ?? "بله", danger ? "DangerButton" : "PrimaryButton", 0, true),
                new ButtonSpec(noText ?? "خیر", "SecondaryButton", 1, false),
            }
            : new[]
            {
                new ButtonSpec(yesText ?? "بله", danger ? "DangerButton" : "SecondaryButton", 0, false),
                new ButtonSpec(noText ?? "خیر", "PrimaryButton", 1, true),
            };
        return Show(owner, title, message, Tone.Question, specs, 1) == 0;
    }

    /// <summary>Returns true for the primary (yes) button, false for the second button, null for cancel/close.</summary>
    public static bool? ConfirmThree(Window? owner, string title, string message, string yesText, string noText, string cancelText, bool defaultYes = true)
    {
        var specs = new[]
        {
            new ButtonSpec(yesText, "PrimaryButton", 0, defaultYes),
            new ButtonSpec(noText, "SecondaryButton", 1, false),
            new ButtonSpec(cancelText, "SecondaryButton", 2, false),
        };
        int result = Show(owner, title, message, Tone.Question, specs, 2);
        return result == 0 ? true : (result == 1 ? false : (bool?)null);
    }

    private static int Show(Window? owner, string title, string message, Tone tone, IReadOnlyList<ButtonSpec> buttons, int cancelResult)
    {
        int chosen = cancelResult;
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = owner is not null && owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height,
            Width = 540,
            Background = UiTheme.AppBgBrush,
            Foreground = UiTheme.TextBrush,
            FontFamily = UiTheme.LoadAppFont(),
            FontSize = UiTheme.BaseFontSize,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(UiTheme.LoadResources());
        var icon = UiTheme.LoadWindowIcon();
        if (icon is not null) window.Icon = icon;
        if (owner is not null && owner.IsLoaded)
        {
            window.Owner = owner;
        }
        else
        {
            window.Topmost = true;
        }

        var outer = new Border
        {
            Background = UiTheme.AppBgBrush,
            BorderBrush = UiTheme.LineBrush,
            BorderThickness = new Thickness(1),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // header (draggable) with close button on the right
        var headerBorder = new Border
        {
            Background = UiTheme.PanelBrush,
            BorderBrush = UiTheme.LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Height = 46,
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var closeButton = new Button
        {
            Content = UiTheme.TitleGlyph("M 2,2 L 12,12 M 12,2 L 2,12"),
            Style = (Style)window.FindResource("TitleBarButton"),
            Width = 42,
            Height = 34,
            VerticalAlignment = VerticalAlignment.Top,
            Focusable = false,
        };
        closeButton.Click += (_, _) =>
        {
            chosen = cancelResult;
            window.Close();
        };
        Grid.SetColumn(closeButton, 0);
        headerGrid.Children.Add(closeButton);

        var toneColor = tone switch
        {
            Tone.Error => UiTheme.ErrorBrush,
            Tone.Warning => UiTheme.AccentBrush,
            Tone.Question => UiTheme.AccentBrush,
            _ => UiTheme.SuccessBrush,
        };
        var dot = new Ellipse { Width = 10, Height = 10, Fill = toneColor, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0) };
        Grid.SetColumn(dot, 1);
        headerGrid.Children.Add(dot);

        var titleText = new TextBlock
        {
            Text = title,
            FontSize = 15.5,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(titleText, 2);
        headerGrid.Children.Add(titleText);
        headerBorder.Child = headerGrid;
        headerBorder.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { window.DragMove(); } catch { }
            }
        };
        Grid.SetRow(headerBorder, 0);
        root.Children.Add(headerBorder);

        // message
        var messageText = new TextBlock
        {
            Text = message,
            Foreground = UiTheme.TextBrush,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = 24,
        };
        var messageScroll = new ScrollViewer
        {
            Content = messageText,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 380,
        };
        var bodyBorder = new Border { Padding = new Thickness(20, 18, 20, 16), Child = messageScroll };
        Grid.SetRow(bodyBorder, 1);
        root.Children.Add(bodyBorder);

        // buttons in a grid so spacing is deterministic in RTL; a trailing star column pins the row to the right
        var buttonRow = new Grid { Margin = new Thickness(20, 0, 20, 18) };
        for (int i = 0; i < buttons.Count; i++)
        {
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (i < buttons.Count - 1)
            {
                buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            }
            var spec = buttons[i];
            var button = new Button
            {
                Content = spec.Text,
                Style = (Style)window.FindResource(spec.StyleKey),
                MinWidth = 96,
                IsDefault = spec.IsDefault,
                IsCancel = !spec.IsDefault && string.Equals(spec.Text, "انصراف", StringComparison.Ordinal),
            };
            var captured = spec;
            button.Click += (_, _) =>
            {
                chosen = captured.Result;
                window.Close();
            };
            Grid.SetColumn(button, i * 2);
            buttonRow.Children.Add(button);
        }
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(buttonRow, 2);
        root.Children.Add(buttonRow);

        outer.Child = root;
        window.Content = outer;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                chosen = cancelResult;
                window.Close();
                e.Handled = true;
            }
        };
        window.ShowDialog();
        return chosen;
    }
}
