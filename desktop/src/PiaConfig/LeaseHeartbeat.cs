using System.Threading;

namespace PiaConfig;

/// <summary>
/// Background process heartbeat (every 10 seconds) independent of the UI message loop.
/// Only updates processHeartbeatUtc for the matching connectionId; never changes ownership mode.
/// </summary>
public sealed class LeaseHeartbeat : IDisposable
{
    public const int PeriodMs = 10000;

    private readonly string _connectionId;
    private readonly string? _leasePath;
    private readonly int _periodMs;
    private readonly Timer _timer;
    private int _inFlight;
    private int _monitorInFlight;
    private long _lastMonitorWriteTicks;
    private long _lastMutexErrorLogTicks;
    private volatile bool _disposed;

    public string ConnectionId => _connectionId;

    public LeaseHeartbeat(string connectionId) : this(connectionId, null, PeriodMs)
    {
    }

    public LeaseHeartbeat(string connectionId, string? leasePath, int periodMs = PeriodMs)
    {
        _connectionId = connectionId ?? "";
        _leasePath = leasePath;
        _periodMs = Math.Max(1, periodMs);
        _timer = new Timer(_ => OnProcessTick(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        if (_disposed) return;
        _timer.Change(0, _periodMs);
    }

    private void OnProcessTick()
    {
        if (_disposed) return;
        if (Interlocked.Exchange(ref _inFlight, 1) == 1) return;
        try
        {
            LeaseStore.Update(lease =>
            {
                if (!string.Equals(lease.ConnectionId, _connectionId, StringComparison.OrdinalIgnoreCase)) return false;
                var now = LeaseStore.NowIso();
                lease.ProcessHeartbeatUtc = now;
                lease.UpdatedAtUtc = now;
                return true;
            }, _leasePath, 1500, out var updateError);
            LogMutexUpdateError("process heartbeat", updateError);
        }
        catch
        {
        }
        finally
        {
            Interlocked.Exchange(ref _inFlight, 0);
        }
    }

    private void LogMutexUpdateError(string context, string? error)
    {
        if (string.IsNullOrEmpty(error)) return;
        long nowTicks = Environment.TickCount64;
        long last = Interlocked.Read(ref _lastMutexErrorLogTicks);
        if (last != 0 && nowTicks - last < 60000) return;
        if (Interlocked.CompareExchange(ref _lastMutexErrorLogTicks, nowTicks, last) != last) return;
        AppLog.Warn("PC-8206", "lease heartbeat " + context + " update failed: " + error);
    }

    /// <summary>Updates monitorHeartbeatUtc throttled (called from the tray tunnel monitor tick).</summary>
    public void TouchMonitor()
    {
        if (_disposed) return;
        long nowTicks = Environment.TickCount64;
        long last = Interlocked.Read(ref _lastMonitorWriteTicks);
        if (last != 0 && nowTicks - last < 5000) return;
        if (Interlocked.Exchange(ref _monitorInFlight, 1) == 1) return;
        Interlocked.Exchange(ref _lastMonitorWriteTicks, nowTicks);
        _ = Task.Run(() =>
        {
            try
            {
                LeaseStore.Update(lease =>
                {
                    if (!string.Equals(lease.ConnectionId, _connectionId, StringComparison.OrdinalIgnoreCase)) return false;
                    var now = LeaseStore.NowIso();
                    lease.MonitorHeartbeatUtc = now;
                    lease.UpdatedAtUtc = now;
                    return true;
                }, _leasePath, 500, out var monitorUpdateError);
                LogMutexUpdateError("monitor heartbeat", monitorUpdateError);
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _monitorInFlight, 0);
            }
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
        var deadline = Environment.TickCount64 + 2000;
        while (Interlocked.CompareExchange(ref _inFlight, 0, 0) == 1 && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(20);
        }
        try { _timer.Dispose(); } catch { }
    }
}
