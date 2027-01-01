using System.Diagnostics;
using System.Globalization;
using System.IO;

using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class DisconnectResult
{
    public bool Fully { get; set; }
    public bool HadAnything { get; set; }
    public bool StateExisted { get; set; }
    public bool ServiceGone { get; set; }
    public bool AdapterGone { get; set; }
    public bool RoutesOk { get; set; }
    public bool DnsOk { get; set; }
    public bool? IpOk { get; set; }
    public bool StateCaptured { get; set; } = true;
    public bool StateFileCorrupt { get; set; }
    public bool StateStructurallyInvalid { get; set; }
    public string StateInvalidReason { get; set; } = "";
    public string QuarantinedStateFile { get; set; } = "";
    public bool ResourceOnlyCleanup { get; set; }
    public bool LeaseInvalid { get; set; }
    public string LeaseInvalidReason { get; set; } = "";
    public string QuarantinedLeaseFile { get; set; } = "";
    public bool LeaseEndpointMetadataUsed { get; set; }
    public bool LeaseCleanupComplete { get; set; }
    public List<string> Notes { get; set; } = new();
}

public sealed class QuickStatus
{
    public bool ServiceExists { get; set; }
    public bool ServiceRunning { get; set; }
    public bool Connected { get; set; }
    public bool StateExists { get; set; }
    public bool LeaseExists { get; set; }
    public string Region { get; set; } = "";
    public string ServerIp { get; set; } = "";
    public string ServerCn { get; set; } = "";
    public string ExitIp { get; set; } = "";
    public string StateStatus { get; set; } = "";
    public DateTimeOffset? StartedAtUtc { get; set; }
}

public sealed class ConnectionManager
{
    private enum AttemptOutcome { Connected, Retry, Abort, Cancelled }

    private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly SemaphoreSlim OperationGate = new(1, 1);
    private sealed record PublicIpProvider(string Name, string Url);
    private static readonly PublicIpProvider[] PublicIpProviders =
    {
        new("ipify", "https://api.ipify.org"),
        new("cloudflare", "https://1.1.1.1/cdn-cgi/trace"),
        new("icanhazip", "https://ipv4.icanhazip.com"),
        new("amazonaws", "https://checkip.amazonaws.com"),
        new("ipsb", "https://api.ip.sb/ip"),
        new("ifconfigme", "https://ifconfig.me/ip"),
        new("ipinfo", "https://ipinfo.io/ip"),
    };
    private sealed record HttpCheckTarget(string Name, string Url);
    private static readonly HttpCheckTarget[] HttpCheckTargets =
    {
        new("example", "http://example.com"),
        new("neverssl", "http://neverssl.com"),
    };
    private sealed class ProbeAttemptResult
    {
        public bool Ok { get; init; }
        public string Name { get; init; } = "";
        public string Error { get; init; } = "";
        public long ElapsedMs { get; init; }
        public string? Ip { get; init; }
    }

    private readonly Action<string> _out;
    private readonly Action<string> _err;

    public ConnectionManager(Action<string>? stdout = null, Action<string>? stderr = null)
    {
        _out = stdout ?? Console.WriteLine;
        _err = stderr ?? Console.Error.WriteLine;
    }

    public QuickStatus GetQuickStatus()
    {
        var stateRead = StateStore.Inspect();
        var state = stateRead.State;
        var leaseRead = LeaseStore.Inspect();
        var lease = leaseRead.Lease;
        var (exists, running) = ServiceManager.NativeQuery(ServiceManager.TunnelName);
        bool stateConnected = state != null && string.Equals(state.Status, "connected", StringComparison.OrdinalIgnoreCase);
        bool leaseActive = leaseRead.Status == LeaseFileStatus.Valid && lease != null;
        bool leaseConnected = leaseActive && state is null &&
                              (LeaseModes.IsDetached(lease!.Mode) ||
                               string.Equals(lease.Mode, LeaseModes.OwnedActive, StringComparison.OrdinalIgnoreCase));
        bool connected = running && (stateConnected || leaseConnected);
        return new QuickStatus
        {
            ServiceExists = exists,
            ServiceRunning = running,
            StateExists = state != null || leaseActive,
            LeaseExists = leaseRead.Status != LeaseFileStatus.Missing,
            Connected = connected,
            Region = state?.Region ?? "",
            ServerIp = state?.ServerIp ?? "",
            ServerCn = state?.ServerCn ?? "",
            ExitIp = state?.ExitPublicIp ?? "",
            StateStatus = state != null ? state.Status : (leaseActive ? "connected" : ""),
            StartedAtUtc = state?.StartedAtUtc,
        };
    }

    private static HttpClient NewHttpClient()
    {
        var handler = HttpFactory.CreateHandler(useProxy: false, connectTimeoutMs: 5000, allowAutoRedirect: false);
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PiaConfig-Desktop/0.1");
        return client;
    }

    private static async Task<string?> GetPublicIpAsync(int timeoutMs, CancellationToken cancelToken = default)
    {
        if (timeoutMs <= 0) return null;
        var sw = Stopwatch.StartNew();
        int budget = Math.Max(200, timeoutMs);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        var tasks = PublicIpProviders.Select(p => TryGetIpv4Async(p, budget, cancel.Token)).ToList();
        var failures = new List<ProbeAttemptResult>();
        while (tasks.Count > 0)
        {
            var done = await Task.WhenAny(tasks);
            tasks.Remove(done);
            var result = await done;
            if (result.Ok && result.Ip is not null)
            {
                try { cancel.Cancel(); } catch { }
                try { await Task.WhenAll(tasks); } catch { }
                return result.Ip;
            }
            failures.Add(result);
        }
        string detail = string.Join(",", failures.Select(f => $"{f.Name}:{f.Error}:{f.ElapsedMs}ms"));
        AppLog.Warn("PC-3107", $"public IP probe failed providers={PublicIpProviders.Length} elapsed_ms={sw.ElapsedMilliseconds} budget_ms={timeoutMs} failures=[{detail}]");
        return null;
    }

