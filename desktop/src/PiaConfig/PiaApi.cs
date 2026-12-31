using System.IO;

using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class PiaStepException : Exception
{
    public string Code { get; }
    public bool RateLimited { get; }

    public PiaStepException(string code, string message, Exception? inner = null, bool rateLimited = false) : base(message, inner)
    {
        Code = code;
        RateLimited = rateLimited;
    }
}

public sealed record ServerEntry(string Ip, string Cn, int Port);

public sealed record MetaServer(string Ip, string Cn);

public sealed class RegionInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public bool Geo { get; init; }
    public List<ServerEntry> AwgServers { get; init; } = new();
    public List<MetaServer> MetaServers { get; init; } = new();
}

public sealed class ServerListResult
{
    public List<RegionInfo> Regions { get; init; } = new();
    public bool FromCache { get; init; }
    public bool UsingFreshCache { get; init; }
    public DateTimeOffset? FetchedAtUtc { get; init; }
}

public sealed class AwgKeyResponse
{
    public string PeerIp { get; init; } = "";
    public string ServerKey { get; init; } = "";
    public string ServerIp { get; init; } = "";
    public int ServerPort { get; init; } = 1338;
    public List<string> DnsServers { get; init; } = new();
    public Dictionary<string, string> Obfuscation { get; init; } = new();
    public string CertSubjectCn { get; init; } = "";
    public string CertIssuer { get; init; } = "";
    public string CertNotAfter { get; init; } = "";
    public string CertSha256 { get; init; } = "";
}

public static class PiaApi
{
    private const string TokenPath = "/api/client/v2/token";
    public const string ServerListV7Url = "https://serverlist.piaservers.net/vpninfo/servers/v7";
    private const string UserAgent = "PiaConfig-Desktop/0.1";

