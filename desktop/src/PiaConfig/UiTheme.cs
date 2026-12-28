using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PiaConfig;

public enum UiThemeMode { Light, Dark }

/// <summary>
/// Shared visual theme for every PiaConfig window, dialog and menu. All screens use these colours,
/// fonts and control styles; do not introduce different colours elsewhere.
/// </summary>
public static class UiTheme
{
    static UiTheme()
    {
        // Parsing a XAML fragment registers WPF's pack: URI parser, so LoadThemeResources also
        // works in unit tests that run without an Application instance.
        System.Windows.Markup.XamlReader.Parse(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"/>");
    }

    public static ResourceDictionary LoadThemeResources(UiThemeMode mode)
    {
        string colorsFile = mode == UiThemeMode.Dark ? "ThemeColorsDark.xaml" : "ThemeColorsLight.xaml";
        var result = new ResourceDictionary();
        result.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PiaConfig;component/Themes/" + colorsFile, UriKind.Absolute),
        });
        result.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PiaConfig;component/Themes/ThemeBase.xaml", UriKind.Absolute),
        });
        result["UiFontFamily"] = LoadAppFont();
        return result;
    }

    public static FontFamily LoadAppFont()
    {
        try
        {
            return new FontFamily(new Uri("pack://application:,,,/PiaConfig;component/Fonts/"), "./#Vazirmatn");
        }
        catch
        {
            return new FontFamily("Segoe UI");
        }
    }

    /// <summary>Follows the Windows app theme (light unless the user chose dark mode for apps).</summary>
    public static UiThemeMode DetectSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value && value == 0)
            {
                return UiThemeMode.Dark;
            }
        }
        catch
        {
        }
        return UiThemeMode.Light;
    }

    public static string NormalizeThemeMode(string? mode)
    {
        string value = (mode ?? "").Trim().ToLowerInvariant();
        return value is "auto" or "light" or "dark" ? value : "auto";
    }

    public static UiThemeMode ResolveThemeMode(string? mode)
    {
        string value = NormalizeThemeMode(mode);
        if (value == "dark") return UiThemeMode.Dark;
        if (value == "light") return UiThemeMode.Light;
        return DetectSystemTheme();
    }

    public static ImageSource? LoadWindowIcon()
    {
        try
        {
            return BitmapFrame.Create(new Uri("pack://application:,,,/PiaConfig;component/app.ico", UriKind.Absolute));
        }
        catch
        {
            return null;
        }
    }
}
