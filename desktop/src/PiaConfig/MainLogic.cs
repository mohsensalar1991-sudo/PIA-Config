using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PiaConfig;

/// <summary>Pure main-window logic (search, filter, favorites), unit tested without UI.</summary>
public static class MainLogic
{
    public static string FormatLastUpdated(DateTimeOffset? fetchedAtUtc)
    {
        if (fetchedAtUtc is null) return "نامشخص";
        return fetchedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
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
            if (favoritesOnly && !favSet.Contains(target.RegionId)) continue;
            if (country.Length > 0 && !string.Equals(target.Country, country, StringComparison.OrdinalIgnoreCase)) continue;
            if (term.Length > 0)
            {
                bool match = Contains(target.RegionId, term) || Contains(target.RegionName, term) ||
                             Contains(target.Country, term) || Contains(target.Server.Ip, term) ||
                             Contains(target.Server.Cn, term) ||
                             Contains(CountryDisplayName(target.Country), term) ||
                             Contains(CountryEnglishName(target.Country), term);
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

    public static string Ltr(string value) => "\u2066" + value + "\u2069";

    private static readonly Dictionary<string, string> CountryNames = new(StringComparer.OrdinalIgnoreCase)
    {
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
        ["BR"] = "برزیل",
        ["BY"] = "بلاروس",
        ["CA"] = "کانادا",
        ["CH"] = "سوییس",
        ["CL"] = "شیلی",
        ["CN"] = "چین",
        ["CO"] = "کلمبیا",
        ["CR"] = "کاستاریکا",
        ["CY"] = "قبرس",
        ["CZ"] = "چک",
        ["DE"] = "آلمان",
        ["DK"] = "دانمارک",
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
        ["GR"] = "یونان",
        ["GT"] = "گواتمالا",
        ["HK"] = "هنگ کنگ",
        ["HN"] = "هندوراس",
        ["HR"] = "کرواسی",
        ["HU"] = "مجارستان",
        ["ID"] = "اندونزی",
        ["IE"] = "ایرلند",
        ["IL"] = "اسراییل",
        ["IN"] = "هند",
        ["IQ"] = "عراق",
        ["IS"] = "ایسلند",
        ["IT"] = "ایتالیا",
        ["JO"] = "اردن",
        ["JP"] = "ژاپن",
        ["KE"] = "کنیا",
        ["KH"] = "کامبوج",
        ["KR"] = "کره جنوبی",
        ["KW"] = "کویت",
        ["KZ"] = "قزاقستان",
        ["LB"] = "لبنان",
        ["LI"] = "لیختن اشتاین",
        ["LT"] = "لیتوانی",
        ["LU"] = "لوکزامبورگ",
        ["LV"] = "لتونی",
        ["MA"] = "مراکش",
        ["MD"] = "مولداوی",
        ["MK"] = "مقدونیه",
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
        ["TW"] = "تایوان",
        ["UA"] = "اوکراین",
        ["US"] = "آمریکا",
        ["UY"] = "اوروگویه",
        ["UZ"] = "ازبکستان",
        ["VN"] = "ویتنام",
        ["ZA"] = "آفریقای جنوبی",
    };

    private static readonly Dictionary<string, string> EnglishNames = new(StringComparer.OrdinalIgnoreCase)
    {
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
        ["BR"] = "Brazil",
        ["BY"] = "Belarus",
        ["CA"] = "Canada",
        ["CH"] = "Switzerland",
        ["CL"] = "Chile",
        ["CN"] = "China",
        ["CO"] = "Colombia",
        ["CR"] = "Costa Rica",
        ["CY"] = "Cyprus",
        ["CZ"] = "Czech Republic",
        ["DE"] = "Germany",
        ["DK"] = "Denmark",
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
        ["GR"] = "Greece",
        ["GT"] = "Guatemala",
        ["HK"] = "Hong Kong",
        ["HN"] = "Honduras",
        ["HR"] = "Croatia",
        ["HU"] = "Hungary",
        ["ID"] = "Indonesia",
        ["IE"] = "Ireland",
        ["IL"] = "Israel",
        ["IN"] = "India",
        ["IQ"] = "Iraq",
        ["IS"] = "Iceland",
        ["IT"] = "Italy",
        ["JO"] = "Jordan",
        ["JP"] = "Japan",
        ["KE"] = "Kenya",
        ["KH"] = "Cambodia",
        ["KR"] = "South Korea",
        ["KW"] = "Kuwait",
        ["KZ"] = "Kazakhstan",
        ["LB"] = "Lebanon",
        ["LI"] = "Liechtenstein",
        ["LT"] = "Lithuania",
        ["LU"] = "Luxembourg",
        ["LV"] = "Latvia",
        ["MA"] = "Morocco",
        ["MD"] = "Moldova",
        ["MK"] = "North Macedonia",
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
        ["TW"] = "Taiwan",
        ["UA"] = "Ukraine",
        ["US"] = "United States",
        ["UY"] = "Uruguay",
        ["UZ"] = "Uzbekistan",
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

    public static bool ToggleFavorite(UiSettings settings, string regionId)
    {
        if (settings.Favorites is null) settings.Favorites = new List<string>();
        int idx = settings.Favorites.FindIndex(f => string.Equals(f, regionId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            settings.Favorites.RemoveAt(idx);
            return false;
        }
        settings.Favorites.Add(regionId);
        return true;
    }

    public static bool IsFavorite(UiSettings settings, string regionId)
    {
        return settings.Favorites.Any(f => string.Equals(f, regionId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Contains(string value, string term)
    {
        return value.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}
