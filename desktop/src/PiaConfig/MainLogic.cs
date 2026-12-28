using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PiaConfig;

/// <summary>Pure main-window logic (search, filter, favorites), unit tested without UI.</summary>
public static class MainLogic
{
    public const double DefaultWindowWidth = 1320;
    public const double MinWindowWidth = 1180;
    public const double DefaultWindowHeight = 820;
    public const double MinWindowHeight = 600;
    public const double HomeDefaultWindowWidth = 560;
    public const double HomeDefaultWindowHeight = 620;
    public const double HomeMinWindowWidth = 460;
    public const double HomeMinWindowHeight = 480;
    public const double SplitterWidth = 5;
    public const double RowMinHeight = 44;
    public const double RowSlotHeight = 46;
    public const double SidebarWidth = 408;
    public const double SidebarGap = 16;
    public const double ContentHorizontalMargin = 18;
    public const double CardBorderWidth = 1;
    public const double CardHorizontalPadding = 16;
    public const double VerticalScrollbarAllowance = 17;
    public const int HomeFavoriteSlotCount = 10;
    public static readonly double[] DefaultColumnWidths = { 44, 112, 110, 62, 68, 76, 140 };
    public static readonly double[] MinColumnWidths = { 38, 82, 92, 54, 58, 66, 132 };

    public static double TableWidth(IReadOnlyList<double> widths, double splitterWidth)
    {
        if (widths.Count == 0) return 0;
        double total = 0;
        for (int i = 0; i < widths.Count; i++) total += widths[i];
        return total + Math.Max(0, widths.Count - 1) * splitterWidth;
    }

    public static double ListInteriorWidth(double windowWidth)
    {
        return windowWidth - 2 * ContentHorizontalMargin - SidebarWidth - SidebarGap -
               2 * CardBorderWidth - 2 * CardHorizontalPadding;
    }

    public static (int First, int LastExclusive) VisibleRowRange(
        double verticalOffset, double viewportHeight, double rowHeight, int itemCount, int overscan = 2)
    {
        if (itemCount <= 0 || rowHeight <= 0) return (0, 0);
        double viewport = viewportHeight > 0 ? viewportHeight : rowHeight;
        double total = itemCount * rowHeight;
        double maxOffset = Math.Max(0, total - viewport);
        double offset = Math.Min(Math.Max(0, verticalOffset), maxOffset);
        int pad = Math.Max(0, overscan);
        int first = Math.Max(0, (int)Math.Floor(offset / rowHeight) - pad);
        int last = (int)Math.Ceiling((offset + viewport) / rowHeight) + pad;
        first = Math.Min(first, itemCount - 1);
        last = Math.Min(itemCount, Math.Max(first + 1, last));
        return (first, last);
    }

