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

    public PiaStepException(string code, string message, Exception? inner = null) : base(message, inner)
    {
        Code = code;
    }
}

public sealed record ServerEntry(string Ip, string Cn, int Port);

public sealed class RegionInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public bool Geo { get; init; }
    public List<ServerEntry> AwgServers { get; init; } = new();
}

public sealed class ServerListResult
{
    public List<RegionInfo> Regions { get; init; } = new();
    public bool FromCache { get; init; }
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
    private const string TokenUrl = "https://www.privateinternetaccess.com/api/client/v2/token";
    public const string ServerListV7Url = "https://serverlist.piaservers.net/vpninfo/servers/v7";
    private const string UserAgent = "PiaConfig-Desktop/0.1";

    private static HttpClient NewHttpClient(bool useProxy = false, int timeoutSeconds = 15)
    {
        var handler = HttpFactory.CreateHandler(useProxy: useProxy, connectTimeoutMs: 8000, allowAutoRedirect: false);
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    private static bool IsNetworkFailure(Exception ex)
    {
        return ex is HttpRequestException or TaskCanceledException or OperationCanceledException ||
               ex.InnerException is HttpRequestException or TaskCanceledException or OperationCanceledException;
    }

    public static async Task<string> GetTokenAsync(string username, string password, CancellationToken ct = default)
    {
        try
        {
            return await RequestTokenAsync(username, password, useProxy: false, ct);
        }
        catch (PiaStepException ex) when (IsNetworkFailure(ex) && !ct.IsCancellationRequested)
        {
            AppLog.Warn("PC-2003", "direct token request failed (" + ex.Message + "); retrying with system proxy");
            return await RequestTokenAsync(username, password, useProxy: true, ct);
        }
    }

    private static async Task<string> RequestTokenAsync(string username, string password, bool useProxy, CancellationToken ct)
    {
        using var client = NewHttpClient(useProxy, timeoutSeconds: 10);
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
        });
        HttpResponseMessage resp;
        try
        {
            resp = await client.PostAsync(TokenUrl, content, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            throw new PiaStepException("PC-2003", "token request failed (network error or timeout)", ex);
        }
        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var code = (int)resp.StatusCode;
                var detail = code == 429
                    ? "token endpoint returned HTTP 429 (rate limited; wait a minute and try again)"
                    : "token endpoint returned HTTP " + code.ToString(CultureInfo.InvariantCulture);
                throw new PiaStepException("PC-2003", detail);
            }
            var text = await resp.Content.ReadAsStringAsync(ct);
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("token", out var t) &&
                    t.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrEmpty(t.GetString()))
                {
                    return t.GetString()!;
                }
            }
            catch (JsonException)
            {
            }
            throw new PiaStepException("PC-2003", "token missing in response");
        }
    }

    public static async Task<ServerListResult> GetServerListAsync(CancellationToken ct = default)
    {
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
        var cached = ServerListCache.TryRead();
        if (cached is not null)
        {
            try
            {
                return new ServerListResult
                {
                    Regions = ParseServerList(cached.Value.Raw),
                    FromCache = true,
                    FetchedAtUtc = cached.Value.FetchedAtUtc,
                };
            }
            catch
            {
            }
        }
        throw new PiaStepException("PC-2002", "serverlist v7 unavailable and no valid cached copy", lastError);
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
            var awgServers = new List<ServerEntry>();
            if (r.TryGetProperty("servers", out var servers) && servers.ValueKind == JsonValueKind.Object &&
                servers.TryGetProperty("awg", out var awg))
            {
                if (awg.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in awg.EnumerateArray())
                    {
                        if (s.ValueKind != JsonValueKind.Object) continue;
                        var ip = GetString(s, "ip");
                        var cn = GetString(s, "cn");
                        int port = 1338;
                        if (s.TryGetProperty("port", out var sp) && sp.ValueKind == JsonValueKind.Number && sp.TryGetInt32(out var p)) port = p;
                        if (ip.Length > 0 && cn.Length > 0) awgServers.Add(new ServerEntry(ip, cn, port));
                    }
                }
                else if (awg.ValueKind == JsonValueKind.Object)
                {
                    var ip = GetString(awg, "ip");
                    var cn = GetString(awg, "cn");
                    int port = 1338;
                    if (awg.TryGetProperty("port", out var sp) && sp.ValueKind == JsonValueKind.Number && sp.TryGetInt32(out var p)) port = p;
                    if (ip.Length > 0 && cn.Length > 0) awgServers.Add(new ServerEntry(ip, cn, port));
                }
            }
            result.Add(new RegionInfo { Id = id, Name = name, Country = country, Geo = geo, AwgServers = awgServers });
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
