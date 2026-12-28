namespace PiaConfig;

public sealed record MessageCenterEntry(DateTimeOffset TimeUtc, string Title, string Message, ToastTone Tone);

/// <summary>
/// Bounded in-memory message center matching the design "پیام ها" component. Every in-app toast
/// shown during the session is recorded here so the user can reopen it from the events page.
/// </summary>
public static class MessageCenter
{
    public const int MaxEntries = 50;
    private static readonly object Gate = new();
    private static readonly List<MessageCenterEntry> Entries = new();

    public static event EventHandler? Changed;

    public static int Count
    {
        get
        {
            lock (Gate) return Entries.Count;
        }
    }

    public static void Add(string? title, string? message, ToastTone tone)
    {
        string t = (title ?? "").Trim();
        string m = (message ?? "").Trim();
        if (t.Length == 0 && m.Length == 0) return;
        if (t.Length == 0) t = "PiaConfig";
        lock (Gate)
        {
            Entries.Insert(0, new MessageCenterEntry(DateTimeOffset.UtcNow, t, m, tone));
            while (Entries.Count > MaxEntries) Entries.RemoveAt(Entries.Count - 1);
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static IReadOnlyList<MessageCenterEntry> Snapshot()
    {
        lock (Gate) return Entries.ToList();
    }

    public static void Clear()
    {
        bool had;
        lock (Gate)
        {
            had = Entries.Count > 0;
            Entries.Clear();
        }
        if (had) Changed?.Invoke(null, EventArgs.Empty);
    }
}