    public static string FormatLastUpdated(DateTimeOffset? fetchedAtUtc)
    {
        if (fetchedAtUtc is null) return "نامشخص";
        return fetchedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    public static string FormatTestTime(DateTimeOffset? testedAtUtc)
    {
        if (testedAtUtc is null || testedAtUtc.Value <= DateTimeOffset.MinValue) return "—";
        return Ltr(testedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }

    public static List<RegionInfo> FilterRegions(
        IEnumerable<RegionInfo> regions,
        string? search,
        bool favoritesOnly,
        IReadOnlyCollection<string> favorites)
    {
        var favSet = new HashSet<string>(favorites ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var term = (search ?? "").Trim();
        var result = new List<RegionInfo>();
        foreach (var region in regions)
        {
            if (region.AwgServers.Count == 0) continue;
            if (favoritesOnly && !favSet.Contains(region.Id)) continue;
            if (term.Length > 0)
            {
                bool match = Contains(region.Id, term) || Contains(region.Name, term) || Contains(region.Country, term);
                if (!match) continue;
            }
            result.Add(region);
        }
        return result;
    }

    public static List<ServerTarget> FilterServerTargets(
        IEnumerable<ServerTarget> targets,
        string? search,
        bool favoritesOnly,
        IReadOnlyCollection<string> favorites)
    {
        return FilterServerTargets(targets, search, favoritesOnly, favorites, null);
    }

    public static List<ServerTarget> FilterServerTargets(
        IEnumerable<ServerTarget> targets,
        string? search,
        bool favoritesOnly,
        IReadOnlyCollection<string> favorites,
        string? countryCode)
    {
        var favSet = new HashSet<string>(favorites ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var term = (search ?? "").Trim();
        var country = (countryCode ?? "").Trim();
        var result = new List<ServerTarget>();
        foreach (var target in targets)
        {
            if (favoritesOnly && !IsFavoriteTarget(favSet, target)) continue;
            if (country.Length > 0 && !string.Equals(target.Country, country, StringComparison.OrdinalIgnoreCase)) continue;
            if (term.Length > 0)
            {
                bool match = Contains(target.RegionId, term) || Contains(target.RegionName, term) ||
                             Contains(target.Country, term) || Contains(target.Server.Ip, term) ||
                             Contains(target.Server.Cn, term) ||
                             Contains(CountryDisplayName(target.Country), term) ||
                             Contains(CountryEnglishName(target.Country), term) ||
                             Contains(ServerNaming.CountryName(target.Region), term) ||
                             Contains(ServerNaming.CityName(target.Region), term);
                if (!match) continue;
            }
            result.Add(target);
        }
        return result;
    }

    public sealed record CountryOption(string Code, string Label, string EnglishName = "", string PersianName = "")
    {
        public override string ToString() => Label;
    }

    public static List<CountryOption> BuildCountryOptions(IEnumerable<ServerTarget> targets)
    {
        var list = new List<CountryOption> { new("", "همه کشورها") };
        var codes = targets
            .Select(t => (t.Country ?? "").Trim().ToUpperInvariant())
            .Where(c => c.Length > 0)
            .Distinct()
            .OrderBy(CountryEnglishName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var code in codes)
        {
            var english = CountryEnglishName(code);
            var persian = CountryNames.TryGetValue(code, out var name) ? name : "";
            var label = persian.Length > 0 && !string.Equals(persian, english, StringComparison.OrdinalIgnoreCase)
                ? english + " (" + persian + ")"
                : english;
            list.Add(new CountryOption(code, label, english, persian));
        }
        return list;
    }

    /// <summary>Filters the country picker list by English name, Persian name or country code.</summary>
    public static List<CountryOption> FilterCountryOptions(IEnumerable<CountryOption> options, string? search)
    {
        var term = (search ?? "").Trim();
        if (term.Length == 0) return options.ToList();
        return options
            .Where(o => o.Code.Length == 0
                ? Contains(o.Label, term)
                : Contains(o.Code, term) || Contains(o.Label, term) || Contains(o.EnglishName, term) || Contains(o.PersianName, term))
            .ToList();
    }

    public static string CountryDisplayName(string code)
    {
        var key = (code ?? "").Trim().ToUpperInvariant();
        return CountryNames.TryGetValue(key, out var name) ? name : key;
    }

    public static bool IsKnownCountryCode(string? countryCode)
    {
        var key = (countryCode ?? "").Trim();
        return key.Length > 0 && CountryNames.ContainsKey(key);
    }

    public static List<string> KnownCountryCodes()
    {
        return CountryNames.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string CountryEnglishName(string code)
    {
        var key = (code ?? "").Trim().ToUpperInvariant();
        if (key.Length == 0) return "";
        if (EnglishNames.TryGetValue(key, out var name)) return name;
        try
        {
            return new System.Globalization.RegionInfo(key).EnglishName;
        }
        catch
        {
            return key;
        }
    }

    public static string RegionDisplayName(ServerTarget target)
    {
        var name = (target.RegionName ?? "").Trim();
        var id = (target.RegionId ?? "").Trim();
        bool fromId = name.Length == 0 || string.Equals(name, id, StringComparison.OrdinalIgnoreCase);
        return CleanRegionName(fromId ? id : name);
    }

    /// <summary>Turns raw region ids/names such as "nl_amsterdam" into readable "NL Amsterdam".</summary>
    public static string CleanRegionName(string? raw)
    {
        var cleaned = Regex.Replace((raw ?? "").Replace('_', ' ').Replace('-', ' '), @"\s+", " ").Trim();
        if (cleaned.Length == 0) return "";
        if (cleaned.Any(char.IsUpper)) return cleaned;
        var words = cleaned.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if (word.Length == 0) continue;
            if (i == 0 && word.Length == 2) words[i] = word.ToUpperInvariant();
            else words[i] = char.ToUpperInvariant(word[0]) + word.Substring(1);
        }
        return string.Join(" ", words);
    }

    public static int LatencyBucket(long latencyMs)
    {
        if (latencyMs <= 0) return -1;
        if (latencyMs <= 150) return 0;
        if (latencyMs <= 300) return 1;
        if (latencyMs <= 500) return 2;
        if (latencyMs <= 800) return 3;
        return 4;
    }

    public static string Ltr(string value) => "\u200E" + value + "\u200E";

    /// <summary>
    /// Decides whether periodic UI refreshes should re-read settings and credentials from disk.
    /// Fast refreshes reuse the cached snapshot until the interval has passed.
    /// </summary>
    public static bool ShouldReloadLocalFiles(bool fast, bool hasCache, DateTimeOffset lastReloadUtc, DateTimeOffset nowUtc, TimeSpan interval)
    {
        if (!fast || !hasCache) return true;
        return nowUtc - lastReloadUtc >= interval;
    }

    public readonly record struct WindowBounds(double Left, double Top, double Width, double Height);

    /// <summary>
    /// Restores a saved window rectangle without ever opening it off-screen: invalid or far
    /// off-screen positions fall back to centering, and oversized windows are clamped to the
    /// available screen rectangle.
    /// </summary>
    public static WindowBounds ClampWindowBounds(
        double? left,
        double? top,
        double? width,
        double? height,
        double screenLeft,
        double screenTop,
        double screenWidth,
        double screenHeight,
        double minWidth,
        double minHeight,
        double defaultWidth,
        double defaultHeight)
    {
        if (!double.IsFinite(screenLeft)) screenLeft = 0;
        if (!double.IsFinite(screenTop)) screenTop = 0;
        if (!double.IsFinite(screenWidth) || screenWidth <= 0) screenWidth = Math.Max(defaultWidth, minWidth);
        if (!double.IsFinite(screenHeight) || screenHeight <= 0) screenHeight = Math.Max(defaultHeight, minHeight);

        double lowerWidth = Math.Min(minWidth, screenWidth);
        double lowerHeight = Math.Min(minHeight, screenHeight);
        double fallbackWidth = Math.Min(defaultWidth, Math.Max(lowerWidth, screenWidth - 24));
        double fallbackHeight = Math.Min(defaultHeight, Math.Max(lowerHeight, screenHeight - 24));
        double clampedWidth = width.HasValue && double.IsFinite(width.Value) && width.Value > 0
            ? width.Value
            : fallbackWidth;
        double clampedHeight = height.HasValue && double.IsFinite(height.Value) && height.Value > 0
            ? height.Value
            : fallbackHeight;
        clampedWidth = Math.Clamp(clampedWidth, lowerWidth, Math.Max(lowerWidth, screenWidth));
        clampedHeight = Math.Clamp(clampedHeight, lowerHeight, Math.Max(lowerHeight, screenHeight));

        bool hasPosition = left.HasValue && top.HasValue &&
                           double.IsFinite(left.Value) && double.IsFinite(top.Value);
        double x;
        double y;
        if (hasPosition)
        {
            x = left!.Value;
            y = top!.Value;
            double visibleWidth = Math.Min(60, clampedWidth);
            double visibleHeight = Math.Min(40, clampedHeight);
            bool intersects = x + clampedWidth > screenLeft + visibleWidth &&
                              x < screenLeft + screenWidth - visibleWidth &&
                              y + clampedHeight > screenTop + visibleHeight &&
                              y < screenTop + screenHeight - visibleHeight;
            if (!intersects)
            {
                x = screenLeft + (screenWidth - clampedWidth) / 2;
                y = screenTop + (screenHeight - clampedHeight) / 2;
            }
            else
            {
                x = Math.Clamp(x, screenLeft, screenLeft + Math.Max(0, screenWidth - clampedWidth));
                y = Math.Clamp(y, screenTop, screenTop + Math.Max(0, screenHeight - clampedHeight));
            }
        }
        else
        {
            x = screenLeft + (screenWidth - clampedWidth) / 2;
            y = screenTop + (screenHeight - clampedHeight) / 2;
        }
        return new WindowBounds(x, y, clampedWidth, clampedHeight);
    }

    public static ServerTarget? ResolveLastConnectedTarget(IEnumerable<ServerTarget> targets, string? region, string? serverIp, string? serverCn)
    {
        var regionId = (region ?? "").Trim();
        if (regionId.Length == 0) return null;
        var inRegion = targets
            .Where(t => string.Equals(t.RegionId, regionId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (inRegion.Count == 0) return null;
        var cn = (serverCn ?? "").Trim();
        if (cn.Length > 0)
        {
            var byCn = inRegion.FirstOrDefault(t => string.Equals(t.Server.Cn, cn, StringComparison.OrdinalIgnoreCase));
            if (byCn is not null) return byCn;
        }
        var ip = (serverIp ?? "").Trim();
        if (ip.Length > 0)
        {
            var byIp = inRegion.FirstOrDefault(t => string.Equals(t.Server.Ip, ip, StringComparison.OrdinalIgnoreCase));
            if (byIp is not null) return byIp;
        }
        return inRegion[0];
    }

    public static List<ServerTarget> ResolveHomeFavoriteTargets(IEnumerable<ServerTarget> targets, IEnumerable<string>? favorites, int max = 4)
    {
        var result = new List<ServerTarget>();
        if (max <= 0) return result;
        var all = targets.ToList();
        foreach (var raw in favorites ?? Array.Empty<string>())
        {
            var favorite = (raw ?? "").Trim();
            if (favorite.Length == 0) continue;
            ServerTarget? match;
            if (TryParseFavoriteKey(favorite, out var regionId, out var cn))
            {
                match = all.FirstOrDefault(t =>
                    string.Equals(t.RegionId, regionId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(t.Server.Cn, cn, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                match = all.FirstOrDefault(t => string.Equals(t.RegionId, favorite, StringComparison.OrdinalIgnoreCase));
            }
            if (match is null) continue;
            if (result.Any(t => string.Equals(t.Key, match.Key, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(match);
            if (result.Count >= max) break;
        }
        return result;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "—";
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        double value = bytes;
        string[] units = { "KB", "MB", "GB", "TB" };
        int unit = -1;
        do
        {
            value /= 1024.0;
            unit++;
        } while (value >= 1024.0 && unit < units.Length - 1);
        return value.ToString("0.0", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    private static readonly Dictionary<string, string> CountryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AD"] = "آندورا",
        ["AE"] = "امارات",
        ["AL"] = "آلبانی",
        ["AM"] = "ارمنستان",
        ["AR"] = "آرژانتین",
        ["AT"] = "اتریش",
        ["AU"] = "استرالیا",
        ["AZ"] = "آذربایجان",
        ["BA"] = "بوسنی",
        ["BD"] = "بنگلادش",
        ["BE"] = "بلژیک",
        ["BG"] = "بلغارستان",
        ["BM"] = "برمودا",
        ["BN"] = "برونئی",
        ["BO"] = "بولیوی",
        ["BR"] = "برزیل",
        ["BS"] = "باهاما",
        ["BT"] = "بوتان",
        ["BY"] = "بلاروس",
        ["CA"] = "کانادا",
        ["CH"] = "سوییس",
        ["CL"] = "شیلی",
        ["CN"] = "چین",
        ["CO"] = "کلمبیا",
        ["CR"] = "کاستاریکا",
        ["CU"] = "کوبا",
        ["CY"] = "قبرس",
        ["CZ"] = "چک",
        ["DE"] = "آلمان",
        ["DK"] = "دانمارک",
        ["DO"] = "جمهوری دومینیکن",
        ["DZ"] = "الجزایر",
        ["EC"] = "اکوادور",
        ["EE"] = "استونی",
        ["EG"] = "مصر",
        ["ES"] = "اسپانیا",
        ["FI"] = "فنلاند",
        ["FR"] = "فرانسه",
        ["GB"] = "انگلیس",
        ["GE"] = "گرجستان",
        ["GH"] = "غنا",
        ["GL"] = "گرینلند",
        ["GR"] = "یونان",
        ["GT"] = "گواتمالا",
        ["GU"] = "گوام",
        ["HK"] = "هنگ کنگ",
        ["HN"] = "هندوراس",
        ["HR"] = "کرواسی",
        ["HU"] = "مجارستان",
        ["ID"] = "اندونزی",
        ["IE"] = "ایرلند",
        ["IL"] = "اسراییل",
        ["IM"] = "جزیره من",
        ["IN"] = "هند",
        ["IQ"] = "عراق",
        ["IS"] = "ایسلند",
        ["IT"] = "ایتالیا",
        ["JE"] = "جرزی",
        ["JM"] = "جامائیکا",
        ["JO"] = "اردن",
        ["JP"] = "ژاپن",
        ["KE"] = "کنیا",
        ["KH"] = "کامبوج",
        ["KR"] = "کره جنوبی",
        ["KW"] = "کویت",
        ["KY"] = "جزایر کیمن",
        ["KZ"] = "قزاقستان",
        ["LA"] = "لائوس",
        ["LB"] = "لبنان",
        ["LI"] = "لیختن اشتاین",
        ["LK"] = "سریلانکا",
        ["LT"] = "لیتوانی",
        ["LU"] = "لوکزامبورگ",
        ["LV"] = "لتونی",
        ["MA"] = "مراکش",
        ["MC"] = "موناکو",
        ["MD"] = "مولداوی",
        ["ME"] = "مونته نگرو",
        ["MK"] = "مقدونیه",
        ["MM"] = "میانمار",
        ["MN"] = "مغولستان",
        ["MO"] = "ماکائو",
        ["MT"] = "مالت",
        ["MX"] = "مکزیک",
        ["MY"] = "مالزی",
        ["NG"] = "نیجریه",
        ["NL"] = "هلند",
        ["NO"] = "نروژ",
        ["NP"] = "نپال",
        ["NZ"] = "نیوزیلند",
        ["OM"] = "عمان",
        ["PA"] = "پاناما",
        ["PE"] = "پرو",
        ["PH"] = "فیلیپین",
        ["PK"] = "پاکستان",
        ["PL"] = "لهستان",
        ["PR"] = "پورتوریکو",
        ["PT"] = "پرتغال",
        ["QA"] = "قطر",
        ["RO"] = "رومانی",
        ["RS"] = "صربستان",
        ["RU"] = "روسیه",
        ["SA"] = "عربستان",
        ["SE"] = "سوید",
        ["SG"] = "سنگاپور",
        ["SI"] = "اسلوونی",
        ["SK"] = "اسلواکی",
        ["TH"] = "تایلند",
        ["TN"] = "تونس",
        ["TR"] = "ترکیه",
        ["TT"] = "ترینیداد و توباگو",
        ["TW"] = "تایوان",
        ["UA"] = "اوکراین",
        ["US"] = "آمریکا",
        ["UY"] = "اوروگویه",
        ["UZ"] = "ازبکستان",
        ["VE"] = "ونزوئلا",
        ["VN"] = "ویتنام",
        ["ZA"] = "آفریقای جنوبی",
    };

    private static readonly Dictionary<string, string> EnglishNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AD"] = "Andorra",
        ["AE"] = "United Arab Emirates",
        ["AL"] = "Albania",
        ["AM"] = "Armenia",
        ["AR"] = "Argentina",
        ["AT"] = "Austria",
        ["AU"] = "Australia",
        ["AZ"] = "Azerbaijan",
        ["BA"] = "Bosnia and Herzegovina",
        ["BD"] = "Bangladesh",
        ["BE"] = "Belgium",
        ["BG"] = "Bulgaria",
        ["BM"] = "Bermuda",
        ["BN"] = "Brunei",
        ["BO"] = "Bolivia",
        ["BR"] = "Brazil",
        ["BS"] = "Bahamas",
        ["BT"] = "Bhutan",
        ["BY"] = "Belarus",
        ["CA"] = "Canada",
        ["CH"] = "Switzerland",
        ["CL"] = "Chile",
        ["CN"] = "China",
        ["CO"] = "Colombia",
        ["CR"] = "Costa Rica",
        ["CU"] = "Cuba",
        ["CY"] = "Cyprus",
        ["CZ"] = "Czech Republic",
        ["DE"] = "Germany",
        ["DK"] = "Denmark",
        ["DO"] = "Dominican Republic",
        ["DZ"] = "Algeria",
        ["EC"] = "Ecuador",
        ["EE"] = "Estonia",
        ["EG"] = "Egypt",
        ["ES"] = "Spain",
        ["FI"] = "Finland",
        ["FR"] = "France",
        ["GB"] = "United Kingdom",
        ["GE"] = "Georgia",
        ["GH"] = "Ghana",
        ["GL"] = "Greenland",
        ["GR"] = "Greece",
        ["GT"] = "Guatemala",
        ["GU"] = "Guam",
        ["HK"] = "Hong Kong",
        ["HN"] = "Honduras",
        ["HR"] = "Croatia",
        ["HU"] = "Hungary",
        ["ID"] = "Indonesia",
        ["IE"] = "Ireland",
        ["IL"] = "Israel",
        ["IM"] = "Isle of Man",
        ["IN"] = "India",
        ["IQ"] = "Iraq",
        ["IS"] = "Iceland",
        ["IT"] = "Italy",
        ["JE"] = "Jersey",
        ["JM"] = "Jamaica",
        ["JO"] = "Jordan",
        ["JP"] = "Japan",
        ["KE"] = "Kenya",
        ["KH"] = "Cambodia",
        ["KR"] = "South Korea",
        ["KW"] = "Kuwait",
        ["KY"] = "Cayman Islands",
        ["KZ"] = "Kazakhstan",
        ["LA"] = "Laos",
        ["LB"] = "Lebanon",
        ["LI"] = "Liechtenstein",
        ["LK"] = "Sri Lanka",
        ["LT"] = "Lithuania",
        ["LU"] = "Luxembourg",
        ["LV"] = "Latvia",
        ["MA"] = "Morocco",
        ["MC"] = "Monaco",
        ["MD"] = "Moldova",
        ["ME"] = "Montenegro",
        ["MK"] = "North Macedonia",
        ["MM"] = "Myanmar",
        ["MN"] = "Mongolia",
        ["MO"] = "Macau",
        ["MT"] = "Malta",
        ["MX"] = "Mexico",
        ["MY"] = "Malaysia",
        ["NG"] = "Nigeria",
        ["NL"] = "Netherlands",
        ["NO"] = "Norway",
        ["NP"] = "Nepal",
        ["NZ"] = "New Zealand",
        ["OM"] = "Oman",
        ["PA"] = "Panama",
        ["PE"] = "Peru",
        ["PH"] = "Philippines",
        ["PK"] = "Pakistan",
        ["PL"] = "Poland",
        ["PR"] = "Puerto Rico",
        ["PT"] = "Portugal",
        ["QA"] = "Qatar",
        ["RO"] = "Romania",
        ["RS"] = "Serbia",
        ["RU"] = "Russia",
        ["SA"] = "Saudi Arabia",
        ["SE"] = "Sweden",
        ["SG"] = "Singapore",
        ["SI"] = "Slovenia",
        ["SK"] = "Slovakia",
        ["TH"] = "Thailand",
        ["TN"] = "Tunisia",
        ["TR"] = "Turkey",
        ["TT"] = "Trinidad and Tobago",
        ["TW"] = "Taiwan",
        ["UA"] = "Ukraine",
        ["US"] = "United States",
        ["UY"] = "Uruguay",
        ["UZ"] = "Uzbekistan",
        ["VE"] = "Venezuela",
        ["VN"] = "Vietnam",
        ["ZA"] = "South Africa",
    };

    public static bool MatchesConnectedServer(ServerTarget target, QuickStatus status)
    {
        if (!status.Connected) return false;
        if (!string.Equals(target.RegionId, status.Region, StringComparison.OrdinalIgnoreCase)) return false;
        if (string.IsNullOrEmpty(status.ServerIp)) return false;
        return string.Equals(target.Server.Ip, status.ServerIp, StringComparison.OrdinalIgnoreCase);
    }

    public static string CountryCodeForRegionId(string? regionId)
    {
        var id = (regionId ?? "").Trim().ToLowerInvariant();
        if (id.Length == 0) return "";
        if (id.StartsWith("greenland", StringComparison.Ordinal)) return "GL";
        if (id.StartsWith("uk", StringComparison.Ordinal)) return "GB";
        int sep = id.IndexOfAny(new[] { '_', '-', '.' });
        string prefix = sep > 0 ? id.Substring(0, sep) : id;
        if (prefix.Length == 2 && IsKnownCountryCode(prefix)) return prefix.ToUpperInvariant();
        if (id.Length >= 2 && IsKnownCountryCode(id.Substring(0, 2))) return id.Substring(0, 2).ToUpperInvariant();
        return "";
    }

    public static ServerTarget? ResolveFavoriteTarget(IEnumerable<ServerTarget> targets, string? favorite)
    {
        var key = (favorite ?? "").Trim();
        if (key.Length == 0) return null;
        var all = targets.ToList();
        if (TryParseFavoriteKey(key, out var regionId, out var cn))
        {
            return all.FirstOrDefault(t =>
                string.Equals(t.RegionId, regionId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Server.Cn, cn, StringComparison.OrdinalIgnoreCase));
        }
        return all.FirstOrDefault(t => string.Equals(t.RegionId, key, StringComparison.OrdinalIgnoreCase));
    }

    public static List<string> NormalizeHomeFavoriteSlots(IEnumerable<string>? slots, IEnumerable<string>? legacyFavorites = null)
    {
        var result = new List<string>(HomeFavoriteSlotCount);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (slots is null)
        {
            foreach (var raw in legacyFavorites ?? Array.Empty<string>())
            {
                if (result.Count >= HomeFavoriteSlotCount) break;
                var key = (raw ?? "").Trim();
                if (key.Length == 0 || !seen.Add(key)) continue;
                result.Add(key);
            }
        }
        else
        {
            foreach (var raw in slots)
            {
                if (result.Count >= HomeFavoriteSlotCount) break;
                var key = (raw ?? "").Trim();
                if (key.Length == 0)
                {
                    result.Add("");
                    continue;
                }
                result.Add(seen.Add(key) ? key : "");
            }
        }
        while (result.Count < HomeFavoriteSlotCount) result.Add("");
        return result;
    }

    public static List<string> EnsureHomeFavoriteSlots(UiSettings settings)
    {
        settings.HomeFavoriteSlots = NormalizeHomeFavoriteSlots(settings.HomeFavoriteSlots, settings.Favorites);
        return settings.HomeFavoriteSlots;
    }

    public static bool SetHomeFavoriteSlot(UiSettings settings, int index, string? favoriteKey)
    {
        var slots = EnsureHomeFavoriteSlots(settings);
        if (index < 0 || index >= slots.Count) return false;
        string key = (favoriteKey ?? "").Trim();
        if (key.Length == 0)
        {
            if (slots[index].Length == 0) return false;
            slots[index] = "";
            return true;
        }
        var favorite = settings.Favorites?.FirstOrDefault(f =>
            string.Equals((f ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase));
        if (favorite is null) return false;
        string canonical = favorite.Trim();
        if (string.Equals(slots[index], canonical, StringComparison.OrdinalIgnoreCase)) return false;
        int other = slots.FindIndex(s =>
            string.Equals(s, canonical, StringComparison.OrdinalIgnoreCase));
        if (other == index) other = -1;
        string displaced = other >= 0 ? slots[index] : "";
        slots[index] = canonical;
        if (other >= 0) slots[other] = displaced;
        return true;
    }

    public static bool MoveHomeFavoriteSlot(UiSettings settings, int from, int to)
    {
        var slots = EnsureHomeFavoriteSlots(settings);
        if (from < 0 || from >= slots.Count || to < 0 || to >= slots.Count || from == to) return false;
        string moved = slots[from];
        slots.RemoveAt(from);
        slots.Insert(to, moved);
        return true;
    }

    public static bool ToggleFavorite(UiSettings settings, string regionId)
    {
        if (settings.Favorites is null) settings.Favorites = new List<string>();
        string key = (regionId ?? "").Trim();
        var slots = EnsureHomeFavoriteSlots(settings);
        int idx = settings.Favorites.FindIndex(f =>
            string.Equals((f ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            settings.Favorites.RemoveAt(idx);
            for (int i = 0; i < slots.Count; i++)
            {
                if (string.Equals(slots[i], key, StringComparison.OrdinalIgnoreCase)) slots[i] = "";
            }
            return false;
        }
        settings.Favorites.Add(regionId ?? "");
        if (key.Length > 0 && !slots.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            int empty = slots.FindIndex(s => s.Length == 0);
            if (empty >= 0) slots[empty] = key;
        }
        return true;
    }

    public static bool IsFavorite(UiSettings settings, string regionId)
    {
        return settings.Favorites.Any(f => string.Equals(f, regionId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Server favorite identity: region + server CN, never the mutable IP address.</summary>
    public static string FavoriteKey(ServerTarget target) => FavoriteKey(target.RegionId, target.Server.Cn);

    public static string FavoriteKey(string regionId, string cn) =>
        (regionId ?? "").Trim() + "|" + (cn ?? "").Trim();

    public static bool TryParseFavoriteKey(string? favorite, out string regionId, out string cn)
    {
        regionId = "";
        cn = "";
        var text = (favorite ?? "").Trim();
        int sep = text.IndexOf('|');
        if (sep <= 0 || sep >= text.Length - 1) return false;
        regionId = text.Substring(0, sep).Trim();
        cn = text.Substring(sep + 1).Trim();
        return regionId.Length > 0 && cn.Length > 0;
    }

    /// <summary>Matches new per-server favorites and legacy region-only favorites.</summary>
    public static bool IsFavoriteTarget(IReadOnlyCollection<string>? favorites, ServerTarget target)
    {
        if (favorites is null || favorites.Count == 0) return false;
        string key = FavoriteKey(target);
        foreach (var raw in favorites)
        {
            var favorite = (raw ?? "").Trim();
            if (favorite.Length == 0) continue;
            if (favorite.Contains('|'))
            {
                if (string.Equals(favorite, key, StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (string.Equals(favorite, target.RegionId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static bool ToggleFavorite(UiSettings settings, ServerTarget target)
    {
        return ToggleFavorite(settings, FavoriteKey(target));
    }

    public static bool IsFavorite(UiSettings settings, ServerTarget target)
    {
        return IsFavoriteTarget(settings.Favorites, target);
    }

    /// <summary>
    /// Keeps every stored favorite in place across server-list refreshes and PIA CN changes.
    /// Only trims surrounding whitespace; never expands, replaces or removes entries.
    /// Returns true when whitespace normalization changed the list.
    /// </summary>
    public static bool MigrateFavorites(UiSettings settings, IEnumerable<ServerTarget> targets)
    {
        _ = targets;
        if (settings.Favorites is null)
        {
            settings.Favorites = new List<string>();
            return true;
        }
        bool changed = false;
        for (int i = 0; i < settings.Favorites.Count; i++)
        {
            var raw = settings.Favorites[i] ?? "";
            var trimmed = raw.Trim();
            if (TryParseFavoriteKey(trimmed, out var regionId, out var cn))
            {
                trimmed = FavoriteKey(regionId, cn);
            }
            if (!string.Equals(raw, trimmed, StringComparison.Ordinal))
            {
                settings.Favorites[i] = trimmed;
                changed = true;
            }
        }
        return changed;
    }

    private static bool Contains(string value, string term)
    {
        return value.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}
