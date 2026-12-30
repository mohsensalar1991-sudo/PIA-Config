using System.Diagnostics;

namespace PiaConfig;

/// <summary>
/// Records one-shot startup phase durations for the PC-8300 timing log. Marks are only kept for
/// the first launch so repeated window construction later in the process does not grow the list.
/// </summary>
internal static class StartupTiming
{
    private static readonly Stopwatch Clock = new();
    private static readonly List<string> Marks = new();
    private static long _lastMs;
    private static bool _done;

    public static void Reset()
    {
        Clock.Restart();
        Marks.Clear();
        _lastMs = 0;
        _done = false;
    }

    public static void Mark(string name)
    {
        if (_done || Marks.Count >= 64) return;
        long now = Clock.ElapsedMilliseconds;
        Marks.Add(name + "=" + (now - _lastMs) + "ms");
        _lastMs = now;
    }

    public static string Summary()
    {
        _done = true;
        if (!Clock.IsRunning) return "totalMs=0";
        return string.Join(" ", Marks) + " totalMs=" + Clock.ElapsedMilliseconds;
    }
}
