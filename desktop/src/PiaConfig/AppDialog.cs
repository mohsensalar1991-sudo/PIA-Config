using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PiaConfig;

/// <summary>Themed message dialog for every window, using the design v6 palette.</summary>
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
        var settings = SettingsStore.Load();
        var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
        var windowBg = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
        var panelBg = ResourceBrush(theme, "UiWindowAltBrush", Brushes.Black);
        var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
        var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
        var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
        var accentBrush = ResourceBrush(theme, "UiAccentBrush", Brushes.Orange);
        var successBrush = ResourceBrush(theme, "UiSuccessBrush", Brushes.Green);
        var errorBrush = ResourceBrush(theme, "UiErrorBrush", Brushes.Red);
        var accentSoftBrush = ResourceBrush(theme, "UiAccentSoftBrush", Brushes.Transparent);
        var errorSoftBrush = ResourceBrush(theme, "UiErrorSoftBrush", Brushes.Transparent);
        var font = theme["UiFontFamily"] as FontFamily ?? UiTheme.LoadAppFont();

        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            WindowStartupLocation = owner is not null && owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            SizeToContent = SizeToContent.Height,
            Width = 436,
            Foreground = textBrush,
            FontFamily = font,
            FontSize = 12.5,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(theme);
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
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
            Background = windowBg,
            BorderBrush = lineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(18),
            Effect = new DropShadowEffect
            {
                BlurRadius = 50,
                ShadowDepth = 14,
                Direction = 270,
                Opacity = 0.5,
                Color = Colors.Black,
            },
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
            Height = 44,
            CornerRadius = new CornerRadius(12, 12, 0, 0),
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var closeButton = new Button
        {
            Content = "×",
            Style = (Style)window.FindResource("UiButtonGhost"),
            Width = 32,
            Height = 30,
            Padding = new Thickness(0),
            FontSize = 17,
            Foreground = mutedBrush,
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
            Tone.Error => errorBrush,
            Tone.Warning => accentBrush,
            Tone.Question => accentBrush,
            _ => accentBrush,
        };
        var toneSoft = tone switch
        {
            Tone.Error => errorSoftBrush,
            _ => accentSoftBrush,
        };
        if (tone == Tone.Info) toneColor = successBrush;
        string symbol = tone switch
        {
            Tone.Error => "!",
            Tone.Warning => "!",
            Tone.Question => "?",
            _ => "i",
        };
        var iconBadge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = toneSoft,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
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

        var titleText = new TextBlock
        {
            Text = title,
            FontSize = 15,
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
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = 23,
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
            Padding = new Thickness(16, 14, 16, 12),
            Child = messageScroll,
        };
        Grid.SetRow(bodyBorder, 1);
        root.Children.Add(bodyBorder);

        var buttonRow = new Grid { Margin = new Thickness(16, 0, 16, 14) };
        for (int i = 0; i < buttons.Count; i++)
        {
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (i < buttons.Count - 1)
            {
                buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            }
            var spec = buttons[i];
            var button = new Button
            {
                Content = spec.Text,
                Style = (Style)window.FindResource(ResolveStyleKey(spec.StyleKey)),
                MinWidth = 84,
                Height = 30,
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

    private static string ResolveStyleKey(string key)
    {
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
