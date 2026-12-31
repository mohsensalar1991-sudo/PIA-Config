using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PiaConfig;

/// <summary>
/// Runs a speed test through a per-test userspace wireproxy-awg process so another server can be
/// measured without changing the system routes/DNS or disconnecting the current tunnel.
/// </summary>
public sealed class WireproxySpeedTester
{
    private readonly string _wireproxyPath;
    private readonly string _tempDir;
    private readonly long _downloadBytes;
    private readonly TemporaryRouteManager _routeManager;
    private readonly Func<QuickStatus> _connectedStatus;
    private readonly Func<CancellationToken, Task<string>>? _tokenProvider;
    private readonly Func<ServerTarget, string, CancellationToken, Task<AwgKeyResponse>>? _addKeyProvider;
    private readonly object _portLock = new();
    private readonly HashSet<int> _usedPorts = new();

    public WireproxySpeedTester(long downloadBytes, string? wireproxyPath = null, string? tempDir = null)
        : this(downloadBytes, wireproxyPath, tempDir, null, null, null, null)
    {
    }

    internal WireproxySpeedTester(
        long downloadBytes,
        string? wireproxyPath,
        string? tempDir,
        TemporaryRouteManager? routeManager,
        Func<QuickStatus>? connectedStatus,
        Func<CancellationToken, Task<string>>? tokenProvider,
        Func<ServerTarget, string, CancellationToken, Task<AwgKeyResponse>>? addKeyProvider)
    {
        _downloadBytes = SpeedTester.ClampBytes(downloadBytes);
        _wireproxyPath = string.IsNullOrWhiteSpace(wireproxyPath) ? Path.Combine(AppPaths.BaseDir, "wireproxy-awg.exe") : wireproxyPath!;
        _tempDir = string.IsNullOrWhiteSpace(tempDir) ? Path.Combine(AppPaths.DataDir, "health") : tempDir!;
        _routeManager = routeManager ?? new TemporaryRouteManager();
        _connectedStatus = connectedStatus ?? (() => new ConnectionManager().GetQuickStatus());
        _tokenProvider = tokenProvider;
        _addKeyProvider = addKeyProvider;
    }

    public async Task<SpeedTestResult> RunAsync(ServerTarget target, IProgress<SpeedTestProgress>? progress, CancellationToken ct)
    {
        if (!File.Exists(_wireproxyPath))
        {
            return new SpeedTestResult { Ok = false, Error = "PC-6001: wireproxy-awg.exe was not found next to the application" };
        }
        Credentials? creds = null;
        if (_tokenProvider is null)
        {
            creds = CredentialStore.Load();
            if (creds is null)
            {
                return new SpeedTestResult { Ok = false, Error = "PC-1001: not logged in; run login first" };
            }
        }
        Process? proc = null;
        string? confPath = null;
        int port = 0;
        TemporaryRouteHandle? routeHandle = null;
        try
        {
            string token;
            try
            {
                token = _tokenProvider is not null
                    ? await _tokenProvider(ct)
                    : await PiaSession.GetTokenAsync(creds!.Username, creds.Password, forceRefresh: false, ct);
            }
            catch (PiaStepException ex)
            {
                return new SpeedTestResult { Ok = false, Error = ex.Code + ": " + ex.Message };
            }
            var connectedStatus = _connectedStatus();
            if (connectedStatus is not null && connectedStatus.Connected &&
                MainLogic.MatchesConnectedServer(target, connectedStatus))
            {
                return await new SpeedTester(_downloadBytes).RunAsync(progress, ct);
            }
            bool needsTemporaryRoute = HealthTester.ShouldUseTemporaryRoute(connectedStatus, target);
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
            AppPaths.EnsureDataDir();
            HealthTester.CleanupStaleTempFiles(_tempDir);
            Directory.CreateDirectory(_tempDir);
            AppPaths.RestrictAcl(_tempDir, directory: true);
            confPath = Path.Combine(_tempDir, "speed-" + Guid.NewGuid().ToString("N") + ".conf");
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
                return new SpeedTestResult { Ok = false, Error = "PC-6002: wireproxy did not start" };
            }

            progress?.Report(new SpeedTestProgress { Phase = "connect", TotalBytes = _downloadBytes });
            var latencyProbe = await Socks5Http.ProbeAsync("127.0.0.1", port, "example.com", 80, "/", 7000, ct);
            if (ct.IsCancellationRequested) return new SpeedTestResult { Canceled = true, Error = "canceled" };
            if (!latencyProbe.Ok)
            {
                return new SpeedTestResult { Ok = false, LatencyMs = latencyProbe.ElapsedMs, Error = "PC-6003: " + latencyProbe.Error };
            }
            var tester = new SpeedTester(_downloadBytes, socks5ProxyPort: port);
            var download = await tester.RunAsync(progress, ct);
            if (download.Canceled) return download;
            if (!download.Ok)
            {
                return new SpeedTestResult
                {
                    Ok = false,
                    LatencyMs = latencyProbe.ElapsedMs,
                    Error = download.Error,
                };
            }
            return new SpeedTestResult
            {
                Ok = true,
                DownloadMbps = download.DownloadMbps,
                BytesTransferred = download.BytesTransferred,
                ElapsedMs = download.ElapsedMs,
                LatencyMs = latencyProbe.ElapsedMs,
            };
        }
        catch (OperationCanceledException)
        {
            return ct.IsCancellationRequested
                ? new SpeedTestResult { Canceled = true, Error = "canceled" }
                : new SpeedTestResult { Ok = false, Error = "timeout" };
        }
        catch (PiaStepException ex)
        {
            return new SpeedTestResult { Ok = false, Error = ex.Code + ": " + ex.Message };
        }
        catch (Exception ex)
        {
            return new SpeedTestResult { Ok = false, Error = ex.GetType().Name + ": " + ex.Message };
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
            throw new PiaStepException("PC-6004", "no free local port for the speed-test proxy");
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