    private static async Task<ProbeAttemptResult> TryGetIpv4Async(PublicIpProvider provider, int timeoutMs, CancellationToken cancel)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var client = NewHttpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(Math.Max(200, timeoutMs));
            var text = (await client.GetStringAsync(provider.Url, cts.Token)).Trim();
            foreach (var line in text.Split('\n'))
            {
                var candidate = line.Trim();
                if (candidate.StartsWith("ip=", StringComparison.OrdinalIgnoreCase)) candidate = candidate.Substring(3).Trim();
                if (IPAddress.TryParse(candidate, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    return new ProbeAttemptResult { Ok = true, Name = provider.Name, Ip = candidate, ElapsedMs = sw.ElapsedMilliseconds };
                }
            }
            return new ProbeAttemptResult { Ok = false, Name = provider.Name, Error = "no-ipv4-in-response", ElapsedMs = sw.ElapsedMilliseconds };
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return new ProbeAttemptResult { Ok = false, Name = provider.Name, Error = "canceled", ElapsedMs = sw.ElapsedMilliseconds };
        }
        catch (Exception ex)
        {
            return new ProbeAttemptResult { Ok = false, Name = provider.Name, Error = ProbeDiagnostics.Describe(ex), ElapsedMs = sw.ElapsedMilliseconds };
        }
    }

    private static async Task<(T Value, long ElapsedMs)> MeasureTaskAsync<T>(Task<T> task)
    {
        var sw = Stopwatch.StartNew();
        var value = await task;
        return (value, sw.ElapsedMilliseconds);
    }

    public static Task<string?> QueryPublicIpAsync(int timeoutMs = 5000) => GetPublicIpAsync(timeoutMs);

    private static async Task<bool> HttpExampleOkAsync(int timeoutMs)
    {
        int budget = Math.Max(200, timeoutMs);
        var sw = Stopwatch.StartNew();
        var results = await Task.WhenAll(HttpCheckTargets.Select(t => HttpTargetOkAsync(t, budget)));
        if (results.Any(r => r.Ok)) return true;
        string detail = string.Join(",", results.Select(r => $"{r.Name}:{r.Error}:{r.ElapsedMs}ms"));
        AppLog.Warn("PC-3108", $"HTTP check failed targets={results.Length} elapsed_ms={sw.ElapsedMilliseconds} budget_ms={timeoutMs} failures=[{detail}]");
        return false;
    }

    private static async Task<ProbeAttemptResult> HttpTargetOkAsync(HttpCheckTarget target, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var client = NewHttpClient();
            using var cts = new CancellationTokenSource(Math.Max(200, timeoutMs));
            using var resp = await client.GetAsync(target.Url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            int code = (int)resp.StatusCode;
            bool ok = code >= 200 && code < 400;
            return new ProbeAttemptResult
            {
                Ok = ok,
                Name = target.Name,
                Error = ok ? "" : "http-status-" + code.ToString(CultureInfo.InvariantCulture),
                ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
        catch (Exception ex)
        {
            return new ProbeAttemptResult { Ok = false, Name = target.Name, Error = ProbeDiagnostics.Describe(ex), ElapsedMs = sw.ElapsedMilliseconds };
        }
    }

    private static async Task<bool> DnsResolveOkAsync(string host, int timeoutMs, IReadOnlyList<string>? dnsServers = null)
    {
        // Send the query straight to the tunnel DNS servers over UDP. Dns.GetHostAddressesAsync
        // would consult the Windows DNS client cache, where example.com can still be resolved
        // from a pre-tunnel cached answer while the tunnel (and its server) is dead.
        var sw = Stopwatch.StartNew();
        IReadOnlyList<string>? servers = dnsServers;
        if (servers is null || servers.Count == 0)
        {
            servers = StateStore.Load()?.DnsServers;
        }
        var selected = DnsProbe.SelectServers(servers);
        if (selected.Count == 0)
        {
            AppLog.Warn("PC-3109", $"DNS check failed host={host} error=no-dns-servers elapsed_ms={sw.ElapsedMilliseconds} budget_ms={timeoutMs}");
            return false;
        }
        var result = await DnsProbe.QueryDetailedAsync(host, selected, timeoutMs);
        if (!result.Ok)
        {
            string detail = result.Failures.Count == 0
                ? "none"
                : string.Join(",", result.Failures.Select(f => $"s{f.ServerIndex}#{f.Attempt}:{f.Error}:{f.ElapsedMs}ms"));
            AppLog.Warn("PC-3109", $"DNS check failed host={host} servers={selected.Count} attempts_per_server={result.AttemptsPerServer} error={result.Error} elapsed_ms={result.ElapsedMs} budget_ms={timeoutMs} failures=[{detail}]");
        }
        return result.Ok;
    }

    private static async Task<(bool HttpOk, bool DnsOk)> QueryTunnelChecksAsync(int timeoutMs = 5000, IReadOnlyList<string>? dnsServers = null)
    {
        var httpTask = HttpExampleOkAsync(timeoutMs);
        var dnsTask = DnsResolveOkAsync("example.com", timeoutMs, dnsServers);
        await Task.WhenAll(httpTask, dnsTask);
        return (httpTask.Result, dnsTask.Result);
    }

    public static async Task<bool> QueryTunnelDataPathAsync(int timeoutMs = 4000, IReadOnlyList<string>? dnsServers = null)
    {
        var checks = await QueryTunnelChecksAsync(timeoutMs, dnsServers);
        return checks.HttpOk || checks.DnsOk;
    }

    public static string ChecksStatusLine(bool httpOk, bool dnsOk)
    {
        var http = httpOk ? "ok" : "failed";
        var dns = dnsOk ? "ok" : "failed";
        return "  Checks: HTTP " + http + ", DNS " + dns +
               (httpOk && dnsOk ? "" : " (connection verified via tunnel traffic)");
    }

    public static string Ipv6ProtectionLine(SystemState state, int tunnelIfIndex)
    {
        if (NetworkOps.IsIpv6BlockActive(state, tunnelIfIndex))
        {
            return "  IPv6: blocked while connected via tunnel routes (leak protection active)";
        }
        if (NetworkOps.HasIpv6LeakRisk(state, tunnelIfIndex))
        {
            return "  IPv6: not blocked; an IPv6 default route exists outside the tunnel (possible leak)";
        }
        return "  IPv6: no leak route detected";
    }

    public static string KillSwitchLine()
    {
        return "  Kill-switch: off (no firewall rules); if the tunnel drops, traffic may go direct without protection.";
    }

    /// <summary>
    /// Builds the disconnect result. A changed public IP is informational only and never makes the
    /// cleanup incomplete; a failed network state capture makes it unverifiable, so not successful.
    /// </summary>
    public static DisconnectResult EvaluateDisconnect(
        bool serviceGone, bool adapterGone, bool routesOk, bool dnsOk, bool? ipOk, bool captureOk, bool hadAnything, bool hadState)
    {
        bool fully = captureOk && serviceGone && adapterGone && routesOk && dnsOk;
        return new DisconnectResult
        {
            Fully = fully,
            HadAnything = hadAnything,
            StateExisted = hadState,
            ServiceGone = serviceGone,
            AdapterGone = adapterGone && captureOk,
            RoutesOk = routesOk && captureOk,
            DnsOk = dnsOk && captureOk,
            IpOk = ipOk,
            StateCaptured = captureOk,
        };
    }

    public static bool ShouldDeleteState(DisconnectResult result) => result.Fully;

    /// <summary>
    /// True only after network cleanup and lease/file cleanup both completed. State.json is deleted
    /// only when this lease-cleanup precondition holds, and the watchdog keeps its recovery files/task
    /// while either part is incomplete.
    /// </summary>
    public static bool IsCleanupComplete(DisconnectResult result) => result.Fully && result.LeaseCleanupComplete;

    public static bool ShouldDeleteStateAfterLeaseCleanup(DisconnectResult result, bool leaseCleanupOk) =>
        result.Fully && leaseCleanupOk;

    private void ShowWarning(string code, string message)
    {
        AppLog.Warn(code, message);
        _out("  WARNING " + code + ": " + message);
    }

    public async Task<int> ConnectAsync(string regionId, IReadOnlyCollection<string>? excludeServerIps = null, string? preferredServerIp = null, bool detachedAfterConnect = false, CancellationToken cancelToken = default)
    {
        try
        {
            await OperationGate.WaitAsync(cancelToken);
        }
        catch (OperationCanceledException)
        {
            _out("Connect cancelled.");
            return 2;
        }
        try
        {
            if (cancelToken.IsCancellationRequested)
            {
                _out("Connect cancelled.");
                return 2;
            }
            using var crossProcess = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 30000, out bool busy, out var mutexError);
            if (crossProcess is null)
            {
                if (!string.IsNullOrEmpty(mutexError))
                {
                    _err("ERROR PC-4060: could not acquire the tunnel operation mutex: " + mutexError);
                    return 1;
                }
                _err(busy
                    ? "ERROR PC-4061: another tunnel operation is in progress; try again shortly."
                    : "ERROR PC-4060: could not acquire the tunnel operation mutex.");
                return 1;
            }
            return await ConnectCoreAsync(regionId, excludeServerIps, preferredServerIp, detachedAfterConnect, cancelToken);
        }
        finally
        {
            OperationGate.Release();
        }
    }

    private async Task<int> ConnectCoreAsync(string regionId, IReadOnlyCollection<string>? excludeServerIps, string? preferredServerIp, bool detachedAfterConnect, CancellationToken cancelToken)
    {
        var timer = new OperationTimer();
        try
        {
            return await ConnectCoreAsyncCore(regionId, excludeServerIps, preferredServerIp, detachedAfterConnect, cancelToken, timer);
        }
        finally
        {
            AppLog.Info("PC-3200", "connect timing " + timer.Summary());
        }
    }

    private async Task<int> ConnectCoreAsyncCore(string regionId, IReadOnlyCollection<string>? excludeServerIps, string? preferredServerIp, bool detachedAfterConnect, CancellationToken cancelToken, OperationTimer timer)
    {
        try
        {
            return await ConnectCoreAsyncCoreBody(regionId, excludeServerIps, preferredServerIp, detachedAfterConnect, cancelToken, timer);
        }
        catch (OperationCanceledException)
        {
            AppLog.Info("PC-3098", "connect cancelled by user");
            _out("Connect cancelled.");
            return 2;
        }
    }

    private async Task<int> ConnectCoreAsyncCoreBody(string regionId, IReadOnlyCollection<string>? excludeServerIps, string? preferredServerIp, bool detachedAfterConnect, CancellationToken cancelToken, OperationTimer timer)
    {
        var preCleanSw = Stopwatch.StartNew();
        AppPaths.EnsureDataDir();
        if (!AppPaths.IsAdministrator())
        {
            _err("ERROR PC-1005: connect must be run as Administrator.");
            return 1;
        }

        var preRead = StateStore.Inspect();
        var preLease = LeaseStore.Inspect();
        bool preLeftovers = preRead.Status != StateFileStatus.Missing || preLease.Status != LeaseFileStatus.Missing ||
                            ServiceManager.Exists() || File.Exists(AppPaths.SessionConf);
        var recovered = await DisconnectCoreAsync();
        timer.Add("preClean", preCleanSw.ElapsedMilliseconds);
        cancelToken.ThrowIfCancellationRequested();
        if (!IsCleanupComplete(recovered))
        {
            _err("ERROR PC-4001: previous tunnel leftovers could not be fully removed; run 'disconnect' and check 'diagnose'.");
            return 1;
        }
        if (preLeftovers) _out("Recovered previous tunnel leftovers before connecting.");

        var creds = CredentialStore.Load();
        if (creds is null)
        {
            _err("ERROR PC-1001: not logged in. Run 'login' first.");
            AppLog.Error("PC-1001", "connect attempted without stored credentials");
            return 1;
        }

        using var prefetchCts = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        var serverListTask = MeasureTaskAsync(PiaApi.GetServerListAsync(prefetchCts.Token));
        var baselineIpTask = MeasureTaskAsync(GetPublicIpAsync(5000, prefetchCts.Token));
        var tokenTask = MeasureTaskAsync(PiaSession.GetTokenAsync(creds.Username, creds.Password, ct: prefetchCts.Token));
        async Task CancelPrefetchAsync()
        {
            try { prefetchCts.Cancel(); } catch { }
            try { await baselineIpTask; } catch { }
            try { await tokenTask; } catch { }
        }

        ServerListResult serverList;
        try
        {
            var serverListResult = await serverListTask;
            serverList = serverListResult.Value;
            timer.Add("serverList", serverListResult.ElapsedMs);
        }
        catch (PiaStepException ex)
        {
            await CancelPrefetchAsync();
            if (cancelToken.IsCancellationRequested) cancelToken.ThrowIfCancellationRequested();
            return Fail(ex);
        }
        cancelToken.ThrowIfCancellationRequested();
        var region = serverList.Regions.FirstOrDefault(r => string.Equals(r.Id, regionId, StringComparison.OrdinalIgnoreCase));
        if (region is null)
        {
            await CancelPrefetchAsync();
            _err($"ERROR PC-2002: region '{regionId}' not found. Run 'servers' to list region ids.");
            return 1;
        }
        if (region.AwgServers.Count == 0)
        {
            await CancelPrefetchAsync();
            _err($"ERROR PC-2002: region '{regionId}' has no AWG servers.");
            return 1;
        }
        if (serverList.FromCache && !serverList.UsingFreshCache) ShowWarning("PC-2002", "server list loaded from cache (network fetch failed)");
        AppLog.Info("PC-1010", $"connect requested region={region.Id}");
        _out($"Region: {region.Id} ({region.Name}, {region.Country}) - {region.AwgServers.Count} AWG servers");

        SystemState baseline;
        var baselineSw = Stopwatch.StartNew();
        try { baseline = NetworkOps.CaptureState(); }
        catch (PiaStepException ex)
        {
            timer.Add("baselineCapture", baselineSw.ElapsedMilliseconds);
            await CancelPrefetchAsync();
            return Fail(ex);
        }
        timer.Add("baselineCapture", baselineSw.ElapsedMilliseconds);
        cancelToken.ThrowIfCancellationRequested();
        var baselineIpResult = await baselineIpTask;
        var baselineIp = baselineIpResult.Value;
        timer.Add("baselineIp", baselineIpResult.ElapsedMs);
        cancelToken.ThrowIfCancellationRequested();
        if (baselineIp is null) ShowWarning("PC-3006", "could not determine the pre-connect public IP; continuing without IP comparison");
        var others = NetworkOps.OtherTunnels(baseline.Adapters);
        if (others.Count > 0)
        {
            ShowWarning("PC-1020", "another VPN/TUN adapter is active: " + string.Join(", ", others.Select(a => a.Name)));
        }
        if (baseline.DefaultRoute is null || baseline.DefaultRoute.IfIndex <= 0)
        {
            await CancelPrefetchAsync();
            _err("ERROR PC-3004: no IPv4 default route found; cannot route the endpoint via the physical gateway.");
            return 1;
        }

        var tokenBox = new TokenBox();
        try
        {
            var tokenResult = await tokenTask;
            tokenBox.Value = tokenResult.Value;
            timer.Add("token", tokenResult.ElapsedMs);
        }
        catch (PiaStepException ex)
        {
            if (cancelToken.IsCancellationRequested) cancelToken.ThrowIfCancellationRequested();
            return Fail(ex);
        }
        cancelToken.ThrowIfCancellationRequested();
        AppLog.Info("PC-2010", "token acquired");

        X509Certificate2 piaRoot;
        var rootSw = Stopwatch.StartNew();
        try { piaRoot = PiaApi.LoadPiaRoot(); }
        catch (PiaStepException ex)
        {
            timer.Add("piaRoot", rootSw.ElapsedMilliseconds);
            return Fail(ex);
        }
        timer.Add("piaRoot", rootSw.ElapsedMilliseconds);
        var (privB64, pubB64) = X25519.GenerateKeyPair();
        int candidateCount = 0;
        int attemptedCount = 0;
        using (piaRoot)
        {
            bool cachedListRefreshAllowed = serverList.FromCache;
            int attemptNumber = 0;
            var candidates = TunnelLogic.SelectConnectCandidates(region.AwgServers, excludeServerIps, 3, preferredServerIp);
            candidateCount = candidates.Count;
            if (candidateCount == 0)
            {
                _err("ERROR PC-2002: region '" + region.Id + "' has no usable AWG server candidates.");
                return 1;
            }
            int index = 0;
            while (index < candidates.Count)
            {
                var server = candidates[index];
                index++;
                attemptNumber++;
                attemptedCount = attemptNumber;
                AppLog.Info("PC-3000", $"attempt {attemptNumber} server={server.Ip} cn={server.Cn} port={server.Port}");
                _out($"Connecting (attempt {attemptNumber}) to {server.Ip} ({server.Cn}:{server.Port})...");
                var candidateSw = Stopwatch.StartNew();
                var outcome = await TryConnectCandidateAsync(region.Id, server, pubB64, privB64, tokenBox, piaRoot, baseline, baselineIp, detachedAfterConnect, timer, cancelToken);
                timer.Add("candidate" + attemptNumber, candidateSw.ElapsedMilliseconds);
                if (outcome == AttemptOutcome.Connected) return 0;
                if (outcome == AttemptOutcome.Cancelled)
                {
                    _out("Connect cancelled.");
                    return 2;
                }
                if (outcome == AttemptOutcome.Abort) return 1;
                if (cachedListRefreshAllowed)
                {
                    cachedListRefreshAllowed = false;
                    AppLog.Info("PC-2002", "cached server list IP failed; refreshing server list from the network before retry");
                    try
                    {
                        var freshList = await PiaApi.GetServerListAsync(cancelToken, forceNetworkRefresh: true);
                        var freshRegion = freshList.Regions.FirstOrDefault(r => string.Equals(r.Id, regionId, StringComparison.OrdinalIgnoreCase));
                        if (!freshList.FromCache && freshRegion is not null && freshRegion.AwgServers.Count > 0)
                        {
                            region = freshRegion;
                            serverList = freshList;
                            var freshCandidates = TunnelLogic.SelectConnectCandidates(freshRegion.AwgServers, excludeServerIps, 3, preferredServerIp);
                            if (freshCandidates.Count > 0)
                            {
                                candidates = freshCandidates;
                                index = 0;
                                AppLog.Info("PC-2002", $"server list refreshed from network after cached IP failure; retrying with {freshCandidates.Count} candidate(s)");
                                _out("Cached server IP failed; server list refreshed from network, retrying.");
                                continue;
                            }
                        }
                        AppLog.Warn("PC-2002", "server list refresh after cached IP failure returned no usable fresh candidates; continuing with cached list");
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn("PC-2002", "server list refresh after cached IP failure failed: " + ex.GetType().Name);
                    }
                }
            }
        }
        _err($"ERROR PC-3010: connection failed on all {attemptedCount} candidate servers and the tunnel was removed.");
        return 1;
    }

    private int Fail(PiaStepException ex)
    {
        AppLog.Error(ex.Code, ex.Message);
        _err("ERROR " + ex.Code + ": " + ex.Message);
        return 1;
    }

    private sealed class TokenBox
    {
        public string Value = "";
    }

    private static async Task<AwgKeyResponse> TryAddKeyAsync(ServerEntry server, string pubB64, TokenBox tokenBox, X509Certificate2 piaRoot)
    {
        try
        {
            return await PiaApi.AddAwgKeyAsync(server, pubB64, tokenBox.Value, piaRoot);
        }
        catch (PiaStepException ex) when (ex.Message.Contains("HTTP 401") || ex.Message.Contains("HTTP 403"))
        {
            var creds = CredentialStore.Load();
            if (creds is null) throw;
            var fresh = await PiaSession.GetTokenAsync(creds.Username, creds.Password, forceRefresh: true);
            tokenBox.Value = fresh;
            return await PiaApi.AddAwgKeyAsync(server, pubB64, fresh, piaRoot);
        }
    }

    private async Task<AttemptOutcome> TryConnectCandidateAsync(
        string regionId, ServerEntry server, string pubB64, string privB64, TokenBox tokenBox,
        X509Certificate2 piaRoot, SystemState baseline, string? baselineIp, bool detachedAfterConnect, OperationTimer timer, CancellationToken cancelToken)
    {
        cancelToken.ThrowIfCancellationRequested();
        AwgKeyResponse key;
        var keySw = Stopwatch.StartNew();
        try
        {
            key = await TryAddKeyAsync(server, pubB64, tokenBox, piaRoot);
        }
        catch (PiaStepException ex)
        {
            timer.Add("keyRequest", keySw.ElapsedMilliseconds);
            AppLog.Error(ex.Code, "server " + server.Ip + ": " + ex.Message);
            _out("  ERROR " + ex.Code + ": " + ex.Message);
            return AttemptOutcome.Retry;
        }
        timer.Add("keyRequest", keySw.ElapsedMilliseconds);
        cancelToken.ThrowIfCancellationRequested();
        AppLog.Info("PC-2020", $"add-awg-key ok server={key.ServerIp}:{key.ServerPort} peer_ip={key.PeerIp} cert_cn={key.CertSubjectCn} cert_issuer={key.CertIssuer}");
        // Test hook used by the Phase 1 integration test to simulate a dead endpoint; not a user feature.
        var overrideEndpoint = Environment.GetEnvironmentVariable("PIACONFIG_TEST_ENDPOINT_OVERRIDE");
        var built = ConfigBuilder.Build(key, privB64, string.IsNullOrWhiteSpace(overrideEndpoint) ? null : overrideEndpoint.Trim());
        if (built.UnexpectedObfuscationKeys.Count > 0)
        {
            ShowWarning("PC-2021", "PIA returned AWG parameters not written to the config: " + string.Join(", ", built.UnexpectedObfuscationKeys));
        }
        var dnsServers = key.DnsServers.Count > 0 ? key.DnsServers : new List<string> { "10.0.0.243", "10.0.0.242" };

        var configSw = Stopwatch.StartNew();
        try
        {
            File.WriteAllText(AppPaths.SessionConf, built.Text, new UTF8Encoding(false));
            AppPaths.RestrictAcl(AppPaths.SessionConf, directory: false);
        }
        catch (Exception ex)
        {
            timer.Add("writeConfig", configSw.ElapsedMilliseconds);
            AppLog.Error("PC-2030", "writing temporary config failed: " + ex.GetType().Name);
            _out("  ERROR PC-2030: writing temporary config failed (" + ex.GetType().Name + ")");
            return AttemptOutcome.Abort;
        }
        timer.Add("writeConfig", configSw.ElapsedMilliseconds);

        var prepSw = Stopwatch.StartNew();
        var state = new PiaState
        {
            Status = "connecting",
            Region = regionId,
            ServerIp = key.ServerIp,
            ServerCn = server.Cn,
            ServerPort = key.ServerPort,
            PeerIp = key.PeerIp,
            DnsServers = dnsServers,
            EndpointIp = key.ServerIp,
            EndpointIfIndex = baseline.DefaultRoute!.IfIndex,
            EndpointNextHop = baseline.DefaultRoute.NextHop,
            BaselinePublicIp = baselineIp ?? "",
            BaselineRoutes = baseline.Routes,
            BaselineDns = baseline.Dns,
            StartedAtUtc = DateTimeOffset.UtcNow,
        };
        StateStore.Save(state);

        // Lease and watchdog task must exist before any tunnel network resource is created.
        var lease = LeaseStore.NewLease(LeaseModes.Connecting, "connecting");
        lease.EndpointIp = state.EndpointIp;
        lease.EndpointIfIndex = state.EndpointIfIndex;
        lease.EndpointNextHop = state.EndpointNextHop;
        lease.ExePath = AppPaths.ExePath;
        if (!LeaseStore.Save(lease, null, 3000, out var initialLeaseError))
        {
            timer.Add("preTunnelPrep", prepSw.ElapsedMilliseconds);
            string detail = initialLeaseError ?? "lease mutex unavailable";
            AppLog.Error("PC-8206", "initial tunnel lease could not be saved; aborting before tunnel creation: " + detail);
            _out("  ERROR PC-8206: initial tunnel lease could not be saved: " + detail);
            CleanupPreTunnelFiles();
            return AttemptOutcome.Abort;
        }
        if (!WatchdogTaskManager.EnsureInstalled(out var taskError))
        {
            timer.Add("preTunnelPrep", prepSw.ElapsedMilliseconds);
            string detail = taskError ?? "unknown task installation error";
            AppLog.Error("PC-8204", "watchdog task installation failed before tunnel creation: " + detail);
            _out("  ERROR PC-8204: watchdog scheduled task could not be installed/verified: " + detail);
            CleanupPreTunnelFiles();
            return AttemptOutcome.Abort;
        }
        timer.Add("preTunnelPrep", prepSw.ElapsedMilliseconds);

        try
        {
            cancelToken.ThrowIfCancellationRequested();
            var endpointSw = Stopwatch.StartNew();
            try
            {
                // Add the endpoint host route via the physical gateway BEFORE starting the tunnel so the
                // very first handshake packets never loop back through tunnel routes added by tunnel.dll.
                NetworkOps.EnsureEndpointRoute(key.ServerIp, state.EndpointIfIndex, state.EndpointNextHop);
                AppLog.Info("PC-3005", $"endpoint route via physical gateway ifIndex={state.EndpointIfIndex}");
                var upstream = NetworkOps.ActiveUpstreamTunnel(baseline.Adapters, baseline.DefaultRoute);
                if (upstream is not null)
                {
                    AppLog.Info("PC-1021", $"via upstream VPN adapter={upstream.Name} ifIndex={upstream.IfIndex}");
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("PC-3007", "adding endpoint route failed: " + ex.Message);
                _out("  ERROR PC-3007: adding endpoint route failed");
                return await CleanupAndOutcomeAsync(state);
            }
            finally
            {
                timer.Add("endpointRoute", endpointSw.ElapsedMilliseconds);
            }
            cancelToken.ThrowIfCancellationRequested();
            var installSw = Stopwatch.StartNew();
            try
            {
                ServiceManager.Install(AppPaths.ExePath, AppPaths.SessionConf, ServiceManager.TunnelName);
            }
            catch (PiaStepException ex)
            {
                timer.Add("serviceInstall", installSw.ElapsedMilliseconds);
                AppLog.Error(ex.Code, ex.Message);
                _out("  ERROR " + ex.Code + ": " + ex.Message);
                return await CleanupAndOutcomeAsync(state);
            }
            timer.Add("serviceInstall", installSw.ElapsedMilliseconds);
            cancelToken.ThrowIfCancellationRequested();
            var startSw = Stopwatch.StartNew();
            try
            {
                ServiceManager.Start();
            }
            catch (PiaStepException ex)
            {
                timer.Add("serviceStart", startSw.ElapsedMilliseconds);
                AppLog.Error(ex.Code, ex.Message);
                _out("  ERROR " + ex.Code + ": " + ex.Message);
                return await CleanupAndOutcomeAsync(state);
            }
            timer.Add("serviceStart", startSw.ElapsedMilliseconds);
            cancelToken.ThrowIfCancellationRequested();
            AppLog.Info("PC-3001", "tunnel service started");

            AdapterWaitResult adapter;
            var adapterSw = Stopwatch.StartNew();
            try
            {
                adapter = ServiceManager.WaitForAdapter(20000, cancelToken);
            }
            catch (OperationCanceledException)
            {
                timer.Add("waitAdapter", adapterSw.ElapsedMilliseconds);
                throw;
            }
            catch (Exception ex)
            {
                timer.Add("waitAdapter", adapterSw.ElapsedMilliseconds);
                AppLog.Error("PC-3003", "waiting for tunnel adapter failed: " + ex.Message);
                _out("  ERROR PC-3003: waiting for tunnel adapter failed");
                return await CleanupAndOutcomeAsync(state);
            }
            timer.Add("waitAdapter", adapterSw.ElapsedMilliseconds);
            if (!adapter.Found || !adapter.Up || !adapter.HasIp)
            {
                AppLog.Error("PC-3003", $"tunnel adapter did not come up (found={adapter.Found} up={adapter.Up} hasIp={adapter.HasIp})");
                _out("  ERROR PC-3003: tunnel adapter did not come up");
                return await CleanupAndOutcomeAsync(state);
            }
            state.TunnelIfIndex = adapter.IfIndex;
            StateStore.Save(state);
            AppLog.Info("PC-3002", $"tunnel adapter up ifIndex={adapter.IfIndex}");
            cancelToken.ThrowIfCancellationRequested();

            var applySw = Stopwatch.StartNew();
            try
            {
                NetworkOps.ApplyTunnelNetwork(adapter.IfIndex, key.ServerIp, state.EndpointIfIndex, state.EndpointNextHop, dnsServers);
            }
            catch (Exception ex)
            {
                timer.Add("applyNetwork", applySw.ElapsedMilliseconds);
                AppLog.Error("PC-3004", "applying tunnel routes/DNS failed: " + ex.Message);
                _out("  ERROR PC-3004: applying tunnel routes/DNS failed");
                return await CleanupAndOutcomeAsync(state);
            }
            timer.Add("applyNetwork", applySw.ElapsedMilliseconds);
            cancelToken.ThrowIfCancellationRequested();
            AppLog.Info("PC-3004", "tunnel routes and DNS applied");

            string? exitIp = null;
            bool httpOk = false;
            bool dnsOk = false;
            bool unverified = false;
            TunnelStats? lastStats = null;
            var verifySw = Stopwatch.StartNew();
            var deadline = DateTime.UtcNow.AddSeconds(25);
            try
            {
                // Wait until the adapter has an IPv4 address, both split routes exist and DNS is
                // assigned before firing full probes; probes used to fail three times while the
                // network configuration was still settling. The 25s verification deadline starts
                // before this wait, so acceptance is not loosened.
                var readinessSw = Stopwatch.StartNew();
                var readinessDeadline = DateTime.UtcNow.AddSeconds(5);
                TunnelReadiness readiness = new(false, false, false, false, false);
                while (true)
                {
                    cancelToken.ThrowIfCancellationRequested();
                    try
                    {
                        AdapterWaitResult? wait = NetworkOps.TryGetAdapter(ServiceManager.TunnelName, out var found) ? found : null;
                        var snap = NetworkOps.CaptureState();
                        readiness = NetworkOps.EvaluateTunnelReadiness(snap, wait, key.ServerIp);
                        if (readiness.Ready)
                        {
                            var live = NetworkOps.TunnelAdapter(snap);
                            AppLog.Info("PC-3004", $"verify readiness: ready=true wait_ms={readinessSw.ElapsedMilliseconds} tunnel_routes=[{string.Join(",", live is null ? Array.Empty<string>() : NetworkOps.TunnelRouteDestinations(snap, live.IfIndex))}] tunnel_dns=[{string.Join(",", live is null ? Array.Empty<string>() : NetworkOps.DnsForInterface(snap, live.IfIndex))}] endpoint_route={readiness.EndpointRoute} adapter_up={readiness.AdapterUp} adapter_address={readiness.HasAddress} adapter_ifIndex={live?.IfIndex ?? 0}");
                            break;
                        }
                        if (DateTime.UtcNow >= readinessDeadline || DateTime.UtcNow >= deadline.AddMilliseconds(-500))
                        {
                            var live = NetworkOps.TunnelAdapter(snap);
                            AppLog.Warn("PC-3004", $"verify readiness timed out wait_ms={readinessSw.ElapsedMilliseconds} ready=false adapter_up={readiness.AdapterUp} adapter_address={readiness.HasAddress} split_routes={readiness.SplitRoutes} dns={readiness.Dns} endpoint_route={readiness.EndpointRoute} adapter_ifIndex={live?.IfIndex ?? 0}");
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn("PC-3004", "verify readiness snapshot failed: " + ex.GetType().Name);
                    }
                    await Task.Delay(100, cancelToken);
                }
                timer.Add("waitReady", readinessSw.ElapsedMilliseconds);

                const int verifyChecksGraceMs = 4000;
                int retryDelayMs = 200;
                int verifyAttempt = 0;
                long? evidenceAtMs = null;
                while (DateTime.UtcNow < deadline)
                {
                    cancelToken.ThrowIfCancellationRequested();
                    int remaining = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                    if (remaining < 500) break;
                    verifyAttempt++;
                    int attemptBudget = Math.Min(5000, remaining);
                    var attemptSw = Stopwatch.StartNew();
                    // Public IP, HTTP/DNS checks and UAPI stats are independent; run them together so an
                    // attempt takes the slowest probe instead of the sum. Acceptance still requires the
                    // same evidence after all three finish (fresh handshake, data path or new exit IP).
                    var ipTask = exitIp is null
                        ? MeasureTaskAsync(GetPublicIpAsync(attemptBudget, cancelToken))
                        : Task.FromResult<(string? Value, long ElapsedMs)>((null, 0));
                    var checksTask = MeasureTaskAsync(QueryTunnelChecksAsync(attemptBudget, dnsServers));
                    var statsTask = MeasureTaskAsync(TunnelStatsReader.QueryAsync(ServiceManager.TunnelName, 1000));
                    await Task.WhenAll(ipTask, checksTask, statsTask);
                    var ipResult = await ipTask;
                    if (ipResult.Value != null && (string.IsNullOrEmpty(baselineIp) || !string.Equals(ipResult.Value, baselineIp, StringComparison.Ordinal)))
                    {
                        exitIp = ipResult.Value;
                        unverified = false;
                    }
                    cancelToken.ThrowIfCancellationRequested();
                    var checksResult = await checksTask;
                    httpOk = checksResult.Value.HttpOk;
                    dnsOk = checksResult.Value.DnsOk;
                    var statsResult = await statsTask;
                    var stats = statsResult.Value;
                    lastStats = stats;
                    bool bothChecksOk = httpOk && dnsOk;
                    bool dataPathOk = httpOk || dnsOk;
                    bool unverifiedEvidence = TunnelLogic.ShouldAcceptConnectAsUnverified(stats, state.StartedAtUtc, dataPathOk);
                    if (exitIp is not null || unverifiedEvidence)
                    {
                        if (exitIp is null) unverified = true;
                        if (bothChecksOk) break;
                        if (!evidenceAtMs.HasValue) evidenceAtMs = verifySw.ElapsedMilliseconds;
                        if (verifySw.ElapsedMilliseconds - evidenceAtMs.Value >= verifyChecksGraceMs) break;
                    }
                    AppLog.Info("PC-3004", $"verify attempt={verifyAttempt} elapsed_ms={verifySw.ElapsedMilliseconds} attempt_ms={attemptSw.ElapsedMilliseconds} ip_ms={ipResult.ElapsedMs} checks_ms={checksResult.ElapsedMs} stats_ms={statsResult.ElapsedMs} exit_ip={(exitIp is null ? "none" : "ok")} http={(httpOk ? "ok" : "failed")} dns={(dnsOk ? "ok" : "failed")} handshake_evidence={unverifiedEvidence} stats_available={(stats?.Available ?? false)}");
                    await Task.Delay(retryDelayMs, cancelToken);
                    retryDelayMs = Math.Min(1000, retryDelayMs + 200);
                }
            }
            finally
            {
                timer.Add("verify", verifySw.ElapsedMilliseconds);
            }
            cancelToken.ThrowIfCancellationRequested();
            if (exitIp is null && !unverified)
            {
                AppLog.Error("PC-3006", $"tunnel verification timed out (no handshake/traffic within 25s; statsAvailable={lastStats?.Available} handshake={lastStats?.LastHandshakeUtc:o} rx_bytes={lastStats?.RxBytes} tx_bytes={lastStats?.TxBytes} statsError={lastStats?.Error})");
                _out("  ERROR PC-3006: tunnel verification timed out (no handshake/traffic within 25s)");
                return await CleanupAndOutcomeAsync(state);
            }
            if (exitIp is not null)
            {
                if (!httpOk) ShowWarning("PC-3103", "post-connect HTTP check failed; tunnel traffic was verified via HTTPS exit IP");
                if (!dnsOk) ShowWarning("PC-3104", "post-connect DNS check failed; tunnel traffic was verified via HTTPS exit IP");
            }

            var finalizeSw = Stopwatch.StartNew();
            state.Status = "connected";
            state.ExitPublicIp = exitIp ?? "";
            StateStore.Save(state);
            lease.Mode = detachedAfterConnect ? LeaseModes.DetachedIntentional : LeaseModes.OwnedActive;
            lease.Reason = detachedAfterConnect ? "cli-connect" : "connected";
            lease.EndpointIp = state.EndpointIp;
            lease.EndpointIfIndex = state.EndpointIfIndex;
            lease.EndpointNextHop = state.EndpointNextHop;
            lease.OwnerPid = Environment.ProcessId;
            lease.OwnerProcessStartUtc = ProcessIdentity.CurrentStartUtcIso();
            lease.OwnerSessionId = ProcessIdentity.CurrentSessionId();
            lease.ProcessHeartbeatUtc = LeaseStore.NowIso();
            lease.MonitorHeartbeatUtc = LeaseStore.NowIso();
            lease.ExePath = AppPaths.ExePath;
            if (!LeaseStore.Save(lease, null, 3000, out var leaseUpdateError))
            {
                AppLog.Warn("PC-8206", "connected tunnel lease ownership update failed: " + (leaseUpdateError ?? "lease mutex unavailable"));
                _out("  WARNING PC-8206: connected tunnel lease ownership could not be updated: " + (leaseUpdateError ?? "lease mutex unavailable"));
            }
            var settings = SettingsStore.Load();
            var recentKey = MainLogic.FavoriteKey(regionId, server.Cn);
            bool recentChanged = MiniHomeCardsService.RecordRecentServer(settings, recentKey);
            if (recentChanged ||
                !string.Equals(settings.LastRegion, regionId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(settings.LastServerRegion, regionId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(settings.LastServerIp, key.ServerIp, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(settings.LastServerCn, server.Cn, StringComparison.OrdinalIgnoreCase))
            {
                settings.LastRegion = regionId;
                settings.LastServerRegion = regionId;
                settings.LastServerIp = key.ServerIp;
                settings.LastServerCn = server.Cn;
                SettingsStore.Save(settings);
            }
            timer.Add("finalize", finalizeSw.ElapsedMilliseconds);
            if (unverified)
            {
                AppLog.Warn("PC-3105", $"public IP probe failed but tunnel is connected (handshake={lastStats?.LastHandshakeUtc:o} rx_bytes={lastStats?.RxBytes} httpOk={httpOk} dnsOk={dnsOk}); exit IP unverified");
                ShowWarning("PC-3105", "public IP probe failed but the tunnel handshake/data is active; staying connected with unverified exit IP");
            }
            AppLog.Info("PC-3100", $"connected exit_ip={(exitIp ?? "unverified")}");

            SystemState after;
            var afterSw = Stopwatch.StartNew();
            try { after = NetworkOps.CaptureState(); } catch { after = baseline; }
            timer.Add("afterCapture", afterSw.ElapsedMilliseconds);
            _out("Connected.");
            _out("  Region: " + regionId);
            _out($"  Server: {key.ServerIp} ({server.Cn}:{key.ServerPort})");
            _out("  Exit IP: " + (exitIp ?? "unverified (public IP probe failed)") + (baselineIp != null ? $" (was {baselineIp})" : ""));
            _out($"  Adapter: {ServiceManager.TunnelName} ifIndex={adapter.IfIndex}");
            _out($"  Routes: 0.0.0.0/1, 128.0.0.0/1 via tunnel; {key.ServerIp}/32 via physical gateway");
            _out("  DNS: " + string.Join(", ", dnsServers) + " (on tunnel adapter)");
            _out(ChecksStatusLine(httpOk, dnsOk));
            _out(KillSwitchLine());
            _out(Ipv6ProtectionLine(after, adapter.IfIndex));
            if (NetworkOps.HasIpv6LeakRisk(after, adapter.IfIndex))
            {
                ShowWarning("PC-3101", "IPv6 default route exists outside the tunnel (possible IPv6 leak): " + string.Join("; ", after.Ipv6DefaultRoutes));
            }
            else if (NetworkOps.IsIpv6BlockActive(after, adapter.IfIndex))
            {
                AppLog.Info("PC-3106", $"IPv6 leak protection active via tunnel blackhole routes ifIndex={adapter.IfIndex}");
            }
            if (DnsLeakRisk(after, adapter.IfIndex))
            {
                ShowWarning("PC-3102", "another active adapter has DNS with a metric lower than or equal to the tunnel adapter (possible DNS leak).");
            }
            return AttemptOutcome.Connected;
        }
        catch (OperationCanceledException)
        {
            AppLog.Info("PC-3098", "connect cancelled by user; cleaning up");
            _out("  Connect cancelled; cleaning up...");
            var restored = await CleanupAttemptAsync(state);
            if (!restored)
            {
                _err("ERROR PC-4012: cleanup after cancelled connect did not restore the baseline; stopping.");
                return AttemptOutcome.Abort;
            }
            return AttemptOutcome.Cancelled;
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-3099", "unexpected error during connect: " + ex.GetType().Name + ": " + ex.Message);
            _out("  ERROR PC-3099: " + ex.Message);
            return await CleanupAndOutcomeAsync(state);
        }
    }

    private async Task<AttemptOutcome> CleanupAndOutcomeAsync(PiaState state)
    {
        bool restored = await CleanupAttemptAsync(state);
        if (restored) return AttemptOutcome.Retry;
        _err("ERROR PC-4012: cleanup after the failed attempt did not restore the baseline; stopping.");
        return AttemptOutcome.Abort;
    }

    /// <summary>Removes files created before any tunnel network resource existed (task failure abort path).</summary>
    private void CleanupPreTunnelFiles()
    {
        try
        {
            if (File.Exists(AppPaths.SessionConf)) File.Delete(AppPaths.SessionConf);
        }
        catch
        {
        }
        if (!LeaseStore.Delete(null, 3000, out var leaseDeleteError))
        {
            AppLog.Warn("PC-8206", "could not delete tunnel lease during aborted connect cleanup; state/watchdog state/task kept: " + (leaseDeleteError ?? "lease mutex unavailable"));
            return;
        }
        StateStore.Delete();
        WatchdogStateStore.Delete();
        if (!WatchdogTaskManager.TryRemove(out var removeError))
        {
            AppLog.Warn("PC-8203", "watchdog task cleanup after aborted connect failed: " + removeError);
        }
    }

    private async Task<bool> CleanupAttemptAsync(PiaState state)
    {
        try
        {
            ServiceManager.Stop();
            ServiceManager.WaitStopped(8000);
            ServiceManager.Delete();
            ServiceManager.WaitGone(12000);
            WintunPnpDevice.RemoveLeftoverIfSafe("connect-cleanup");
            var mid = NetworkOps.CaptureState();
            try
            {
                NetworkOps.CleanupTunnelNetwork(state.EndpointIp, state.EndpointIfIndex, state.EndpointNextHop, NetworkOps.CurrentTunnelIfIndex(mid));
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-4010", "route cleanup warning: " + ex.Message);
            }
            try
            {
                if (File.Exists(AppPaths.SessionConf)) File.Delete(AppPaths.SessionConf);
            }
            catch
            {
            }
            var now = NetworkOps.CaptureState();
            bool serviceGone = !ServiceManager.Exists();
            bool adapterGone = !NetworkOps.HasLiveTunnelAdapter(now);
            bool routesOk = NetworkOps.SnapshotsEqual(now.Routes, state.BaselineRoutes) ||
                            !NetworkOps.HasTunnelRouteResidue(now, state);
            routesOk = routesOk && !NetworkOps.HasIpv6BlockResidue(now);
            bool dnsOk = NetworkOps.SnapshotsEqual(now.Dns, state.BaselineDns) ||
                         !NetworkOps.HasTunnelDnsResidue(now, state);
            bool restored = serviceGone && adapterGone && routesOk && dnsOk;
            if (restored)
            {
                if (!LeaseStore.Delete(null, 3000, out var leaseDeleteError))
                {
                    AppLog.Error("PC-4012", "cleanup incomplete: could not delete tunnel lease: " + (leaseDeleteError ?? "lease mutex unavailable") + " (state/lease/watchdog task kept)");
                    return false;
                }
                StateStore.Delete();
                WatchdogStateStore.Delete();
                if (!WatchdogTaskManager.TryRemove(out var removeError))
                {
                    AppLog.Warn("PC-8203", "watchdog task removal after failed attempt cleanup failed: " + removeError);
                }
                AppLog.Info("PC-4011", "failed attempt cleaned up and baseline restored");
            }
            else
            {
                AppLog.Error("PC-4012", $"cleanup incomplete: serviceGone={serviceGone} adapterGone={adapterGone} routesOk={routesOk} dnsOk={dnsOk} (state/lease/watchdog task kept)");
            }
            return restored;
        }
        catch (Exception ex)
        {
            AppLog.Error("PC-4013", "cleanup attempt failed: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }

    private static bool DnsLeakRisk(SystemState state, int tunnelIfIndex)
    {
        int tunMetric = state.IpInterfaces.FirstOrDefault(i => i.IfIndex == tunnelIfIndex)?.Metric ?? int.MaxValue;
        var otherIfs = new HashSet<int>();
        foreach (var d in state.Dns)
        {
            int sep = d.IndexOf('|');
            if (sep <= 0) continue;
            if (!int.TryParse(d.Substring(0, sep), out var idx)) continue;
            if (idx == tunnelIfIndex) continue;
            if (d.Substring(sep + 1).Trim().Length == 0) continue;
            otherIfs.Add(idx);
        }
        foreach (var idx in otherIfs)
        {
            var iface = state.Adapters.FirstOrDefault(a => a.IfIndex == idx && string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase));
            if (iface == null) continue;
            var metric = state.IpInterfaces.FirstOrDefault(i => i.IfIndex == idx)?.Metric ?? 0;
            if (metric <= tunMetric) return true;
        }
        return false;
    }

    internal async Task<DisconnectResult> RunCleanupUnderOperationMutexAsync()
    {
        return await DisconnectCoreAsync();
    }

    private async Task<DisconnectResult> DisconnectCoreAsync()
    {
        var timer = new OperationTimer();
        var inspectSw = Stopwatch.StartNew();
        var stateRead = StateStore.Inspect();
        var state = stateRead.State;
        bool stateCorruptJson = stateRead.Status == StateFileStatus.CorruptJson;
        bool stateStructurallyInvalid = stateRead.Status == StateFileStatus.InvalidState;
        bool stateInvalid = stateRead.IsInvalid;
        var leaseRead = LeaseStore.Inspect();
        var lease = leaseRead.Lease;
        bool leaseInvalid = leaseRead.IsInvalid;
        bool hadLease = leaseRead.Status != LeaseFileStatus.Missing;
        var notes = new List<string>();
        var quarantinedPath = "";
        var quarantinedLeasePath = "";
        if (stateInvalid)
        {
            if (StateStore.TryQuarantineCorrupt(out var qPath, out var qError, reason: stateRead.Reason))
            {
                quarantinedPath = qPath ?? "";
            }
            else
            {
                string kind = stateStructurallyInvalid ? "Invalid state.json" : "Corrupted state.json";
                string reasonSuffix = string.IsNullOrEmpty(stateRead.Reason) ? "" : " (reason: " + stateRead.Reason + ")";
                notes.Add(kind + " could not be quarantined and was left in place" +
                          (string.IsNullOrEmpty(qError) ? "." : ": " + qError) + reasonSuffix);
            }
        }
        if (leaseInvalid)
        {
            if (LeaseStore.TryQuarantineCorrupt(out var lqPath, out var lqError, reason: leaseRead.Reason))
            {
                quarantinedLeasePath = lqPath ?? "";
                lease = null;
            }
            else
            {
                string reasonSuffix = string.IsNullOrEmpty(leaseRead.Reason) ? "" : " (reason: " + leaseRead.Reason + ")";
                notes.Add("Invalid tunnel-lease.json could not be quarantined and was left in place" +
                          (string.IsNullOrEmpty(lqError) ? "." : ": " + lqError) + reasonSuffix);
                lease = null;
            }
        }
        bool leaseUnresolved = leaseInvalid && string.IsNullOrEmpty(quarantinedLeasePath);
        timer.Add("inspectQuarantine", inspectSw.ElapsedMilliseconds);
        bool hadState = state != null || stateInvalid;
        bool hadConf = File.Exists(AppPaths.SessionConf);
        bool hadService = ServiceManager.Exists();
        bool beforeCaptureOk = true;
        SystemState before;
        var beforeSw = Stopwatch.StartNew();
        try
        {
            before = NetworkOps.CaptureState();
        }
        catch (Exception ex)
        {
            beforeCaptureOk = false;
            before = new SystemState();
            AppLog.Warn("PC-4010", "disconnect: initial network state capture failed: " + ex.GetType().Name);
        }
        timer.Add("initialCapture", beforeSw.ElapsedMilliseconds);
        bool hadAdapter = beforeCaptureOk && NetworkOps.HasLiveTunnelAdapter(before);
        bool hadPiaEvidence = hadService || hadAdapter || hadConf;
        bool hadAnything = hadState || hadLease || hadConf || hadService || hadAdapter || !beforeCaptureOk;
        bool leaseEndpointCandidate = lease is not null && lease.HasEndpointMetadata && beforeCaptureOk &&
            WatchdogLogic.HasExactEndpointRoute(before.Routes, lease.EndpointIp, lease.EndpointIfIndex, lease.EndpointNextHop);
        bool leaseEndpointMetadataAvailableButNoRoute = lease is not null && lease.HasEndpointMetadata && beforeCaptureOk && !leaseEndpointCandidate;
        bool leaseEndpointMetadataUsed = false;

        var serviceStopSw = Stopwatch.StartNew();
        if (hadService)
        {
            ServiceManager.Stop();
            ServiceManager.WaitStopped(8000);
            ServiceManager.Delete();
            ServiceManager.WaitGone(15000);
        }
        WintunPnpDevice.RemoveLeftoverIfSafe("disconnect");
        timer.Add("serviceStopDelete", serviceStopSw.ElapsedMilliseconds);

        var routeCleanupSw = Stopwatch.StartNew();
        if (state != null)
        {
            int tunnelIfIndex = 0;
            try
            {
                var mid = NetworkOps.CaptureState();
                tunnelIfIndex = NetworkOps.CurrentTunnelIfIndex(mid);
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-4010", "disconnect: state capture before route cleanup failed; skipping tunnel route cleanup: " + ex.GetType().Name);
            }
            try
            {
                NetworkOps.CleanupTunnelNetwork(state.EndpointIp, state.EndpointIfIndex, state.EndpointNextHop, tunnelIfIndex);
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-4010", "route cleanup warning: " + ex.Message);
            }
        }
        else if (hadPiaEvidence || hadLease)
        {
            // Missing or corrupted state: only touch resources demonstrably owned by PIAConfig.
            // Tunnel routes are removed only on the current PIAConfigTunnel adapter (never a stale
            // ifIndex on another card), and the endpoint /32 route is removed only when a valid lease
            // carries exact ownership metadata that matches an existing route tuple. DNS on unrelated
            // adapters is not modified and no baseline is guessed.
            int tunnelIfIndex = 0;
            bool midCaptureOk = true;
            try
            {
                var mid = NetworkOps.CaptureState();
                tunnelIfIndex = NetworkOps.CurrentTunnelIfIndex(mid);
            }
            catch (Exception ex)
            {
                midCaptureOk = false;
                AppLog.Warn("PC-4010", "disconnect: state capture before conservative route cleanup failed: " + ex.GetType().Name);
            }
            string epIp = "";
            int epIf = 0;
            string epHop = "";
            if (leaseEndpointCandidate)
            {
                epIp = lease!.EndpointIp;
                epIf = lease.EndpointIfIndex;
                epHop = lease.EndpointNextHop;
                leaseEndpointMetadataUsed = true;
            }
            if (midCaptureOk && (tunnelIfIndex > 0 || (epIp.Length > 0 && epIf > 0)))
            {
                try
                {
                    NetworkOps.CleanupTunnelNetwork(epIp, epIf, epHop, tunnelIfIndex);
                }
                catch (Exception ex)
                {
                    AppLog.Warn("PC-4010", "conservative route cleanup warning: " + ex.Message);
                }
            }
            string endpointStatus;
            if (leaseEndpointMetadataUsed)
            {
                endpointStatus = "verified via tunnel-lease.json metadata and the matching /32 route was removed.";
            }
            else if (leaseEndpointMetadataAvailableButNoRoute)
            {
                endpointStatus = "not applicable because no matching /32 route existed for the lease endpoint metadata.";
            }
            else if (leaseInvalid)
            {
                endpointStatus = "not verified because tunnel-lease.json was invalid.";
            }
            else if (lease is null)
            {
                endpointStatus = "not verified because no valid tunnel-lease.json endpoint metadata was available.";
            }
            else
            {
                endpointStatus = "not verified because tunnel-lease.json had no endpoint metadata.";
            }
            notes.Add("state.json was missing or corrupted; only PIAConfig-owned resources were cleaned conservatively; " +
                      "the original routes/DNS baseline was unavailable, unrelated routes/DNS were not modified; endpoint /32 route ownership was " + endpointStatus);
        }
        timer.Add("routeCleanup", routeCleanupSw.ElapsedMilliseconds);
        var confDeleteSw = Stopwatch.StartNew();
        try
        {
            if (File.Exists(AppPaths.SessionConf)) File.Delete(AppPaths.SessionConf);
        }
        catch
        {
        }
        timer.Add("sessionConfDelete", confDeleteSw.ElapsedMilliseconds);

        bool nowCaptureOk = true;
        SystemState now;
        var finalCaptureSw = Stopwatch.StartNew();
        try
        {
            now = NetworkOps.CaptureState();
        }
        catch (Exception ex)
        {
            nowCaptureOk = false;
            now = new SystemState();
            AppLog.Error("PC-4010", "disconnect: network state capture failed; cleanup cannot be verified: " + ex.GetType().Name);
        }
        timer.Add("finalCapture", finalCaptureSw.ElapsedMilliseconds);
        bool serviceGone = !ServiceManager.Exists();
        bool adapterGone = nowCaptureOk && !NetworkOps.HasLiveTunnelAdapter(now);
        var residueProbe = new PiaState
        {
            EndpointIp = leaseEndpointMetadataUsed ? lease!.EndpointIp : "",
            EndpointIfIndex = leaseEndpointMetadataUsed ? lease!.EndpointIfIndex : 0,
            EndpointNextHop = leaseEndpointMetadataUsed ? lease!.EndpointNextHop : "",
        };
        bool routesOk = nowCaptureOk && (state != null
            ? (NetworkOps.SnapshotsEqual(now.Routes, state.BaselineRoutes) || !NetworkOps.HasTunnelRouteResidue(now, state))
            : !NetworkOps.HasTunnelRouteResidue(now, residueProbe)) &&
            !NetworkOps.HasIpv6BlockResidue(now);
        bool dnsOk = nowCaptureOk && (state != null
            ? (NetworkOps.SnapshotsEqual(now.Dns, state.BaselineDns) || !NetworkOps.HasTunnelDnsResidue(now, state))
            : !NetworkOps.HasTunnelDnsResidue(now, residueProbe));
        bool? ipOk = null;
        var ipCheckSw = Stopwatch.StartNew();
        if (state != null && !string.IsNullOrEmpty(state.BaselinePublicIp))
        {
            var ip = await GetPublicIpAsync(5000);
            if (ip != null)
            {
                ipOk = string.Equals(ip, state.BaselinePublicIp, StringComparison.Ordinal);
            }
        }
        timer.Add("publicIpCheck", ipCheckSw.ElapsedMilliseconds);
        var result = EvaluateDisconnect(serviceGone, adapterGone, routesOk, dnsOk, ipOk, nowCaptureOk, hadAnything, hadState);
        result.StateFileCorrupt = stateCorruptJson;
        result.StateStructurallyInvalid = stateStructurallyInvalid;
        result.StateInvalidReason = stateRead.Reason;
        result.QuarantinedStateFile = quarantinedPath;
        result.ResourceOnlyCleanup = state == null;
        result.LeaseInvalid = leaseInvalid;
        result.LeaseInvalidReason = leaseRead.Reason;
        result.QuarantinedLeaseFile = quarantinedLeasePath;
        result.LeaseEndpointMetadataUsed = leaseEndpointMetadataUsed;
        if (result.Fully)
        {
            bool leaseDeleteOk = true;
            var leaseSw = Stopwatch.StartNew();
            if (hadLease)
            {
                if (leaseUnresolved)
                {
                    leaseDeleteOk = false;
                }
                else
                {
                    leaseDeleteOk = LeaseStore.Delete(null, 3000, out var leaseDeleteError);
                    if (!leaseDeleteOk)
                    {
                        AppLog.Warn("PC-8202", "could not delete tunnel lease after verified cleanup: " + (leaseDeleteError ?? "lease mutex unavailable"));
                    }
                }
            }
            timer.Add("leaseDelete", leaseSw.ElapsedMilliseconds);
            result.LeaseCleanupComplete = leaseDeleteOk;
            if (leaseDeleteOk)
            {
                var cleanupSw = Stopwatch.StartNew();
                if (state != null && ShouldDeleteStateAfterLeaseCleanup(result, leaseDeleteOk)) StateStore.Delete();
                WatchdogStateStore.Delete();
                if (!WatchdogTaskManager.TryRemove(out var taskRemoveError))
                {
                    notes.Add("Cleanup was verified, but the watchdog scheduled task could not be removed; the next watchdog tick will retry: " + taskRemoveError);
                    AppLog.Warn("PC-8203", "watchdog task removal failed after verified cleanup: " + taskRemoveError);
                }
                timer.Add("stateWatchdogCleanup", cleanupSw.ElapsedMilliseconds);
            }
            else
            {
                notes.Add("Cleanup was verified, but tunnel-lease.json could not be removed/quarantined; state.json, watchdog state and watchdog task were kept so the next tick can retry.");
            }
        }
        result.Notes = notes;
        foreach (var note in notes)
        {
            AppLog.Warn("PC-4021", note);
        }
        if (result.Fully && ipOk == false)
        {
            AppLog.Warn("PC-4010", "disconnect: public IP differs from the session baseline; cleanup is still complete");
        }
        AppLog.Info("PC-4200", "disconnect timing " + timer.Summary());
        return result;
    }

    public async Task<int> DisconnectAsync()
    {
        await OperationGate.WaitAsync();
        try
        {
            using var crossProcess = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 30000, out bool busy, out var mutexError);
            if (crossProcess is null)
            {
                if (!string.IsNullOrEmpty(mutexError))
                {
                    _err("ERROR PC-4060: could not acquire the tunnel operation mutex: " + mutexError);
                    return 1;
                }
                _err(busy
                    ? "ERROR PC-4061: another tunnel operation is in progress; try again shortly."
                    : "ERROR PC-4060: could not acquire the tunnel operation mutex.");
                return 1;
            }
            return await DisconnectInternalAsync();
        }
        finally
        {
            OperationGate.Release();
        }
    }

    private async Task<int> DisconnectInternalAsync()
    {
        AppPaths.EnsureDataDir();
        if (!AppPaths.IsAdministrator())
        {
            _err("ERROR PC-1005: disconnect must be run as Administrator.");
            return 1;
        }
        var res = await DisconnectCoreAsync();
        if (!res.HadAnything && res.StateCaptured)
        {
            _out("Already disconnected.");
            AppLog.Info("PC-4000", "disconnect: nothing to remove");
            return 0;
        }
        if (!string.IsNullOrEmpty(res.QuarantinedStateFile))
        {
            string kind = res.StateStructurallyInvalid ? "Invalid" : "Corrupted";
            string reasonText = string.IsNullOrEmpty(res.StateInvalidReason) ? "" : " (reason: " + res.StateInvalidReason + ")";
            _out("  " + kind + " state file was quarantined as " + Path.GetFileName(res.QuarantinedStateFile) + reasonText);
        }
        if (!string.IsNullOrEmpty(res.QuarantinedLeaseFile))
        {
            string reasonText = string.IsNullOrEmpty(res.LeaseInvalidReason) ? "" : " (reason: " + res.LeaseInvalidReason + ")";
            _out("  Invalid tunnel lease was quarantined as " + Path.GetFileName(res.QuarantinedLeaseFile) + reasonText);
        }
        foreach (var note in res.Notes)
        {
            _out("  WARNING PC-4021: " + note);
        }
        var ipText = res.IpOk.HasValue ? (res.IpOk.Value ? "true" : "false") : "unknown";
        if (IsCleanupComplete(res))
        {
            _out("Disconnected.");
            _out($"  Service removed: {res.ServiceGone}; adapter removed: {res.AdapterGone}; routes restored: {res.RoutesOk}; DNS restored: {res.DnsOk}; public IP matches session baseline: {ipText}");
            AppLog.Info("PC-4000", "disconnect complete fully=true" + (res.IpOk == false ? " (public IP changed since connect)" : ""));
            return 0;
        }
        _err("WARNING PC-4020: not fully disconnected; remnants remain:");
        _err($"  Service removed: {res.ServiceGone}; adapter removed: {res.AdapterGone}; routes restored: {res.RoutesOk}; DNS restored: {res.DnsOk}; public IP matches session baseline: {ipText}");
        if (!res.StateCaptured)
        {
            _err("  Network state could not be captured; cleanup could not be verified.");
        }
        AppLog.Error("PC-4020", $"disconnect incomplete serviceGone={res.ServiceGone} adapterGone={res.AdapterGone} routesOk={res.RoutesOk} dnsOk={res.DnsOk} stateCaptured={res.StateCaptured} leaseCleanupComplete={res.LeaseCleanupComplete}");
        return 1;
    }

    public async Task<int> StatusAsync()
    {
        AppPaths.EnsureDataDir();
        var state = StateStore.Load();
        var svc = ServiceManager.Status();
        SystemState now;
        try { now = NetworkOps.CaptureState(); }
        catch (PiaStepException ex) { return Fail(ex); }
        var adapter = NetworkOps.TunnelAdapter(now);
        bool connected = svc.Exists && string.Equals(svc.Status, "Running", StringComparison.OrdinalIgnoreCase) &&
                         adapter != null && string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase);
        _out("Status: " + (connected ? "CONNECTED" : "DISCONNECTED"));
        _out("  Service: " + (svc.Exists ? ServiceManager.TunnelName + " (" + svc.Status + ")" : ServiceManager.TunnelName + " (not installed)"));
        _out("  Adapter: " + (adapter != null ? adapter.Name + " (" + adapter.Status + ", ifIndex " + adapter.IfIndex + ")" : "not present"));
        if (state != null)
        {
            _out("  Session: region=" + state.Region + " server=" + state.ServerIp + " cn=" + state.ServerCn + " status=" + state.Status);
            var displayName = ServerNaming.ResolveDisplayName(state.Region, state.ServerIp, state.ServerCn);
            if (displayName.Length > 0) _out("  Server name: " + displayName);
            if (!string.IsNullOrEmpty(state.ExitPublicIp)) _out("  Last exit IP: " + state.ExitPublicIp);
        }
        if (adapter != null)
        {
            var routes = NetworkOps.TunnelRouteDestinations(now, adapter.IfIndex);
            _out("  Tunnel routes: " + (routes.Count > 0 ? string.Join(", ", routes) : "(none)"));
            var dns = NetworkOps.DnsForInterface(now, adapter.IfIndex);
            _out("  Tunnel DNS: " + (dns.Count > 0 ? string.Join(", ", dns) : "(none)"));
        }
        var others = NetworkOps.OtherTunnels(now.Adapters);
        if (others.Count > 0) _out("  Other VPN/TUN adapters: " + string.Join(", ", others.Select(a => a.Name)));
        if (connected)
        {
            var ip = await GetPublicIpAsync(5000);
            if (ip != null) _out("  Public IP: " + ip);
            _out(KillSwitchLine());
        }
        else if (state != null || svc.Exists || adapter != null)
        {
            _out("  WARNING PC-4002: leftovers from an unfinished connection are present; run 'disconnect'.");
        }
        return connected ? 0 : 2;
    }

    public async Task<int> DiagnoseAsync()
    {
        AppPaths.EnsureDataDir();
        var state = StateStore.Load();
        var svc = ServiceManager.Status();
        SystemState now;
        try { now = NetworkOps.CaptureState(); } catch { now = new SystemState(); }
        var adapter = NetworkOps.TunnelAdapter(now);
        var others = NetworkOps.OtherTunnels(now.Adapters);
        var pubIp = await GetPublicIpAsync(5000);
        var tunnelDll = Path.Combine(AppPaths.BaseDir, "tunnel.dll");
        var wintunDll = Path.Combine(AppPaths.BaseDir, "wintun.dll");
        var report = new Dictionary<string, object?>
        {
            ["app"] = new Dictionary<string, object?>
            {
                ["version"] = AppPaths.Version,
                ["exe"] = AppPaths.ExePath,
                ["baseDir"] = AppPaths.BaseDir,
                ["isAdmin"] = AppPaths.IsAdministrator(),
                ["os"] = Environment.OSVersion.VersionString,
            },
            ["binaries"] = new Dictionary<string, object?>
            {
                ["tunnelDllPresent"] = File.Exists(tunnelDll),
                ["tunnelDllSha256"] = FileSha256OrNull(tunnelDll),
                ["wintunDllPresent"] = File.Exists(wintunDll),
                ["wintunDllSha256"] = FileSha256OrNull(wintunDll),
                ["caPresent"] = File.Exists(AppPaths.PiaCaFile),
            },
            ["service"] = new Dictionary<string, object?>
            {
                ["name"] = ServiceManager.TunnelName,
                ["exists"] = svc.Exists,
                ["status"] = svc.Status,
            },
            ["adapter"] = adapter is null ? null : new Dictionary<string, object?>
            {
                ["name"] = adapter.Name,
                ["description"] = adapter.Description,
                ["status"] = adapter.Status,
                ["ifIndex"] = adapter.IfIndex,
                ["routes"] = NetworkOps.TunnelRouteDestinations(now, adapter.IfIndex),
                ["dns"] = NetworkOps.DnsForInterface(now, adapter.IfIndex),
            },
            ["state"] = state,
            ["routes"] = now.Routes,
            ["dns"] = now.Dns,
            ["ipInterfaces"] = now.IpInterfaces,
            ["ipv6DefaultRoutes"] = now.Ipv6DefaultRoutes,
            ["ipv6BlockRoutes"] = now.Ipv6BlockRoutes,
            ["otherVpnAdapters"] = others.Select(a => new Dictionary<string, object?> { ["name"] = a.Name, ["description"] = a.Description }).ToList(),
            ["publicIp"] = pubIp,
            ["lastErrors"] = AppLog.GetRecentErrors(AppPaths.LogFile, 12),
        };
        _out(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static string? FileSha256OrNull(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }
}
