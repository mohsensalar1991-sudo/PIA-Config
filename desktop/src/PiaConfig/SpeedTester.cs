using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace PiaConfig;

public sealed class SpeedTestProgress
{
    public string Phase { get; init; } = "";
    public long BytesRead { get; init; }
    public long TotalBytes { get; init; }
    public double Mbps { get; init; }
}

public sealed class SpeedTestResult
{
    public bool Ok { get; init; }
    public bool Canceled { get; init; }
    public double DownloadMbps { get; init; }
    public long BytesTransferred { get; init; }
    public long LatencyMs { get; init; }
    public long ElapsedMs { get; init; }
    public string Error { get; init; } = "";
}

/// <summary>On-demand download throughput + connection latency test through the currently connected tunnel.</summary>
public sealed class SpeedTester
{
    public const long DefaultDownloadBytes = 10_000_000;

    private readonly long _downloadBytes;

    public SpeedTester(long downloadBytes = DefaultDownloadBytes)
    {
        _downloadBytes = Math.Clamp(downloadBytes, 100_000, 100_000_000);
    }

    public static double ComputeMbps(long bytes, long elapsedMs)
    {
        if (bytes <= 0 || elapsedMs <= 0) return 0;
        return bytes * 8.0 / (elapsedMs / 1000.0) / 1_000_000.0;
    }

    public static IReadOnlyList<string> BuildDownloadUrls(long bytes)
    {
        return new[]
        {
            "https://speed.cloudflare.com/__down?bytes=" + bytes.ToString(CultureInfo.InvariantCulture),
            "https://proof.ovh.net/files/10Mb.dat",
            "https://ash-speed.hetzner.com/10MB.bin",
        };
    }

    public async Task<SpeedTestResult> RunAsync(IProgress<SpeedTestProgress>? progress, CancellationToken ct)
    {
        var errors = new List<string>();
        using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        overallCts.CancelAfter(TimeSpan.FromSeconds(90));
        foreach (var url in BuildDownloadUrls(_downloadBytes))
        {
            if (ct.IsCancellationRequested) return new SpeedTestResult { Canceled = true, Error = "canceled" };
            var attempt = await TryDownloadAsync(url, progress, overallCts.Token, ct);
            if (attempt.Canceled) return attempt.Result!;
            if (attempt.Result != null) return attempt.Result;
            if (!string.IsNullOrEmpty(attempt.Error)) errors.Add(attempt.Error!);
            if (overallCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                errors.Add("overall timeout");
                break;
            }
        }
        return new SpeedTestResult { Ok = false, Error = string.Join("; ", errors) };
    }

    private async Task<(SpeedTestResult? Result, string? Error, bool Canceled)> TryDownloadAsync(
        string url, IProgress<SpeedTestProgress>? progress, CancellationToken overallToken, CancellationToken userToken)
    {
        try
        {
            using var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(10),
                AutomaticDecompression = DecompressionMethods.None,
            };
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PiaConfig-Desktop/0.2 SpeedTest");
            progress?.Report(new SpeedTestProgress { Phase = "connect", TotalBytes = _downloadBytes });
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            var sw = Stopwatch.StartNew();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, overallToken);
            long latency = sw.ElapsedMilliseconds;
            if (!response.IsSuccessStatusCode)
            {
                return (null, "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + " from " + new Uri(url).Host, false);
            }
            await using var stream = await response.Content.ReadAsStreamAsync(overallToken);
            var buffer = new byte[64 * 1024];
            long total = 0;
            var reportSw = Stopwatch.StartNew();
            while (total < _downloadBytes)
            {
                int toRead = (int)Math.Min(buffer.Length, _downloadBytes - total);
                int n = await stream.ReadAsync(buffer.AsMemory(0, toRead), overallToken);
                if (n <= 0) break;
                total += n;
                if (reportSw.ElapsedMilliseconds >= 150)
                {
                    reportSw.Restart();
                    progress?.Report(new SpeedTestProgress
                    {
                        Phase = "download",
                        BytesRead = total,
                        TotalBytes = _downloadBytes,
                        Mbps = ComputeMbps(total, sw.ElapsedMilliseconds),
                    });
                }
            }
            sw.Stop();
            if (total <= 0) return (null, "no data from " + new Uri(url).Host, false);
            var result = new SpeedTestResult
            {
                Ok = true,
                BytesTransferred = total,
                ElapsedMs = sw.ElapsedMilliseconds,
                LatencyMs = latency,
                DownloadMbps = Math.Round(ComputeMbps(total, sw.ElapsedMilliseconds), 2),
            };
            progress?.Report(new SpeedTestProgress
            {
                Phase = "download",
                BytesRead = total,
                TotalBytes = _downloadBytes,
                Mbps = result.DownloadMbps,
            });
            return (result, null, false);
        }
        catch (OperationCanceledException)
        {
            if (userToken.IsCancellationRequested)
            {
                return (new SpeedTestResult { Canceled = true, Error = "canceled" }, null, true);
            }
            return (null, "timeout", false);
        }
        catch (Exception ex)
        {
            return (null, ex.GetType().Name + ": " + ex.Message, false);
        }
    }
}
