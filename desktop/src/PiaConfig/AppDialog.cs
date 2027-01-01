using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Themed message dialog for every window, using the design v6 palette.</summary>
public static class AppDialog
{
    private enum Tone { Info, Warning, Error, Question }

    private sealed record ButtonSpec(string Text, string StyleKey, int Result, bool IsDefault);

    public static void Info(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Info, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0, null, out _);
    }

    public static void Warning(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Warning, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0, null, out _);
    }

    public static void Error(Window? owner, string title, string message)
    {
        Show(owner, title, message, Tone.Error, new[] { new ButtonSpec("باشه", "PrimaryButton", 0, true) }, 0, null, out _);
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
        return Show(owner, title, message, Tone.Question, specs, 1, null, out _) == 0;
    }

    /// <summary>Returns true for the primary (yes) button, false for the second button, null for cancel/close.</summary>
    public static bool? ConfirmThree(Window? owner, string title, string message, string yesText, string noText, string cancelText, bool defaultYes = true)
    {
        return ConfirmThree(owner, title, message, yesText, noText, cancelText, defaultYes, null, out _);
    }

    /// <summary>Three-button question with an optional "always do this" checkbox.</summary>
    public static bool? ConfirmThree(
        Window? owner, string title, string message, string yesText, string noText, string cancelText,
        bool defaultYes, string? rememberText, out bool rememberChecked)
    {
        var specs = new[]
        {
            new ButtonSpec(yesText, "PrimaryButton", 0, defaultYes),
            new ButtonSpec(noText, "SecondaryButton", 1, false),
            new ButtonSpec(cancelText, "SecondaryButton", 2, false),
        };
        int result = Show(owner, title, message, Tone.Question, specs, 2, rememberText, out rememberChecked);
        return result == 0 ? true : (result == 1 ? false : (bool?)null);
    }

    /// <summary>Snooze duration picker: returns 5, 30 or 120 minutes, or null when cancelled.</summary>
    public static int? PickSnoozeMinutes(Window? owner)
    {
        var specs = new[]
        {
            new ButtonSpec(MainLogic.Ltr("5") + " دقیقه", "PrimaryButton", 5, true),
            new ButtonSpec(MainLogic.Ltr("30") + " دقیقه", "SecondaryButton", 30, false),
            new ButtonSpec(MainLogic.Ltr("120") + " دقیقه", "SecondaryButton", 120, false),
            new ButtonSpec("انصراف", "SecondaryButton", -1, false),
        };
        int result = Show(owner, "توقف موقت",
            "اتصال امن قطع می شود و بعد از مدت انتخاب شده به همین سرور خودکار وصل می شود.",
            Tone.Question, specs, -1, null, out _);
        return result > 0 ? result : null;
    }

    /// <summary>B7 comparison dialog: tested servers side by side with connect-best or default-test actions.</summary>
    public static ServerComparisonAction ShowServerComparison(Window? owner, IReadOnlyList<ServerComparisonRow>? rows)
    {
        var safeRows = rows?.Where(r => r is not null).ToList() ?? new List<ServerComparisonRow>();
        var result = ServerComparisonAction.None;
        var settings = SettingsStore.Load();
        var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
        var windowBg = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
        var panelBg = ResourceBrush(theme, "UiWindowAltBrush", Brushes.Black);
        var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
        var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
        var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
        var successBrush = ResourceBrush(theme, "UiSuccessBrush", Brushes.Green);
        var errorBrush = ResourceBrush(theme, "UiErrorBrush", Brushes.Red);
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
            Width = 500,
            Foreground = textBrush,
            FontFamily = font,
            FontSize = 12.5,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(theme);
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
        var icon = UiTheme.LoadWindowIcon();
        if (icon is not null) window.Icon = icon;
        if (owner is not null && owner.IsLoaded) window.Owner = owner;
        else window.Topmost = true;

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
            result = ServerComparisonAction.None;
            window.Close();
        };
        Grid.SetColumn(closeButton, 0);
        headerGrid.Children.Add(closeButton);
        var titleText = new TextBlock
        {
            Text = ServerComparisonLogic.DialogTitle,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = textBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(titleText, 1);
        headerGrid.Children.Add(titleText);
        headerBorder.Child = headerGrid;
        Grid.SetRow(headerBorder, 0);
        root.Children.Add(headerBorder);

        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 10) };
        if (safeRows.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = ServerComparisonLogic.EmptyMessage,
                Foreground = mutedBrush,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 8, 2, 8),
            });
        }
        else
        {
            var list = new StackPanel { MaxHeight = 380 };
            var scroll = new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            body.Children.Add(scroll);
            foreach (var row in safeRows)
            {
                var rowGrid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var flag = new FlagIcon
                {
                    Width = 28,
                    Height = 20,
                    CountryCode = row.CountryCode,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 7, 0),
                };
                Grid.SetColumn(flag, 0);
                rowGrid.Children.Add(flag);
                var name = new TextBlock
                {
                    Text = MainLogic.Ltr(row.DisplayName),
                    Foreground = textBrush,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                Grid.SetColumn(name, 1);
                rowGrid.Children.Add(name);
                var latency = new TextBlock
                {
                    Text = row.LatencyText,
                    Foreground = row.Healthy ? successBrush : errorBrush,
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                };
                Grid.SetColumn(latency, 2);
                rowGrid.Children.Add(latency);
                var speed = new TextBlock
                {
                    Text = row.SpeedText,
                    Foreground = mutedBrush,
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    MinWidth = 36,
                    TextAlignment = TextAlignment.Left,
                    Margin = new Thickness(8, 0, 0, 0),
                };
                Grid.SetColumn(speed, 3);
                rowGrid.Children.Add(speed);
                list.Children.Add(rowGrid);
            }
            body.Children.Add(new TextBlock
            {
                Text = ServerComparisonLogic.BestSummary(safeRows),
                Foreground = mutedBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 8, 2, 0),
            });
        }
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var buttonRow = new Grid { Margin = new Thickness(16, 0, 16, 14) };
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bool hasBest = ServerComparisonLogic.HasConnectableBest(safeRows);
        var primary = new Button
        {
            Content = hasBest ? ServerComparisonLogic.ConnectBestText : ServerComparisonLogic.RunDefaultTestText,
            Style = (Style)window.FindResource("UiButtonPrimary"),
            MinWidth = 96,
            Height = 30,
            IsDefault = true,
        };
        primary.Click += (_, _) =>
        {
            result = hasBest ? ServerComparisonAction.ConnectBest : ServerComparisonAction.RunDefaultTest;
            window.Close();
        };
        Grid.SetColumn(primary, 0);
        buttonRow.Children.Add(primary);
        var cancel = new Button
        {
            Content = ServerComparisonLogic.CloseText,
            Style = (Style)window.FindResource("UiButtonSecondary"),
            MinWidth = 84,
            Height = 30,
            IsCancel = true,
        };
        cancel.Click += (_, _) =>
        {
            result = ServerComparisonAction.None;
            window.Close();
        };
        Grid.SetColumn(cancel, 2);
        buttonRow.Children.Add(cancel);
        Grid.SetRow(buttonRow, 2);
        root.Children.Add(buttonRow);

        outer.Child = root;
        window.Content = outer;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                result = ServerComparisonAction.None;
                window.Close();
                e.Handled = true;
            }
        };
        window.ShowDialog();
        return result;
    }

    /// <summary>Searchable picker for one of the saved favorite servers; returns null on cancel.</summary>
    public static MiniFavoriteChoice? PickFavorite(Window? owner, string title, IReadOnlyList<MiniFavoriteChoice> choices)
    {
        MiniFavoriteChoice? chosen = null;
        var allChoices = choices?.Where(c => c is not null).ToList() ?? new List<MiniFavoriteChoice>();
        var settings = SettingsStore.Load();
        var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
        var windowBg = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
        var panelBg = ResourceBrush(theme, "UiWindowAltBrush", Brushes.Black);
        var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
        var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
        var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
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
            Width = 460,
            Foreground = textBrush,
            FontFamily = font,
            FontSize = 12.5,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(theme);
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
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
        closeButton.Click += (_, _) => window.Close();
        Grid.SetColumn(closeButton, 0);
        headerGrid.Children.Add(closeButton);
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
        Grid.SetColumn(titleText, 1);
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

        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 10) };
        var searchGrid = new Grid();
        var searchBox = new TextBox
        {
            Style = (Style)window.FindResource("UiInputTextBox"),
            Height = 32,
            Padding = new Thickness(9, 0, 9, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var searchPlaceholder = new TextBlock
        {
            Text = "جستجو در علاقه مندی ها",
            Foreground = mutedBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 10, 0),
            IsHitTestVisible = false,
        };
        searchGrid.Children.Add(searchBox);
        searchGrid.Children.Add(searchPlaceholder);
        body.Children.Add(searchGrid);

        var listBox = new ListBox
        {
            MaxHeight = 320,
            MinHeight = 120,
            Margin = new Thickness(0, 8, 0, 0),
        };
        body.Children.Add(listBox);
        var emptyText = new TextBlock
        {
            Text = "موردی در علاقه مندی ها پیدا نشد.",
            Foreground = mutedBrush,
            FontSize = 12,
            Margin = new Thickness(2, 8, 2, 2),
            HorizontalAlignment = HorizontalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        body.Children.Add(emptyText);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var buttonRow = new Grid { Margin = new Thickness(16, 0, 16, 14) };
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var pickButton = new Button
        {
            Content = "انتخاب",
            Style = (Style)window.FindResource("UiButtonPrimary"),
            MinWidth = 84,
            Height = 30,
            IsDefault = true,
            IsEnabled = false,
        };
        var cancelButton = new Button
        {
            Content = "انصراف",
            Style = (Style)window.FindResource("UiButtonSecondary"),
            MinWidth = 84,
            Height = 30,
            IsCancel = true,
        };
        cancelButton.Click += (_, _) => window.Close();
        Grid.SetColumn(pickButton, 0);
        buttonRow.Children.Add(pickButton);
        Grid.SetColumn(cancelButton, 2);
        buttonRow.Children.Add(cancelButton);
        Grid.SetRow(buttonRow, 2);
        root.Children.Add(buttonRow);

        void UpdateSelection()
        {
            pickButton.IsEnabled = listBox.SelectedItem is ListBoxItem { Tag: MiniFavoriteChoice };
        }

        void RefreshList()
        {
            var filtered = MiniHomeCardsService.FilterFavoriteChoices(allChoices, searchBox.Text);
            listBox.Items.Clear();
            foreach (var choice in filtered)
            {
                var item = new ListBoxItem
                {
                    Tag = choice,
                    Padding = new Thickness(8, 5, 8, 5),
                    Opacity = choice.IsAvailable ? 1.0 : 0.65,
                    ToolTip = choice.IsAvailable
                        ? null
                        : "در فهرست سرورها موجود نیست — ممکن است سرور در PIA جابه جا یا حذف شده باشد",
                };
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var flag = new FlagIcon
                {
                    Width = 30,
                    Height = 22,
                    CountryCode = choice.CountryCode,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 7, 0),
                };
                Grid.SetColumn(flag, 0);
                row.Children.Add(flag);
                var name = new TextBlock
                {
                    Text = choice.DisplayName,
                    Foreground = textBrush,
                    FontSize = 12.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                Grid.SetColumn(name, 1);
                row.Children.Add(name);
                var latency = new TextBlock
                {
                    Text = choice.LatencyText,
                    Foreground = mutedBrush,
                    FontSize = 11.5,
                    FlowDirection = FlowDirection.LeftToRight,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                };
                Grid.SetColumn(latency, 2);
                row.Children.Add(latency);
                item.Content = row;
                listBox.Items.Add(item);
            }
            emptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (filtered.Count > 0) listBox.SelectedIndex = 0;
            else listBox.SelectedIndex = -1;
            UpdateSelection();
        }

        searchBox.TextChanged += (_, _) =>
        {
            searchPlaceholder.Visibility = string.IsNullOrEmpty(searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RefreshList();
        };
        listBox.SelectionChanged += (_, _) => UpdateSelection();
        listBox.MouseDoubleClick += (_, _) =>
        {
            if (listBox.SelectedItem is ListBoxItem { Tag: MiniFavoriteChoice choice })
            {
                chosen = choice;
                window.Close();
            }
        };
        pickButton.Click += (_, _) =>
        {
            if (listBox.SelectedItem is ListBoxItem { Tag: MiniFavoriteChoice choice })
            {
                chosen = choice;
                window.Close();
            }
        };
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                chosen = null;
                window.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && listBox.SelectedItem is ListBoxItem { Tag: MiniFavoriteChoice choice })
            {
                chosen = choice;
                window.Close();
                e.Handled = true;
            }
        };

        outer.Child = root;
        window.Content = outer;
        RefreshList();
        window.ShowDialog();
        return chosen;
    }

    /// <summary>Themed "پیام ها" message center dialog listing the toasts shown in this session.</summary>
    public static void ShowMessageCenter(Window? owner)
    {
        var window = CreateMessageCenterWindow(owner);
        window.ShowDialog();
    }

    internal static Window CreateMessageCenterWindow(Window? owner)
    {
        var settings = SettingsStore.Load();
        var theme = UiTheme.LoadThemeResources(UiTheme.ResolveThemeMode(settings.ThemeMode));
        var windowBg = ResourceBrush(theme, "UiWindowBrush", Brushes.Black);
        var lineBrush = ResourceBrush(theme, "UiLineBrush", Brushes.Gray);
        var textBrush = ResourceBrush(theme, "UiTextBrush", Brushes.White);
        var mutedBrush = ResourceBrush(theme, "UiMutedBrush", Brushes.Gray);
        var cardBrush = ResourceBrush(theme, "UiCardBrush", Brushes.Black);
        var accentBrush = ResourceBrush(theme, "UiAccentBrush", Brushes.SteelBlue);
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
            Width = 430,
            Foreground = textBrush,
            FontFamily = font,
            FontSize = 12.5,
            FlowDirection = FlowDirection.RightToLeft,
        };
        window.Resources.MergedDictionaries.Add(theme);
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
        var icon = UiTheme.LoadWindowIcon();
        if (icon is not null) window.Icon = icon;
        if (owner is not null && owner.IsLoaded) window.Owner = owner;
        else window.Topmost = true;

        var outer = new Border
        {
            Background = windowBg,
            BorderBrush = lineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(18),
            Padding = new Thickness(14),
            Effect = new DropShadowEffect
            {
                BlurRadius = 60,
                ShadowDepth = 20,
                Direction = 270,
                Opacity = 0.5,
                Color = Colors.Black,
            },
        };
        var root = new StackPanel();
        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = "پیام ها",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = textBrush,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 0);
        header.Children.Add(title);
        var clearButton = new Button
        {
            Content = "پاک کردن همه",
            Style = (Style)window.FindResource("UiButtonGhost"),
            Foreground = accentBrush,
            Height = 26,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = 12,
        };
        Grid.SetColumn(clearButton, 1);
        header.Children.Add(clearButton);
        var closeX = new Button
        {
            Content = "×",
            Style = (Style)window.FindResource("UiButtonGhost"),
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            FontSize = 16,
            Foreground = mutedBrush,
            Margin = new Thickness(4, 0, 0, 0),
        };
        closeX.Click += (_, _) => window.Close();
        Grid.SetColumn(closeX, 2);
        header.Children.Add(closeX);
        root.Children.Add(header);

        var rows = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = rows,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 360,
        };
        var empty = new TextBlock
        {
            Text = "پیامی برای نمایش نیست.",
            Foreground = mutedBrush,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 18, 0, 18),
        };
        root.Children.Add(scroll);
        root.Children.Add(empty);

        void Refresh()
        {
            rows.Children.Clear();
            var entries = MessageCenter.Snapshot();
            clearButton.Visibility = entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            scroll.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            foreach (var entry in entries)
            {
                string brushKey = entry.Tone switch
                {
                    ToastTone.Success => "UiSuccessBrush",
                    ToastTone.Warning => "UiWarningBrush",
                    ToastTone.Error => "UiErrorBrush",
                    _ => "UiAccentBrush",
                };
                var toneBrush = ResourceBrush(theme, brushKey, accentBrush);
                var toneColor = toneBrush is SolidColorBrush solid ? solid.Color : Colors.SteelBlue;
                var soft = new SolidColorBrush(Color.FromArgb(41, toneColor.R, toneColor.G, toneColor.B));
                soft.Freeze();
                var row = new Border
                {
                    Background = cardBrush,
                    BorderBrush = lineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 0, 6),
                };
                var rowLayout = new Grid();
                rowLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(AccentBar.Width) });
                rowLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var rowBar = AccentBar.Create(toneBrush, 8);
                Grid.SetColumn(rowBar, 0);
                rowLayout.Children.Add(rowBar);
                var grid = new Grid { Margin = new Thickness(9, 7, 9, 7) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var iconBadge = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = soft,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 0, 8, 0),
                    Child = new IconPath
                    {
                        Width = 13,
                        Height = 13,
                        Data = Geometry.Parse(entry.Tone switch
                        {
                            ToastTone.Success => "M 2 7 L 5.5 10.5 L 12 3",
                            ToastTone.Warning or ToastTone.Error => "M 7 2 L 12.5 12 H 1.5 Z M 7 5.2 V 8.5 M 7 10.2 V 10.4",
                            _ => "M 7 2.6 A 4.4 4.4 0 1 0 7 11.4 A 4.4 4.4 0 1 0 7 2.6 M 7 6.3 V 8.6 M 7 9.6 V 9.8",
                        }),
                        Stroke = toneBrush,
                        StrokeThickness = 1.7,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                Grid.SetColumn(iconBadge, 0);
                grid.Children.Add(iconBadge);
                var textStack = new StackPanel();
                textStack.Children.Add(new TextBlock
                {
                    Text = entry.Title,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = textBrush,
                    TextWrapping = TextWrapping.Wrap,
                });
                if (entry.Message.Length > 0)
                {
                    textStack.Children.Add(new TextBlock
                    {
                        Text = entry.Message,
                        FontSize = 11.5,
                        Foreground = mutedBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0),
                    });
                }
                Grid.SetColumn(textStack, 1);
                grid.Children.Add(textStack);
                var time = new TextBlock
                {
                    Text = MainLogic.Ltr(entry.TimeUtc.ToLocalTime().ToString("HH:mm")),
                    FontSize = 11.5,
                    Foreground = mutedBrush,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(8, 1, 0, 0),
                };
                Grid.SetColumn(time, 2);
                grid.Children.Add(time);
                Grid.SetColumn(grid, 1);
                rowLayout.Children.Add(grid);
                row.Child = rowLayout;
                rows.Children.Add(row);
            }
        }

        clearButton.Click += (_, _) =>
        {
            MessageCenter.Clear();
            Refresh();
        };
        var closeButton = new Button
        {
            Content = "بستن",
            Style = (Style)window.FindResource("UiButtonSecondary"),
            MinWidth = 84,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0),
            IsCancel = true,
        };
        closeButton.Click += (_, _) => window.Close();
        root.Children.Add(closeButton);
        outer.Child = root;
        window.Content = outer;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close();
                e.Handled = true;
            }
        };
        Refresh();
        return window;
    }

    private static int Show(Window? owner, string title, string message, Tone tone, IReadOnlyList<ButtonSpec> buttons, int cancelResult, string? rememberText, out bool rememberChecked)
    {
        rememberChecked = false;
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
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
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
        CheckBox? rememberBox = null;
        if (!string.IsNullOrWhiteSpace(rememberText))
        {
            rememberBox = new CheckBox
            {
                Content = rememberText,
                Foreground = textBrush,
                Margin = new Thickness(0, 12, 0, 0),
                IsChecked = false,
            };
        }
        var bodyContent = new StackPanel();
        bodyContent.Children.Add(messageScroll);
        if (rememberBox is not null) bodyContent.Children.Add(rememberBox);
        var bodyBorder = new Border
        {
            Padding = new Thickness(16, 14, 16, 12),
            Child = bodyContent,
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
        rememberChecked = rememberBox?.IsChecked == true;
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
