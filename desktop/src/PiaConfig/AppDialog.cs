using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Themed message dialog for every window; uses the new design palette for the new XAML window.</summary>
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
        bool newTheme = owner is MiniHomeWindow;
        ResourceDictionary? newResources = null;
        Brush appBg, panelBg, lineBrush, textBrush, accentBrush, successBrush, errorBrush, accentSoftBrush, errorSoftBrush, cardBrush;
        FontFamily font;
        double fontSize;
        if (newTheme)
        {
            var settings = SettingsStore.Load();
            newResources = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
            appBg = ResourceBrush(newResources, "UiBgBrush", Brushes.Black);
            panelBg = ResourceBrush(newResources, "UiWindowAltBrush", Brushes.Black);
            lineBrush = ResourceBrush(newResources, "UiLineBrush", Brushes.Gray);
            textBrush = ResourceBrush(newResources, "UiTextBrush", Brushes.White);
            accentBrush = ResourceBrush(newResources, "UiAccentBrush", Brushes.Orange);
            successBrush = ResourceBrush(newResources, "UiSuccessBrush", Brushes.Green);
            errorBrush = ResourceBrush(newResources, "UiErrorBrush", Brushes.Red);
            accentSoftBrush = ResourceBrush(newResources, "UiAccentSoftBrush", Brushes.Transparent);
            errorSoftBrush = ResourceBrush(newResources, "UiErrorSoftBrush", Brushes.Transparent);
            cardBrush = ResourceBrush(newResources, "UiCardBrush", Brushes.Transparent);
            font = newResources["UiFontFamily"] as FontFamily ?? UiTheme.LoadAppFont();
            fontSize = 12.5;
        }
        else
        {
            appBg = UiTheme.AppBgBrush;
            panelBg = UiTheme.PanelBrush;
            lineBrush = UiTheme.LineBrush;
            textBrush = UiTheme.TextBrush;
            accentBrush = UiTheme.AccentBrush;
            successBrush = UiTheme.SuccessBrush;
            errorBrush = UiTheme.ErrorBrush;
            accentSoftBrush = Brushes.Transparent;
            errorSoftBrush = Brushes.Transparent;
            cardBrush = Brushes.Transparent;
            font = UiTheme.LoadAppFont();
            fontSize = UiTheme.BaseFontSize;
        }

        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = owner is not null && owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height,
            Width = newTheme ? 480 : 540,
            Background = appBg,
            Foreground = textBrush,
            FontFamily = font,
            FontSize = fontSize,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(newResources ?? UiTheme.LoadResources());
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
            Background = appBg,
            BorderBrush = lineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = newTheme ? new CornerRadius(12) : new CornerRadius(0),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerBorder = new Border
        {
            Background = panelBg,
            BorderBrush = lineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Height = newTheme ? 44 : 46,
            CornerRadius = newTheme ? new CornerRadius(12, 12, 0, 0) : new CornerRadius(0),
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Button closeButton;
        if (newTheme)
        {
            closeButton = new Button
            {
                Content = "×",
                Style = (Style)window.FindResource("UiButtonGhost"),
                Width = 32,
                Height = 30,
                Padding = new Thickness(0),
                FontSize = 17,
                Foreground = textBrush,
                VerticalAlignment = VerticalAlignment.Top,
                Focusable = false,
            };
        }
        else
        {
            closeButton = new Button
            {
                Content = UiTheme.TitleGlyph("M 2,2 L 12,12 M 12,2 L 2,12"),
                Style = (Style)window.FindResource("TitleBarButton"),
                Width = 42,
                Height = 34,
                VerticalAlignment = VerticalAlignment.Top,
                Focusable = false,
            };
        }
        closeButton.Click += (_, _) =>
        {
            chosen = cancelResult;
            window.Close();
        };
        Grid.SetColumn(closeButton, 0);
        headerGrid.Children.Add(closeButton);

        var toneColor = tone switch
        {
            Tone.Error => errorBrush,
            Tone.Warning => accentBrush,
            Tone.Question => accentBrush,
            _ => successBrush,
        };
        if (newTheme)
        {
            string symbol = tone switch
            {
                Tone.Error => "!",
                Tone.Warning => "!",
                Tone.Question => "?",
                _ => "i",
            };
            var iconBadge = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                BorderBrush = toneColor,
                BorderThickness = new Thickness(1),
                Background = tone == Tone.Error ? errorSoftBrush : (tone == Tone.Info ? cardBrush : accentSoftBrush),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock
                {
                    Text = symbol,
                    Foreground = toneColor,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Grid.SetColumn(iconBadge, 1);
            headerGrid.Children.Add(iconBadge);
        }
        else
        {
            var dot = new Ellipse { Width = 10, Height = 10, Fill = toneColor, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0) };
            Grid.SetColumn(dot, 1);
            headerGrid.Children.Add(dot);
        }

        var titleText = new TextBlock
        {
            Text = title,
            FontSize = newTheme ? 13.5 : 15.5,
            FontWeight = FontWeights.Bold,
            Foreground = textBrush,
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

        var messageText = new TextBlock
        {
            Text = message,
            Foreground = textBrush,
            FontSize = newTheme ? 12.5 : 14,
            TextWrapping = TextWrapping.Wrap,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = newTheme ? 22 : 24,
        };
        var messageScroll = new ScrollViewer
        {
            Content = messageText,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 380,
        };
        var bodyBorder = new Border
        {
            Padding = newTheme ? new Thickness(16, 14, 16, 12) : new Thickness(20, 18, 20, 16),
            Child = messageScroll,
        };
        Grid.SetRow(bodyBorder, 1);
        root.Children.Add(bodyBorder);

        var buttonRow = new Grid { Margin = newTheme ? new Thickness(16, 0, 16, 14) : new Thickness(20, 0, 20, 18) };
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
                Style = (Style)window.FindResource(ResolveStyleKey(spec.StyleKey, newTheme)),
                MinWidth = newTheme ? 84 : 96,
                Height = newTheme ? 30 : double.NaN,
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

    private static string ResolveStyleKey(string key, bool newTheme)
    {
        if (!newTheme) return key;
        return key switch
        {
            "PrimaryButton" => "UiButtonPrimary",
            "SecondaryButton" => "UiButtonSecondary",
            "DangerButton" => "UiButtonDanger",
            _ => key,
        };
    }

    private static Brush ResourceBrush(ResourceDictionary dictionary, string key, Brush fallback)
    {
        return FindResourceValue(dictionary, key) as Brush ?? fallback;
    }

    private static object? FindResourceValue(ResourceDictionary dictionary, string key)
    {
        if (dictionary.Contains(key)) return dictionary[key];
        foreach (var merged in dictionary.MergedDictionaries)
        {
            var value = FindResourceValue(merged, key);
            if (value is not null) return value;
        }
        return null;
    }
}
