using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace PiaConfig;

public sealed class HealthTestResult
{
    public ServerTarget Target { get; init; } = new();
    public bool Healthy { get; init; }
    public long LatencyMs { get; init; }
    public string Error { get; init; } = "";
}

public sealed class HealthProgress
{
    public int Completed { get; init; }
    public int Total { get; init; }
    public int HealthyCount { get; init; }
    public int FailedCount { get; init; }
    public HealthTestResult? Result { get; init; }
}

/// <summary>
/// Tests AWG servers through a per-test userspace wireproxy-awg process (no system route/DNS changes).
/// Handshake and in-tunnel HTTP latency are measured via the SOCKS5 proxy.
/// </summary>
public sealed class HealthTester
{
    private readonly string _wireproxyPath;
    private readonly string _tempDir;
    private readonly TemporaryRouteManager _routeManager;
    private readonly Func<QuickStatus> _connectedStatus;
    private readonly Func<CancellationToken, Task<string>>? _tokenProvider;
    private readonly Func<ServerTarget, string, CancellationToken, Task<AwgKeyResponse>>? _addKeyProvider;
    private readonly object _portLock = new();
    private readonly HashSet<int> _usedPorts = new();
    private static readonly string[] InTunnelProbeUrls = { "http://example.com/", "http://neverssl.com/" };

    public HealthTester(string? wireproxyPath = null, string? tempDir = null)
        : this(wireproxyPath, tempDir, null, null, null, null)
    {
    }

    internal HealthTester(
        string? wireproxyPath,
        string? tempDir,
        TemporaryRouteManager? routeManager,
        Func<QuickStatus>? connectedStatus,
        Func<CancellationToken, Task<string>>? tokenProvider,
        Func<ServerTarget, string, CancellationToken, Task<AwgKeyResponse>>? addKeyProvider)
    {
        _wireproxyPath = string.IsNullOrWhiteSpace(wireproxyPath) ? Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe") : wireproxyPath!;
        _tempDir = string.IsNullOrWhiteSpace(tempDir) ? Path.Combine(AppPaths.DataDir, "health") : tempDir!;
        _routeManager = routeManager ?? new TemporaryRouteManager();
        _connectedStatus = connectedStatus ?? (() => new ConnectionManager().GetQuickStatus());
        _tokenProvider = tokenProvider;
        _addKeyProvider = addKeyProvider;
    }

