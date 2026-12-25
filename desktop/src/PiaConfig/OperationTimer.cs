using System.Diagnostics;
using System.Globalization;

namespace PiaConfig;

/// <summary>Collects per-stage timings for a connect/disconnect operation without affecting behavior.</summary>
public sealed class OperationTimer
{
    private readonly Stopwatch _total = Stopwatch.StartNew();
    private readonly List<string> _stages = new();

    public long ElapsedMs => _total.ElapsedMilliseconds;

    public void Add(string stage, long elapsedMs)
    {
        lock (_stages)
        {
            _stages.Add(stage + "=" + Math.Max(0, elapsedMs).ToString(CultureInfo.InvariantCulture) + "ms");
        }
    }

    public T Measure<T>(string stage, Func<T> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            return action();
        }
        finally
        {
            Add(stage, sw.ElapsedMilliseconds);
        }
    }

    public void Measure(string stage, Action action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            action();
        }
        finally
        {
            Add(stage, sw.ElapsedMilliseconds);
        }
    }

    public async Task<T> MeasureAsync<T>(string stage, Func<Task<T>> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            return await action();
        }
        finally
        {
            Add(stage, sw.ElapsedMilliseconds);
        }
    }

    public async Task MeasureAsync(string stage, Func<Task> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await action();
        }
        finally
        {
            Add(stage, sw.ElapsedMilliseconds);
        }
    }

    public string Summary()
    {
        lock (_stages)
        {
            return "totalMs=" + ElapsedMs.ToString(CultureInfo.InvariantCulture) +
                   (_stages.Count > 0 ? " " + string.Join(" ", _stages) : "");
        }
    }
}