    private static HttpClient NewHttpClient(bool useProxy = false, int timeoutSeconds = 15, string? pinnedIp = null)
    {
        int connectMs = Math.Max(1000, Math.Min(8000, timeoutSeconds * 1000));
        var handler = HttpFactory.CreateHandler(useProxy: useProxy, connectTimeoutMs: connectMs, allowAutoRedirect: false, pinnedIp: pinnedIp);
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    public static string? TryExtractToken(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("token", out var t) &&
                t.ValueKind == JsonValueKind.String &&
                !string.IsNullOrEmpty(t.GetString()))
            {
                return t.GetString();
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    public static List<MetaServer> SelectMetaEndpoints(IEnumerable<RegionInfo> regions, int max)
    {
        var result = new List<MetaServer>();
        if (max <= 0) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var region in regions)
        {
            foreach (var meta in region.MetaServers)
            {
                if (string.IsNullOrWhiteSpace(meta.Ip) || string.IsNullOrWhiteSpace(meta.Cn)) continue;
                if (!seen.Add(meta.Ip + "|" + meta.Cn)) continue;
                result.Add(meta);
                if (result.Count >= max) return result;
            }
        }
        return result;
    }

    private enum TokenCandidateKind { HttpDirect, HttpSystemProxy, HttpResolvedHost, MetaTls }

    private sealed record TokenCandidate(string Label, TokenCandidateKind Kind, string Host, string? Cn = null);

    private sealed record TokenAttempt(string? Token, bool InvalidCredentials, bool Canceled, string Error, Exception? ErrorException, bool RateLimited = false)
    {
        public static TokenAttempt Ok(string token) => new(token, false, false, "", null);
        public static TokenAttempt AuthFailed(string error, Exception? ex = null) => new(null, true, false, error, ex);
        public static TokenAttempt Failed(string error, Exception? ex = null, bool rateLimited = false) => new(null, false, false, error, ex, rateLimited);
        public static TokenAttempt IsCanceled() => new(null, false, true, "", null);
    }

    private sealed record MetaTokenResult(string? Token, bool InvalidCredentials, int Status, string Error, bool RateLimited = false);

    private static List<TokenCandidate> BuildTokenCandidates()
    {
        var list = new List<TokenCandidate>
        {
            new("privateinternetaccess.com", TokenCandidateKind.HttpDirect, "www.privateinternetaccess.com"),
        };
        if (HasSystemProxy("https://www.privateinternetaccess.com/"))
        {
            list.Add(new("privateinternetaccess.com (system proxy)", TokenCandidateKind.HttpSystemProxy, "www.privateinternetaccess.com"));
        }
        // Official PIA clients fall back to piaproxy.net and to the meta servers listed in serverlist v7.
        list.Add(new("www.piaproxy.net", TokenCandidateKind.HttpResolvedHost, "www.piaproxy.net"));
        list.Add(new("apiv2.piaproxy.net", TokenCandidateKind.HttpResolvedHost, "apiv2.piaproxy.net"));
        try
        {
            var cached = ServerListCache.TryRead();
            if (cached is not null)
            {
                var regions = ParseServerList(cached.Value.Raw);
                foreach (var meta in SelectMetaEndpoints(regions, 3))
                {
                    list.Add(new("meta " + meta.Cn + " (" + meta.Ip + ")", TokenCandidateKind.MetaTls, meta.Ip, meta.Cn));
                }
            }
        }
        catch
        {
            // meta endpoints are optional; login still tries the other candidates
        }
        return list;
    }

    private static bool HasSystemProxy(string url)
    {
        try
        {
            var uri = new Uri(url);
            var proxy = HttpClient.DefaultProxy;
            if (proxy is null || proxy.IsBypassed(uri)) return false;
            var resolved = proxy.GetProxy(uri);
            return resolved is not null && !string.Equals(resolved.Host, uri.Host, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string> GetTokenAsync(string username, string password, CancellationToken ct = default)
    {
        Exception? lastException = null;
        bool lastRateLimited = false;
        for (int round = 1; round <= 3; round++)
        {
            if (ct.IsCancellationRequested) break;
            var result = await TokenRoundAsync(username, password, ct).ConfigureAwait(false);
            if (result.Token is not null) return result.Token;
            if (result.InvalidCredentials)
            {
                throw new PiaStepException("PC-2003", "invalid username or password", result.ErrorException);
            }
            lastException = result.ErrorException ?? lastException;
            lastRateLimited = result.RateLimited;
            if (round < 3)
            {
                AppLog.Warn("PC-2003", "all token endpoints failed" + (result.RateLimited ? " (rate limited)" : "") + "; retrying (" + (round + 1).ToString(CultureInfo.InvariantCulture) + "/3)");
                int delayMs = result.RateLimited ? 2000 * round : 1000;
                try
                {
                    await Task.Delay(delayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        if (ct.IsCancellationRequested)
        {
            throw new PiaStepException("PC-2003", "token request cancelled", lastException);
        }
        AppLog.Warn("PC-2003", lastRateLimited
            ? "token request failed on all endpoints: rate limited"
            : "token request failed on all endpoints after retry");
        throw new PiaStepException(
            "PC-2003",
            lastRateLimited ? "token request failed: rate limited on all endpoints" : "token request failed on all endpoints",
            lastException,
            rateLimited: lastRateLimited);
    }

    private sealed record TokenRoundResult(string? Token, bool InvalidCredentials, Exception? ErrorException, bool RateLimited = false);

    private static async Task<TokenRoundResult> TokenRoundAsync(string username, string password, CancellationToken ct)
    {
        var candidates = BuildTokenCandidates();
        using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        raceCts.CancelAfter(TimeSpan.FromSeconds(20));
        var pending = new List<(TokenCandidate Candidate, Task<TokenAttempt> Task)>();
        foreach (var candidate in candidates)
        {
            pending.Add((candidate, RunTokenCandidateAsync(candidate, username, password, raceCts.Token)));
        }
        Exception? lastException = null;
        bool anyFailure = false;
        bool allRateLimited = true;
        while (pending.Count > 0)
        {
            var finished = await Task.WhenAny(pending.Select(p => (Task)p.Task)).ConfigureAwait(false);
            int index = pending.FindIndex(p => ReferenceEquals(p.Task, finished));
            if (index < 0) continue;
            var candidate = pending[index].Candidate;
            pending.RemoveAt(index);
            var attempt = await ((Task<TokenAttempt>)finished).ConfigureAwait(false);
            if (attempt.Canceled) continue;
            if (attempt.Token is not null)
            {
                raceCts.Cancel();
                AppLog.Info("PC-2003", "token request succeeded via " + candidate.Label);
                return new TokenRoundResult(attempt.Token, false, null);
            }
            if (attempt.InvalidCredentials)
            {
                raceCts.Cancel();
                AppLog.Warn("PC-2003", "token endpoint rejected credentials via " + candidate.Label);
                return new TokenRoundResult(null, true, attempt.ErrorException);
            }
            anyFailure = true;
            if (!attempt.RateLimited) allRateLimited = false;
            lastException = attempt.ErrorException ?? lastException;
            AppLog.Warn("PC-2003", "token request failed via " + candidate.Label + ": " + attempt.Error);
        }
        return new TokenRoundResult(null, false, lastException, anyFailure && allRateLimited);
    }

    private static async Task<TokenAttempt> RunTokenCandidateAsync(TokenCandidate candidate, string username, string password, CancellationToken ct)
    {
        try
        {
            return candidate.Kind switch
            {
                TokenCandidateKind.HttpDirect => await TryHttpTokenAsync(candidate.Host, useProxy: false, username, password, TimeSpan.FromSeconds(6), ct).ConfigureAwait(false),
                TokenCandidateKind.HttpSystemProxy => await TryHttpTokenAsync(candidate.Host, useProxy: true, username, password, TimeSpan.FromSeconds(6), ct).ConfigureAwait(false),
                TokenCandidateKind.HttpResolvedHost => await TryResolvedHostTokenAsync(candidate.Host, username, password, ct).ConfigureAwait(false),
                TokenCandidateKind.MetaTls => await TryMetaTokenAsync(candidate.Host, candidate.Cn ?? "", username, password, ct).ConfigureAwait(false),
                _ => TokenAttempt.Failed("unknown candidate"),
            };
        }
        catch (OperationCanceledException)
        {
            return TokenAttempt.IsCanceled();
        }
        catch (Exception ex)
        {
            return ct.IsCancellationRequested ? TokenAttempt.IsCanceled() : TokenAttempt.Failed(DescribeException(ex), ex);
        }
    }

    private static async Task<TokenAttempt> TryHttpTokenAsync(string host, bool useProxy, string username, string password, TimeSpan timeout, CancellationToken ct, string? pinnedIp = null)
    {
        using var localCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        localCts.CancelAfter(timeout);
        try
        {
            int seconds = Math.Max(1, (int)Math.Ceiling(timeout.TotalSeconds));
            using var client = NewHttpClient(useProxy, seconds, pinnedIp);
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = username,
                ["password"] = password,
            });
            using var resp = await client.PostAsync("https://" + host + TokenPath, content, localCts.Token).ConfigureAwait(false);
            int status = (int)resp.StatusCode;
            if (status == 200)
            {
                var body = await resp.Content.ReadAsStringAsync(localCts.Token).ConfigureAwait(false);
                var token = TryExtractToken(body);
                return token is null ? TokenAttempt.Failed("token missing in response") : TokenAttempt.Ok(token);
            }
            if (status == 401 || status == 403) return TokenAttempt.AuthFailed("HTTP " + status.ToString(CultureInfo.InvariantCulture));
            if (status == 429) return TokenAttempt.Failed("HTTP 429 (rate limited)", rateLimited: true);
            return TokenAttempt.Failed("HTTP " + status.ToString(CultureInfo.InvariantCulture));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return TokenAttempt.IsCanceled();
        }
        catch (OperationCanceledException ex)
        {
            return TokenAttempt.Failed("timeout", ex);
        }
        catch (Exception ex)
        {
            return TokenAttempt.Failed(DescribeException(ex), ex);
        }
    }

    private static async Task<TokenAttempt> TryResolvedHostTokenAsync(string host, string username, string password, CancellationToken ct)
    {
        IPAddress[] addresses;
        try
        {
            using var dnsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            dnsCts.CancelAfter(TimeSpan.FromSeconds(4));
            addresses = await Dns.GetHostAddressesAsync(host, dnsCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return TokenAttempt.IsCanceled();
        }
        catch (Exception ex)
        {
            return TokenAttempt.Failed("DNS " + DescribeException(ex), ex);
        }
        var ordered = addresses
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Concat(addresses.Where(a => a.AddressFamily != AddressFamily.InterNetwork))
            .Take(4)
            .ToList();
        if (ordered.Count == 0) return TokenAttempt.Failed("DNS returned no address");
        using var ipCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tasks = ordered
            .Select(ip => TryHttpTokenAsync(host, useProxy: false, username, password, TimeSpan.FromSeconds(5), ipCts.Token, ip.ToString()))
            .ToList();
        var errors = new List<string>();
        Exception? lastEx = null;
        while (tasks.Count > 0)
        {
            var finished = await Task.WhenAny(tasks).ConfigureAwait(false);
            tasks.Remove(finished);
            var attempt = await finished.ConfigureAwait(false);
            if (attempt.Canceled) continue;
            if (attempt.Token is not null || attempt.InvalidCredentials)
            {
                ipCts.Cancel();
                return attempt;
            }
            errors.Add(attempt.Error);
            lastEx = attempt.ErrorException ?? lastEx;
        }
        return TokenAttempt.Failed(string.Join(", ", errors.Distinct()), lastEx);
    }

    private static async Task<TokenAttempt> TryMetaTokenAsync(string ip, string cn, string username, string password, CancellationToken ct)
    {
        var errors = new List<string>();
        Exception? lastEx = null;
        foreach (int port in new[] { 443, 8080 })
        {
            if (ct.IsCancellationRequested) return TokenAttempt.IsCanceled();
            try
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromSeconds(5));
                var result = await MetaTokenPostAsync(ip, port, cn, username, password, attemptCts.Token).ConfigureAwait(false);
                if (result.Token is not null) return TokenAttempt.Ok(result.Token);
                if (result.InvalidCredentials) return TokenAttempt.AuthFailed("HTTP " + result.Status.ToString(CultureInfo.InvariantCulture));
                if (result.RateLimited) return TokenAttempt.Failed("HTTP 429 (rate limited)", rateLimited: true);
                errors.Add(":" + port.ToString(CultureInfo.InvariantCulture) + " " + result.Error);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return TokenAttempt.IsCanceled();
            }
            catch (OperationCanceledException ex)
            {
                lastEx = ex;
                errors.Add(":" + port.ToString(CultureInfo.InvariantCulture) + " timeout");
            }
            catch (Exception ex)
            {
                lastEx = ex;
                errors.Add(":" + port.ToString(CultureInfo.InvariantCulture) + " " + DescribeException(ex));
            }
        }
        return TokenAttempt.Failed(string.Join(", ", errors), lastEx);
    }

    private static async Task<MetaTokenResult> MetaTokenPostAsync(string ip, int port, string cn, string username, string password, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cn)) throw new PiaStepException("PC-2003", "meta server has no certificate name");
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(ip, port, ct).ConfigureAwait(false);
        using var piaRoot = LoadPiaRoot();
        bool nameOk = false;
        bool chainOk = false;
        using var ssl = new SslStream(tcp.GetStream(), false, (sender, certificate, chain, errors) =>
        {
            try
            {
                if (certificate is null) return false;
                using var cert2 = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
                nameOk = CertMatchesHost(cert2, cn);
                if (!nameOk) return false;
                using var c = new X509Chain();
                c.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                c.ChainPolicy.CustomTrustStore.Add(piaRoot);
                c.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                c.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
                chainOk = c.Build(cert2);
                return chainOk;
            }
            catch
            {
                return false;
            }
        });
        try
        {
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = cn,
                EnabledSslProtocols = SslProtocols.None,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            }, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new PiaStepException("PC-2005", "TLS verification failed for " + cn + " (" + ip + ":" + port + ")", ex);
        }
        if (!nameOk || !chainOk)
        {
            throw new PiaStepException("PC-2005", "TLS verification did not succeed for " + cn + " (" + ip + ":" + port + ")");
        }
        var body = "username=" + FormEncode(username) + "&password=" + FormEncode(password);
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head = new StringBuilder();
        head.Append("POST ").Append(TokenPath).Append(" HTTP/1.1\r\n");
        head.Append("Host: ").Append(cn).Append("\r\n");
        head.Append("User-Agent: ").Append(UserAgent).Append("\r\n");
        head.Append("Accept: */*\r\n");
        head.Append("Content-Type: application/x-www-form-urlencoded\r\n");
        head.Append("Content-Length: ").Append(bodyBytes.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        head.Append("Connection: close\r\n\r\n");
        await ssl.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), ct).ConfigureAwait(false);
        await ssl.WriteAsync(bodyBytes, ct).ConfigureAwait(false);
        await ssl.FlushAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buf = new byte[4096];
        while (true)
        {
            int n = await ssl.ReadAsync(buf, ct).ConfigureAwait(false);
            if (n <= 0) break;
            ms.Write(buf, 0, n);
            if (ms.Length > 128 * 1024) break;
        }
        var (status, responseBody) = ParseHttpResponse(ms.ToArray());
        if (status == 200)
        {
            var token = TryExtractToken(responseBody);
            return token is null
                ? new MetaTokenResult(null, false, status, "token missing in response")
                : new MetaTokenResult(token, false, status, "");
        }
        if (status == 401 || status == 403)
        {
            return new MetaTokenResult(null, true, status, "HTTP " + status.ToString(CultureInfo.InvariantCulture));
        }
        if (status == 429) return new MetaTokenResult(null, false, status, "HTTP 429 (rate limited)", true);
        return new MetaTokenResult(null, false, status, "HTTP " + status.ToString(CultureInfo.InvariantCulture));
    }

    private static string FormEncode(string value) => Uri.EscapeDataString(value).Replace("%20", "+");

    private static string DescribeException(Exception ex)
    {
        Exception current = ex;
        while (current is AggregateException agg && agg.InnerExceptions.Count > 0) current = agg.InnerExceptions[0];
        int depth = 0;
        while (current.InnerException is not null && depth < 4)
        {
            current = current.InnerException;
            depth++;
        }
        var message = (current.Message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (message.Length > 100) message = message.Substring(0, 100) + "…";
        return message.Length == 0 ? current.GetType().Name : current.GetType().Name + ": " + message;
    }

    private static int _backgroundServerListRefreshActive;

    public static async Task<ServerListResult> GetServerListAsync(CancellationToken ct = default, bool forceNetworkRefresh = false)
    {
        if (!forceNetworkRefresh)
        {
            var cached = ServerListCache.TryRead();
            if (cached is not null && ServerListCache.IsFresh(cached.Value.FetchedAtUtc, DateTimeOffset.UtcNow))
            {
                try
                {
                    var regions = ParseServerList(cached.Value.Raw);
                    if (regions.Count > 0)
                    {
                        StartBackgroundServerListRefresh();
                        return new ServerListResult
                        {
                            Regions = regions,
                            FromCache = true,
                            UsingFreshCache = true,
                            FetchedAtUtc = cached.Value.FetchedAtUtc,
                        };
                    }
                }
                catch
                {
                    // corrupt fresh cache falls through to a network fetch
                }
            }
        }
        Exception? lastError = null;
        foreach (var useProxy in new[] { false, true })
        {
            try
            {
                using var client = NewHttpClient(useProxy, timeoutSeconds: 8);
                var text = await client.GetStringAsync(ServerListV7Url, ct);
                var list = ParseServerList(text);
                var now = DateTimeOffset.UtcNow;
                ServerListCache.Write(text, now);
                return new ServerListResult { Regions = list, FromCache = false, FetchedAtUtc = now };
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or PiaStepException or JsonException)
            {
                lastError = ex;
                AppLog.Warn("PC-2002", "serverlist v7 fetch failed (" + ex.GetType().Name + (useProxy ? ", system proxy" : ", direct") + "); " + (useProxy ? "trying cached copy" : "trying system proxy"));
            }
        }
        var cachedFallback = ServerListCache.TryRead();
        if (cachedFallback is not null)
        {
            try
            {
                return new ServerListResult
                {
                    Regions = ParseServerList(cachedFallback.Value.Raw),
                    FromCache = true,
                    FetchedAtUtc = cachedFallback.Value.FetchedAtUtc,
                };
            }
            catch
            {
            }
        }
        throw new PiaStepException("PC-2002", "serverlist v7 unavailable and no valid cached copy", lastError);
    }

    private static void StartBackgroundServerListRefresh()
    {
        if (Interlocked.CompareExchange(ref _backgroundServerListRefreshActive, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var result = await GetServerListAsync(CancellationToken.None, forceNetworkRefresh: true).ConfigureAwait(false);
                if (result.FromCache)
                {
                    AppLog.Warn("PC-2002", "background server list refresh failed; keeping cached copy");
                }
                else
                {
                    AppLog.Info("PC-2002", "background server list cache refreshed");
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("PC-2002", "background server list refresh failed: " + ex.GetType().Name);
            }
            finally
            {
                Interlocked.Exchange(ref _backgroundServerListRefreshActive, 0);
            }
        });
    }

    public static List<RegionInfo> ParseServerList(string text)
    {
        var firstLine = text.Replace("\r", "").Split('\n')[0].Trim().TrimStart('\uFEFF');
        using var doc = JsonDocument.Parse(firstLine);
        var result = new List<RegionInfo>();
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
        if (!doc.RootElement.TryGetProperty("regions", out var regions) || regions.ValueKind != JsonValueKind.Array) return result;

        foreach (var r in regions.EnumerateArray())
        {
            if (r.ValueKind != JsonValueKind.Object) continue;
            var id = GetString(r, "id");
            var name = GetString(r, "name");
            var country = GetString(r, "country");
            var geo = r.TryGetProperty("geo", out var geoEl) && geoEl.ValueKind == JsonValueKind.True;
            var awgServers = ReadAwgServers(r);
            var metaServers = ReadMetaServers(r);
            result.Add(new RegionInfo { Id = id, Name = name, Country = country, Geo = geo, AwgServers = awgServers, MetaServers = metaServers });
        }
        return result;
    }

    private static List<ServerEntry> ReadAwgServers(JsonElement region)
    {
        var result = new List<ServerEntry>();
        if (!region.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Object ||
            !servers.TryGetProperty("awg", out var awg))
        {
            return result;
        }
        if (awg.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in awg.EnumerateArray())
            {
                if (s.ValueKind != JsonValueKind.Object) continue;
                var ip = GetString(s, "ip");
                var cn = GetString(s, "cn");
                int port = 1338;
                if (s.TryGetProperty("port", out var sp) && sp.ValueKind == JsonValueKind.Number && sp.TryGetInt32(out var p)) port = p;
                if (ip.Length > 0 && cn.Length > 0) result.Add(new ServerEntry(ip, cn, port));
            }
        }
        else if (awg.ValueKind == JsonValueKind.Object)
        {
            var ip = GetString(awg, "ip");
            var cn = GetString(awg, "cn");
            int port = 1338;
            if (awg.TryGetProperty("port", out var sp) && sp.ValueKind == JsonValueKind.Number && sp.TryGetInt32(out var p)) port = p;
            if (ip.Length > 0 && cn.Length > 0) result.Add(new ServerEntry(ip, cn, port));
        }
        return result;
    }

    private static List<MetaServer> ReadMetaServers(JsonElement region)
    {
        var result = new List<MetaServer>();
        if (!region.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Object ||
            !servers.TryGetProperty("meta", out var meta))
        {
            return result;
        }
        if (meta.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in meta.EnumerateArray())
            {
                if (s.ValueKind != JsonValueKind.Object) continue;
                var ip = GetString(s, "ip");
                var cn = GetString(s, "cn");
                if (ip.Length > 0 && cn.Length > 0) result.Add(new MetaServer(ip, cn));
            }
        }
        else if (meta.ValueKind == JsonValueKind.Object)
        {
            var ip = GetString(meta, "ip");
            var cn = GetString(meta, "cn");
            if (ip.Length > 0 && cn.Length > 0) result.Add(new MetaServer(ip, cn));
        }
        return result;
    }

