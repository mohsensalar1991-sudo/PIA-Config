using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace PiaConfig;

public sealed class TunnelStats
{
    public bool Available { get; init; }
    public DateTimeOffset? LastHandshakeUtc { get; init; }
    public long RxBytes { get; init; }
    public long TxBytes { get; init; }
    public string Error { get; init; } = "";
}

/// <summary>Reads peer statistics from the AmneziaWG tunnel.dll UAPI named pipe.</summary>
public static class TunnelStatsReader
{
    public static string PipePathFor(string tunnelName) =>
        @"ProtectedPrefix\Administrators\AmneziaWG\" + (tunnelName ?? "").Trim();

    public static TunnelStats Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new TunnelStats { Available = false, Error = "empty UAPI response" };
        long rx = 0;
        long tx = 0;
        long lastSec = 0;
        long lastNsec = 0;
        long bestSec = 0;
        long bestNsec = 0;
        bool sawStats = false;
        int errno = 0;
        foreach (var rawLine in text.Replace("\r", "").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;
            int sep = line.IndexOf('=');
            if (sep <= 0) continue;
            string key = line.Substring(0, sep).Trim();
            string value = line.Substring(sep + 1).Trim();
            switch (key)
            {
                case "errno":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out errno);
                    break;
                case "rx_bytes":
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rxPart))
                    {
                        rx += Math.Max(0, rxPart);
                        sawStats = true;
                    }
                    break;
                case "tx_bytes":
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var txPart))
                    {
                        tx += Math.Max(0, txPart);
                        sawStats = true;
                    }
                    break;
                case "last_handshake_time_sec":
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sec)) lastSec = sec;
                    break;
                case "last_handshake_time_nsec":
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var nsec))
                    {
                        lastNsec = nsec;
                        if (lastSec > 0 && (lastSec > bestSec || (lastSec == bestSec && lastNsec > bestNsec)))
                        {
                            bestSec = lastSec;
                            bestNsec = lastNsec;
                        }
                    }
                    break;
            }
        }
        if (errno != 0)
        {
            return new TunnelStats { Available = false, Error = "UAPI errno " + errno.ToString(CultureInfo.InvariantCulture) };
        }
        if (!sawStats)
        {
            return new TunnelStats { Available = false, Error = "UAPI response had no peer statistics" };
        }
        DateTimeOffset? handshake = null;
        if (bestSec > 0)
        {
            try
            {
                long subSecondTicks = Math.Clamp(bestNsec / 100, 0, TimeSpan.TicksPerSecond - 1);
                handshake = DateTimeOffset.FromUnixTimeSeconds(bestSec).AddTicks(subSecondTicks);
            }
            catch
            {
                handshake = null;
            }
        }
        return new TunnelStats
        {
            Available = true,
            LastHandshakeUtc = handshake,
            RxBytes = rx,
            TxBytes = tx,
        };
    }

    public static async Task<TunnelStats> QueryAsync(string tunnelName = ServiceManager.TunnelName, int timeoutMs = 1200, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(tunnelName)) return new TunnelStats { Available = false, Error = "tunnel name is empty" };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Math.Max(200, timeoutMs));
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipePathFor(tunnelName), PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(cts.Token);
            var request = Encoding.ASCII.GetBytes("get=1\n\n");
            await pipe.WriteAsync(request, cts.Token);
            await pipe.FlushAsync(cts.Token);
            var buffer = new byte[4096];
            var sb = new StringBuilder();
            while (sb.Length < 65536)
            {
                int n = await pipe.ReadAsync(buffer.AsMemory(0, buffer.Length), cts.Token);
                if (n <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
                if (sb.ToString().Contains("\n\n", StringComparison.Ordinal)) break;
            }
            return Parse(sb.ToString());
        }
        catch (OperationCanceledException)
        {
            return new TunnelStats { Available = false, Error = ct.IsCancellationRequested ? "canceled" : "timeout" };
        }
        catch (Exception ex)
        {
            return new TunnelStats { Available = false, Error = ex.GetType().Name + ": " + ex.Message };
        }
    }
}
