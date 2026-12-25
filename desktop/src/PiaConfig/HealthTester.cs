using System.Diagnostics;
using System.IO;
using System.Net;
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
    private readonly object _portLock = new();
    private readonly HashSet<int> _usedPorts = new();

    public HealthTester(string? wireproxyPath = null, string? tempDir = null)
    {
        _wireproxyPath = string.IsNullOrWhiteSpace(wireproxyPath) ? Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe") : wireproxyPath!;
        _tempDir = string.IsNullOrWhiteSpace(tempDir) ? Path.Combine(AppPaths.DataDir, "health") : tempDir!;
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
        var creds = CredentialStore.Load();
        if (creds is null)
        {
            throw new PiaStepException("PC-1001", "not logged in; run login first");
        }
        string token = await PiaSession.GetTokenAsync(creds.Username, creds.Password, forceRefresh: false, ct);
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
                    var result = await TestOneAsync(current, token, ct);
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

    private async Task<HealthTestResult?> TestOneAsync(ServerTarget target, string token, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return null;
        Process? proc = null;
        string? confPath = null;
        int port = 0;
        try
        {
            var (privB64, pubB64) = X25519.GenerateKeyPair();
            using var piaRoot = PiaApi.LoadPiaRoot();
            var key = await PiaApi.AddAwgKeyAsync(target.Server, pubB64, token, piaRoot, ct);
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
        }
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
