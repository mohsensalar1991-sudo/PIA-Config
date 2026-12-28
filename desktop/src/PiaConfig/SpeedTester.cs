using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace PiaConfig;

public sealed class SpeedTestProgress
{
    public string Phase { get; init; } = "";
    public string SourceHost { get; init; } = "";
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

/// <summary>On-demand download throughput + connection latency test through the connected tunnel or a local SOCKS5 proxy.</summary>
public sealed class SpeedTester
{
    public const long MinDownloadBytes = 1_000_000;
    public const long MaxDownloadBytes = 500_000_000;
    public const long DefaultDownloadBytes = 15_000_000;
    public static readonly long[] PresetDownloadBytes =
    {
        5_000_000,
        10_000_000,
        15_000_000,
        25_000_000,
    };
    private const long LargeFileThresholdBytes = 100_000_000;

    private readonly long _downloadBytes;
    private readonly int? _socks5ProxyPort;
    private readonly string _socks5ProxyHost;

    public SpeedTester(long downloadBytes = DefaultDownloadBytes, int? socks5ProxyPort = null, string socks5ProxyHost = "127.0.0.1")
    {
        _downloadBytes = ClampBytes(downloadBytes);
        _socks5ProxyPort = socks5ProxyPort;
        _socks5ProxyHost = string.IsNullOrWhiteSpace(socks5ProxyHost) ? "127.0.0.1" : socks5ProxyHost;
    }

    public static long ClampBytes(long bytes) => Math.Clamp(bytes, MinDownloadBytes, MaxDownloadBytes);

    /// <summary>
    /// Maps any stored speed-test size to the nearest preset in 5/10/15/25 MB.
    /// Legacy 20 MB maps to 15 MB and 50/100 MB map to 25 MB.
    /// </summary>
    public static long NormalizePresetBytes(long bytes)
    {
        if (bytes <= 0) return DefaultDownloadBytes;
        long best = PresetDownloadBytes[0];
        long bestDiff = Math.Abs(bytes - best);
        for (int i = 1; i < PresetDownloadBytes.Length; i++)
        {
            long candidate = PresetDownloadBytes[i];
            long diff = Math.Abs(bytes - candidate);
            if (diff < bestDiff)
            {
                best = candidate;
                bestDiff = diff;
            }
        }
        return best;
    }

    public static string FormatSizeMb(long bytes) =>
        (bytes / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture);

    public static bool TryParseSizeMb(string? text, out long bytes)
    {
        bytes = 0;
        var raw = (text ?? "").Trim();
        if (raw.Length == 0) return false;
        var normalized = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (c >= '۰' && c <= '۹') normalized.Append((char)('0' + (c - '۰')));
            else if (c >= '٠' && c <= '٩') normalized.Append((char)('0' + (c - '٠')));
            else if (c == '٫' || c == ',') normalized.Append('.');
            else normalized.Append(c);
        }
        if (!double.TryParse(normalized.ToString().Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mb)) return false;
        if (double.IsNaN(mb) || double.IsInfinity(mb) || mb < MinDownloadBytes / 1_000_000.0 || mb > MaxDownloadBytes / 1_000_000.0) return false;
        var parsed = (long)Math.Round(mb * 1_000_000.0);
        if (parsed < MinDownloadBytes || parsed > MaxDownloadBytes) return false;
        bytes = parsed;
        return true;
    }

    public static TimeSpan TimeoutForBytes(long bytes)
    {
        double mb = ClampBytes(bytes) / 1_000_000.0;
        return TimeSpan.FromSeconds(Math.Clamp(20.0 + mb * 1.5, 30.0, 300.0));
    }

    public static double ComputeMbps(long bytes, long elapsedMs)
    {
        if (bytes <= 0 || elapsedMs <= 0) return 0;
        return bytes * 8.0 / (elapsedMs / 1000.0) / 1_000_000.0;
    }

    public static IReadOnlyList<string> BuildDownloadUrls(long bytes)
    {
        var urls = new List<string>
        {
            "https://speed.cloudflare.com/__down?bytes=" + bytes.ToString(CultureInfo.InvariantCulture),
        };
        if (bytes > LargeFileThresholdBytes)
        {
            urls.Add("https://ash-speed.hetzner.com/1GB.bin");
            urls.Add("https://lil1-rbx.speedtest.network.ovh.net/files/1Gb.dat");
        }
        urls.Add("https://ash-speed.hetzner.com/100MB.bin");
        urls.Add("https://lil1-rbx.speedtest.network.ovh.net/files/100Mb.dat");
        return urls;
    }

