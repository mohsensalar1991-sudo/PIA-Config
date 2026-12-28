namespace PiaConfig;

public sealed record MiniCardDefinition(string Key, string Title, double EstimatedHeight);

/// <summary>
/// Order, visibility and dynamic window height for the Mini Home cards. Default height stays
/// 744 (design v3); hiding a card lowers the height by that card's estimated height plus gap.
/// </summary>
public static class MiniCardLayout
{
    public const double DefaultCardsHeight = MiniHomeLayout.CardsHeight;
    public const double MinCardsHeight = 360;
    public const double CardGap = 7;

    public static readonly IReadOnlyList<MiniCardDefinition> Cards = new[]
    {
        new MiniCardDefinition("protection", "محافظت و نشت", 58),
        new MiniCardDefinition("selected", "سرور انتخاب شده", 96),
        new MiniCardDefinition("recent", "سرورهای اخیر", 62),
        new MiniCardDefinition("ip", "آدرس IP", 80),
        new MiniCardDefinition("usage", "مصرف", 112),
        new MiniCardDefinition("favorites", "علاقه مندی ها", 132),
    };

    public static IReadOnlyList<string> DefaultOrder => Cards.Select(c => c.Key).ToArray();

    public static string TitleFor(string? key)
    {
        string normalized = NormalizeKey(key);
        foreach (var card in Cards)
        {
            if (string.Equals(card.Key, normalized, StringComparison.OrdinalIgnoreCase)) return card.Title;
        }
        return "";
    }

    public static bool IsKnown(string? key)
    {
        string normalized = NormalizeKey(key);
        return Cards.Any(c => string.Equals(c.Key, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static List<string> NormalizeOrder(IEnumerable<string>? order)
    {
        var result = new List<string>();
        if (order is not null)
        {
            foreach (var item in order)
            {
                string key = NormalizeKey(item);
                if (key.Length == 0 || result.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                if (!IsKnown(key)) continue;
                result.Add(key.ToLowerInvariant());
            }
        }
        foreach (var card in Cards)
        {
            if (!result.Contains(card.Key, StringComparer.OrdinalIgnoreCase)) result.Add(card.Key);
        }
        return result;
    }

    public static List<string> NormalizeHidden(IEnumerable<string>? hidden)
    {
        var result = new List<string>();
        if (hidden is null) return result;
        foreach (var item in hidden)
        {
            string key = NormalizeKey(item);
            if (key.Length == 0 || !IsKnown(key)) continue;
            if (result.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
            result.Add(key.ToLowerInvariant());
        }
        return result;
    }

    public static bool IsVisible(string? key, IEnumerable<string>? hidden)
    {
        string normalized = NormalizeKey(key);
        if (normalized.Length == 0) return true;
        return !NormalizeHidden(hidden).Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    public static double ComputeCardsHeight(IEnumerable<string>? hidden)
    {
        var hiddenSet = new HashSet<string>(NormalizeHidden(hidden), StringComparer.OrdinalIgnoreCase);
        if (hiddenSet.Count == 0) return DefaultCardsHeight;
        double height = DefaultCardsHeight;
        foreach (var card in Cards)
        {
            if (!hiddenSet.Contains(card.Key)) continue;
            height -= card.EstimatedHeight + CardGap;
        }
        return Math.Max(MinCardsHeight, height);
    }

    public static List<string> Move(string? key, int delta, IEnumerable<string>? order = null)
    {
        var list = NormalizeOrder(order);
        string normalized = NormalizeKey(key);
        int index = list.FindIndex(k => string.Equals(k, normalized, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return list;
        int target = index + Math.Sign(delta);
        if (delta == 0 || target < 0 || target >= list.Count) return list;
        (list[index], list[target]) = (list[target], list[index]);
        return list;
    }

    private static string NormalizeKey(string? key)
    {
        return (key ?? "").Trim();
    }
}
