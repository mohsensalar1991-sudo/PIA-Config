using System.Globalization;
using System.Linq;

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
                             Contains(target.Server.Cn, term);
                if (!match) continue;
            }
            result.Add(target);
        }
        return result;
    }

    public sealed record CountryOption(string Code, string Label)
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
            .OrderBy(CountryDisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var code in codes)
        {
            list.Add(new CountryOption(code, CountryDisplayName(code)));
        }
        return list;
    }

    public static string CountryDisplayName(string code)
    {
        var key = (code ?? "").Trim().ToUpperInvariant();
        return CountryNames.TryGetValue(key, out var name) ? name : key;
    }

    public static string RegionDisplayName(ServerTarget target)
    {
        var name = (target.RegionName ?? "").Trim();
        if (name.Length == 0 || string.Equals(name, target.RegionId, StringComparison.OrdinalIgnoreCase)) return target.RegionId;
        return name;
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