    public async Task<SpeedTestResult> RunAsync(IProgress<SpeedTestProgress>? progress, CancellationToken ct)
    {
        var errors = new List<string>();
        var timeout = TimeoutForBytes(_downloadBytes);
        foreach (var url in BuildDownloadUrls(_downloadBytes))
        {
            if (ct.IsCancellationRequested) return new SpeedTestResult { Canceled = true, Error = "canceled" };
            using var sourceCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            sourceCts.CancelAfter(timeout);
            var attempt = await TryDownloadAsync(url, progress, sourceCts.Token, ct, timeout);
            if (attempt.Canceled) return attempt.Result!;
            if (attempt.Result != null) return attempt.Result;
            if (!string.IsNullOrEmpty(attempt.Error)) errors.Add(attempt.Error!);
        }
        return new SpeedTestResult
        {
            Ok = false,
            Error = errors.Count > 0 ? string.Join(" | ", errors) : "هیچ منبع تست سرعتی در دسترس نبود",
        };
    }

    private SocketsHttpHandler CreateHandler()
    {
        if (_socks5ProxyPort is int proxyPort)
        {
            var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = true,
                ConnectTimeout = TimeSpan.FromSeconds(12),
            };
            handler.ConnectCallback = (context, token) =>
                new ValueTask<Stream>(Socks5Http.ConnectViaSocks5Async(_socks5ProxyHost, proxyPort, context.DnsEndPoint.Host, context.DnsEndPoint.Port, token));
            return handler;
        }
        return HttpFactory.CreateHandler(useProxy: false, connectTimeoutMs: 12000, allowAutoRedirect: true);
    }

    private async Task<(SpeedTestResult? Result, string? Error, bool Canceled)> TryDownloadAsync(
        string url, IProgress<SpeedTestProgress>? progress, CancellationToken sourceToken, CancellationToken userToken, TimeSpan timeout)
    {
        string host = HostOf(url);
        try
        {
            using var handler = CreateHandler();
            handler.AutomaticDecompression = System.Net.DecompressionMethods.None;
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PiaConfig-Desktop/0.2 SpeedTest");
            progress?.Report(new SpeedTestProgress { Phase = "connect", SourceHost = host, TotalBytes = _downloadBytes });
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            var sw = Stopwatch.StartNew();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, sourceToken);
            long latency = sw.ElapsedMilliseconds;
            if (!response.IsSuccessStatusCode)
            {
                return (null, DescribeHttpStatus((int)response.StatusCode, host), false);
            }
            await using var stream = await response.Content.ReadAsStreamAsync(sourceToken);
            var buffer = new byte[64 * 1024];
            long total = 0;
            var transferSw = Stopwatch.StartNew();
            var reportSw = Stopwatch.StartNew();
            while (total < _downloadBytes)
            {
                int toRead = (int)Math.Min(buffer.Length, _downloadBytes - total);
                int n = await stream.ReadAsync(buffer.AsMemory(0, toRead), sourceToken);
                if (n <= 0) break;
                total += n;
                if (reportSw.ElapsedMilliseconds >= 150)
                {
                    reportSw.Restart();
                    progress?.Report(new SpeedTestProgress
                    {
                        Phase = "download",
                        SourceHost = host,
                        BytesRead = total,
                        TotalBytes = _downloadBytes,
                        Mbps = ComputeMbps(total, transferSw.ElapsedMilliseconds),
                    });
                }
            }
            sw.Stop();
            transferSw.Stop();
            if (total <= 0) return (null, "داده‌ای از " + host + " دریافت نشد", false);
            if (total < _downloadBytes)
            {
                return (null, "پایان زودرس فایل از " + host + ": " + FormatSizeMb(total) + " از " + FormatSizeMb(_downloadBytes) + " مگابایت", false);
            }
            long elapsed = Math.Max(1, transferSw.ElapsedMilliseconds);
            var result = new SpeedTestResult
            {
                Ok = true,
                BytesTransferred = total,
                ElapsedMs = elapsed,
                LatencyMs = latency,
                DownloadMbps = Math.Round(ComputeMbps(total, elapsed), 2),
            };
            progress?.Report(new SpeedTestProgress
            {
                Phase = "download",
                SourceHost = host,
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
            return (null, "timeout پس از " + timeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " ثانیه از " + host, false);
        }
        catch (HttpRequestException ex)
        {
            var detail = ex.InnerException?.Message ?? ex.Message;
            return (null, "خطای اتصال به " + host + ": " + detail, false);
        }
        catch (Exception ex)
        {
            return (null, "خطای " + ex.GetType().Name + " از " + host + ": " + ex.Message, false);
        }
    }

    public static string DescribeHttpStatus(int status, string host)
    {
        string suffix = status is 401 or 403 or 407 or 429 or 451 ? " (دسترسی منبع محدود شده)" : "";
        return "HTTP " + status.ToString(CultureInfo.InvariantCulture) + " از " + host + suffix;
    }

    private static string HostOf(string url)
    {
        try
        {
            return new Uri(url).Host;
        }
        catch
        {
            return url;
        }
    }
}