    /// <summary>Removes temporary configs (which contain generated private keys) left behind by a crash.</summary>
    public static void CleanupStaleTempFiles(string? tempDir = null)
    {
        try
        {
            var dir = string.IsNullOrWhiteSpace(tempDir) ? Path.Combine(AppPaths.DataDir, "health") : tempDir!;
            if (!Directory.Exists(dir)) return;
            foreach (var pattern in new[] { "health-*.conf", "speed-*.conf" })
            {
                foreach (var file in Directory.GetFiles(dir, pattern))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch
        {
        }
    }

    public async Task<List<HealthTestResult>> RunAsync(
        IReadOnlyList<ServerTarget> targets,
        IProgress<HealthProgress>? progress,
        CancellationToken ct,
        int concurrency = 4)
    {
        if (!File.Exists(_wireproxyPath))
        {
            throw new PiaStepException("PC-6001", "wireproxy-awg.exe was not found next to the application");
        }
        string token;
        if (_tokenProvider is not null)
        {
            token = await _tokenProvider(ct);
        }
        else
        {
            var creds = CredentialStore.Load();
            if (creds is null)
            {
                throw new PiaStepException("PC-1001", "not logged in; run login first");
            }
            token = await PiaSession.GetTokenAsync(creds.Username, creds.Password, forceRefresh: false, ct);
        }
        var connectedStatus = _connectedStatus();
        bool tunnelConnected = connectedStatus is not null && connectedStatus.Connected;
        bool hasOutsideTargets = tunnelConnected &&
            targets.Any(t => !MainLogic.MatchesConnectedServer(t, connectedStatus!));
        if (hasOutsideTargets) _routeManager.EnsureGatewayAvailable();
        AppPaths.EnsureDataDir();
        CleanupStaleTempFiles(_tempDir);
        Directory.CreateDirectory(_tempDir);
        AppPaths.RestrictAcl(_tempDir, directory: true);

        var results = new List<HealthTestResult>();
        int completed = 0;
        int healthy = 0;
        int failed = 0;
        int total = targets.Count;

        void Record(HealthTestResult result)
        {
            lock (results)
            {
                results.Add(result);
            }
            if (result.Healthy) Interlocked.Increment(ref healthy);
            else Interlocked.Increment(ref failed);
            int done = Interlocked.Increment(ref completed);
            progress?.Report(new HealthProgress
            {
                Completed = done,
                Total = total,
                HealthyCount = Volatile.Read(ref healthy),
                FailedCount = Volatile.Read(ref failed),
                Result = result,
            });
        }

        using var sem = new SemaphoreSlim(Math.Max(1, concurrency));
        var tasks = new List<Task>();
        foreach (var target in targets)
        {
            var current = target;
            tasks.Add(Task.Run(async () =>
            {
                bool acquired = false;
                try
                {
                    await sem.WaitAsync(ct);
                    acquired = true;
                    if (ct.IsCancellationRequested) return;
                    var result = await TestOneAsync(current, token, ct, connectedStatus);
                    if (result != null) Record(result);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Record(new HealthTestResult
                    {
                        Target = current,
                        Healthy = false,
                        Error = ex is PiaStepException p ? p.Code + ": " + p.Message : ex.GetType().Name + ": " + ex.Message,
                    });
                }
                finally
                {
                    if (acquired) sem.Release();
                }
            }));
        }
        await Task.WhenAll(tasks);
        lock (results)
        {
            return results.ToList();
        }
    }

    private async Task<HealthTestResult?> TestOneAsync(
        ServerTarget target, string token, CancellationToken ct, QuickStatus? connectedStatus)
    {
        if (ct.IsCancellationRequested) return null;
        if (connectedStatus is not null && connectedStatus.Connected &&
            MainLogic.MatchesConnectedServer(target, connectedStatus))
        {
            return await TestConnectedServerInTunnelAsync(target, ct);
        }
        bool needsTemporaryRoute = ShouldUseTemporaryRoute(connectedStatus, target);
        Process? proc = null;
        string? confPath = null;
        int port = 0;
        TemporaryRouteHandle? routeHandle = null;
        try
        {
            if (needsTemporaryRoute)
            {
                routeHandle = _routeManager.Acquire(target.Server.Ip);
            }
            var (privB64, pubB64) = X25519.GenerateKeyPair();
            AwgKeyResponse key;
            if (_addKeyProvider is not null)
            {
                key = await _addKeyProvider(target, pubB64, ct);
            }
            else
            {
                using var piaRoot = PiaApi.LoadPiaRoot();
                key = await PiaApi.AddAwgKeyAsync(target.Server, pubB64, token, piaRoot, ct);
            }
            port = AllocatePort();
            var built = ConfigBuilder.BuildWireproxy(key, privB64, port);
            confPath = Path.Combine(_tempDir, "health-" + Guid.NewGuid().ToString("N") + ".conf");
            await File.WriteAllTextAsync(confPath, built.Text, new UTF8Encoding(false), ct);

            var psi = new ProcessStartInfo(_wireproxyPath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(confPath);
            psi.ArgumentList.Add("-s");
            proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, _) => { };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var readyDeadline = DateTime.UtcNow.AddSeconds(5);
            bool ready = false;
            while (DateTime.UtcNow < readyDeadline)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited) break;
                try
                {
                    using var probeTcp = new TcpClient();
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(400);
                    await probeTcp.ConnectAsync("127.0.0.1", port, connectCts.Token);
                    ready = true;
                    break;
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                }
                catch (SocketException)
                {
                }
                await Task.Delay(150, ct);
            }
            if (!ready)
            {
                return new HealthTestResult { Target = target, Healthy = false, Error = "PC-6002: wireproxy did not start" };
            }

            var probe = await Socks5Http.ProbeAsync("127.0.0.1", port, "example.com", 80, "/", 7000, ct);
            if (ct.IsCancellationRequested) return null;
            if (probe.Ok)
            {
                return new HealthTestResult { Target = target, Healthy = true, LatencyMs = probe.ElapsedMs };
            }
            return new HealthTestResult { Target = target, Healthy = false, LatencyMs = probe.ElapsedMs, Error = "PC-6003: " + probe.Error };
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (PiaStepException ex)
        {
            return new HealthTestResult { Target = target, Healthy = false, Error = ex.Code + ": " + ex.Message };
        }
        catch (Exception ex)
        {
            return new HealthTestResult { Target = target, Healthy = false, Error = ex.GetType().Name + ": " + ex.Message };
        }
        finally
        {
            if (proc != null)
            {
                try
                {
                    if (!proc.HasExited) proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                }
                catch
                {
                }
                try { proc.Dispose(); } catch { }
            }
            if (confPath != null)
            {
                for (int i = 0; i < 5; i++)
                {
                    try
                    {
                        if (File.Exists(confPath)) File.Delete(confPath);
                        break;
                    }
                    catch
                    {
                        await Task.Delay(100);
                    }
                }
            }
            if (port > 0) ReleasePort(port);
            if (routeHandle is not null)
            {
                try { routeHandle.Dispose(); } catch { }
            }
        }
    }

    internal static bool ShouldUseTemporaryRoute(QuickStatus? status, ServerTarget target)
    {
        return status is not null && status.Connected && !MainLogic.MatchesConnectedServer(target, status);
    }

    private static async Task<HealthTestResult?> TestConnectedServerInTunnelAsync(ServerTarget target, CancellationToken ct)
    {
        string lastError = "no HTTP probe URL";
        long elapsedMs = 0;
        foreach (var url in InTunnelProbeUrls)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            probeCts.CancelAfter(7000);
            try
            {
                using var handler = HttpFactory.CreateHandler(useProxy: false, connectTimeoutMs: 7000, allowAutoRedirect: false);
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("PiaConfig-Desktop/0.2 Health");
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, probeCts.Token);
                elapsedMs = sw.ElapsedMilliseconds;
                int code = (int)response.StatusCode;
                if (code >= 200 && code < 400)
                {
                    return new HealthTestResult { Target = target, Healthy = true, LatencyMs = elapsedMs };
                }
                lastError = "HTTP " + code.ToString(CultureInfo.InvariantCulture);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                elapsedMs = sw.ElapsedMilliseconds;
                lastError = ex.GetType().Name + ": " + ex.Message;
            }
        }
        return new HealthTestResult
        {
            Target = target,
            Healthy = false,
            LatencyMs = elapsedMs,
            Error = "PC-6003: " + lastError,
        };
    }

    private int AllocatePort()
    {
        lock (_portLock)
        {
            for (int attempt = 0; attempt < 100; attempt++)
            {
                int port = Random.Shared.Next(20000, 60000);
                if (_usedPorts.Contains(port)) continue;
                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, port);
                    listener.Start();
                    listener.Stop();
                    _usedPorts.Add(port);
                    return port;
                }
                catch (SocketException)
                {
                }
            }
            throw new PiaStepException("PC-6004", "no free local port for the health-test proxy");
        }
    }

    private void ReleasePort(int port)
    {
        lock (_portLock)
        {
            _usedPorts.Remove(port);
        }
    }
}
