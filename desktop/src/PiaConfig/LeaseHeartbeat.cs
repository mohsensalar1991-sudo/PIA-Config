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
    private readonly Timer _timer;
    private int _inFlight;
    private int _monitorInFlight;
    private long _lastMonitorWriteTicks;
    private volatile bool _disposed;

    public string ConnectionId => _connectionId;

    public LeaseHeartbeat(string connectionId)
    {
        _connectionId = connectionId ?? "";
        _timer = new Timer(_ => OnProcessTick(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        if (_disposed) return;
        _timer.Change(0, PeriodMs);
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
            });
        }
        catch
        {
        }
        finally
        {
            Interlocked.Exchange(ref _inFlight, 0);
        }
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
                }, timeoutMs: 500);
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