    public static X509Certificate2 LoadPiaRoot()
    {
        try
        {
            var path = AppPaths.PiaCaFile;
            if (!File.Exists(path))
            {
                throw new PiaStepException("PC-2005", "PIA CA certificate file is missing next to the executable");
            }
            var pem = File.ReadAllText(path);
            var b64 = string.Concat(
                pem.Replace("\r", "").Split('\n')
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal)));
            var der = Convert.FromBase64String(b64);
            return X509CertificateLoader.LoadCertificate(der);
        }
        catch (PiaStepException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PiaStepException("PC-2005", "failed to load the PIA CA certificate", ex);
        }
    }

    public static bool CertMatchesHost(X509Certificate2 cert, string host)
    {
        var sanDns = new List<string>();
        foreach (var ext in cert.Extensions)
        {
            if (ext is X509SubjectAlternativeNameExtension san)
            {
                foreach (var name in san.EnumerateDnsNames())
                {
                    sanDns.Add(name);
                }
            }
        }
        if (sanDns.Count > 0)
        {
            return sanDns.Any(n => HostMatchesPattern(n, host));
        }
        var cn = cert.GetNameInfo(X509NameType.SimpleName, false);
        return !string.IsNullOrEmpty(cn) && HostMatchesPattern(cn, host);
    }

    private static bool HostMatchesPattern(string pattern, string host)
    {
        pattern = pattern.Trim().TrimEnd('.').ToLowerInvariant();
        host = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (pattern == host) return true;
        if (pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            var suffix = pattern.Substring(1);
            if (!host.EndsWith(suffix, StringComparison.Ordinal)) return false;
            var prefix = host.Substring(0, host.Length - suffix.Length);
            return prefix.Length > 0 && !prefix.Contains('.');
        }
        return false;
    }

    public static async Task<AwgKeyResponse> AddAwgKeyAsync(ServerEntry server, string pubKeyB64, string token, X509Certificate2 piaRoot, CancellationToken ct = default)
    {
        using var tcp = new TcpClient();
        using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connectCts.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                await tcp.ConnectAsync(server.Ip, server.Port, connectCts.Token);
            }
            catch (Exception ex)
            {
                throw new PiaStepException("PC-2004", $"TCP connect to {server.Ip}:{server.Port} failed", ex);
            }
        }

        bool nameOk = false;
        bool chainOk = false;
        string certSubject = "";
        string certIssuer = "";
        string certNotAfter = "";
        string certSha = "";

        using var ssl = new SslStream(tcp.GetStream(), false, (sender, certificate, chain, errors) =>
        {
            try
            {
                if (certificate is null) return false;
                using var cert2 = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
                certSubject = cert2.GetNameInfo(X509NameType.SimpleName, false) ?? "";
                certIssuer = cert2.GetNameInfo(X509NameType.SimpleName, true) ?? "";
                certNotAfter = cert2.NotAfter.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                certSha = Convert.ToHexString(SHA256.HashData(cert2.RawData)).ToLowerInvariant();
                nameOk = CertMatchesHost(cert2, server.Cn);
                if (!nameOk) return false;
                using var c = new X509Chain();
                c.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                c.ChainPolicy.CustomTrustStore.Add(piaRoot);
                c.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                c.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
                chainOk = c.Build(cert2);
                return chainOk;
            }
            catch
            {
                return false;
            }
        });

        using (var authCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            authCts.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = server.Cn,
                    EnabledSslProtocols = SslProtocols.None,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                }, authCts.Token);
            }
            catch (Exception ex)
            {
                throw new PiaStepException("PC-2005", $"TLS verification failed for {server.Cn} ({server.Ip}:{server.Port}); token not sent", ex);
            }
        }
        if (!nameOk || !chainOk)
        {
            throw new PiaStepException("PC-2005", "TLS verification did not succeed; token not sent");
        }

        // The token is only placed on the wire after the certificate chain and cn have been verified.
        var path = "/add-awg-key?pubkey=" + Uri.EscapeDataString(pubKeyB64) + "&pt=" + Uri.EscapeDataString(token);
        var request = "GET " + path + " HTTP/1.1\r\nHost: " + server.Cn + "\r\nUser-Agent: PIA/3.8.0\r\nAccept: */*\r\nConnection: close\r\n\r\n";
        var reqBytes = Encoding.ASCII.GetBytes(request);

        using var opCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        opCts.CancelAfter(TimeSpan.FromSeconds(15));
        byte[] raw;
        try
        {
            await ssl.WriteAsync(reqBytes, opCts.Token);
            await ssl.FlushAsync(opCts.Token);
            using var ms = new MemoryStream();
            var buf = new byte[4096];
            while (true)
            {
                int n = await ssl.ReadAsync(buf, opCts.Token);
                if (n <= 0) break;
                ms.Write(buf, 0, n);
                if (ms.Length > 128 * 1024) break;
            }
            raw = ms.ToArray();
        }
        catch (Exception ex) when (ex is not PiaStepException)
        {
            throw new PiaStepException("PC-2006", "add-awg-key request failed", ex);
        }

        var (status, body) = ParseHttpResponse(raw);
        if (status != 200)
        {
            throw new PiaStepException("PC-2006", "add-awg-key returned HTTP " + status.ToString(CultureInfo.InvariantCulture));
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new PiaStepException("PC-2006", "add-awg-key response was not an object");
            var statusField = GetString(root, "status");
            if (statusField != "OK") throw new PiaStepException("PC-2006", "add-awg-key status was not OK");
            var peerIp = GetString(root, "peer_ip");
            var serverKey = GetString(root, "server_key");
            var serverIp = GetString(root, "server_ip");
            int serverPort = server.Port;
            if (root.TryGetProperty("server_port", out var sp) && sp.ValueKind == JsonValueKind.Number && sp.TryGetInt32(out var port) && port > 0) serverPort = port;
            var dns = new List<string>();
            if (root.TryGetProperty("dns_servers", out var ds) && ds.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in ds.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(d.GetString())) dns.Add(d.GetString()!);
                }
            }
            var obf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("obfuscation", out var ob) && ob.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in ob.EnumerateObject())
                {
                    obf[prop.Name] = ElementToRawString(prop.Value);
                }
            }
            if (string.IsNullOrEmpty(peerIp) || string.IsNullOrEmpty(serverKey))
            {
                throw new PiaStepException("PC-2006", "add-awg-key response missing peer_ip or server_key");
            }
            return new AwgKeyResponse
            {
                PeerIp = peerIp,
                ServerKey = serverKey,
                ServerIp = string.IsNullOrEmpty(serverIp) ? server.Ip : serverIp,
                ServerPort = serverPort,
                DnsServers = dns,
                Obfuscation = obf,
                CertSubjectCn = certSubject,
                CertIssuer = certIssuer,
                CertNotAfter = certNotAfter,
                CertSha256 = certSha,
            };
        }
        catch (PiaStepException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new PiaStepException("PC-2006", "add-awg-key response could not be parsed", ex);
        }
    }

    private static string ElementToRawString(JsonElement el)
    {
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString() ?? "",
            JsonValueKind.Number => el.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => "",
            _ => el.GetRawText(),
        };
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : "";
    }

    private static (int Status, string Body) ParseHttpResponse(byte[] raw)
    {
        int headerEnd = -1;
        for (int i = 0; i + 3 < raw.Length; i++)
        {
            if (raw[i] == 13 && raw[i + 1] == 10 && raw[i + 2] == 13 && raw[i + 3] == 10)
            {
                headerEnd = i;
                break;
            }
        }
        if (headerEnd < 0) throw new PiaStepException("PC-2006", "malformed HTTP response from server");
        var head = Encoding.ASCII.GetString(raw, 0, headerEnd);
        var lines = head.Split("\r\n");
        var statusParts = lines[0].Split(' ');
        if (statusParts.Length < 2 || !int.TryParse(statusParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var status))
        {
            throw new PiaStepException("PC-2006", "malformed HTTP status line from server");
        }
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int idx = lines[i].IndexOf(':');
            if (idx > 0)
            {
                headers[lines[i].Substring(0, idx).Trim()] = lines[i].Substring(idx + 1).Trim();
            }
        }
        var bodyBytes = new byte[raw.Length - (headerEnd + 4)];
        Buffer.BlockCopy(raw, headerEnd + 4, bodyBytes, 0, bodyBytes.Length);
        if (headers.TryGetValue("Transfer-Encoding", out var te) && te.Contains("chunked", StringComparison.OrdinalIgnoreCase))
        {
            bodyBytes = DecodeChunked(bodyBytes);
        }
        return (status, Encoding.UTF8.GetString(bodyBytes));
    }

    private static byte[] DecodeChunked(byte[] data)
    {
        using var ms = new MemoryStream();
        int pos = 0;
        while (pos < data.Length)
        {
            int lineEnd = -1;
            for (int i = pos; i + 1 < data.Length; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10)
                {
                    lineEnd = i;
                    break;
                }
            }
            if (lineEnd < 0) break;
            var sizeLine = Encoding.ASCII.GetString(data, pos, lineEnd - pos).Trim();
            int semi = sizeLine.IndexOf(';');
            if (semi >= 0) sizeLine = sizeLine.Substring(0, semi);
            if (!int.TryParse(sizeLine, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var size) || size <= 0) break;
            pos = lineEnd + 2;
            if (pos + size > data.Length) size = data.Length - pos;
            ms.Write(data, pos, size);
            pos += size + 2;
        }
        return ms.ToArray();
    }
}
