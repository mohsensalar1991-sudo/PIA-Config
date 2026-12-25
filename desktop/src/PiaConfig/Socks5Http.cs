using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PiaConfig;

public sealed record ProbeResult(bool Ok, int StatusCode, long ElapsedMs, string Error);

/// <summary>Minimal SOCKS5 client that issues one HTTP GET through a local proxy and measures the request latency.</summary>
public static class Socks5Http
{
    public static byte[] BuildGreeting() => new byte[] { 5, 1, 0 };

    public static byte[] BuildConnectRequest(string host, int port)
    {
        var hostBytes = Encoding.ASCII.GetBytes(host);
        if (hostBytes.Length == 0 || hostBytes.Length > 255) throw new ArgumentException("invalid host name length");
        var req = new byte[7 + hostBytes.Length];
        req[0] = 5;
        req[1] = 1;
        req[2] = 0;
        req[3] = 3;
        req[4] = (byte)hostBytes.Length;
        Buffer.BlockCopy(hostBytes, 0, req, 5, hostBytes.Length);
        req[5 + hostBytes.Length] = (byte)(port >> 8);
        req[6 + hostBytes.Length] = (byte)(port & 0xFF);
        return req;
    }

    /// <summary>
    /// Opens a TCP stream to targetHost:targetPort through a local SOCKS5 proxy. The returned
    /// NetworkStream owns the socket and can be used by SocketsHttpHandler.ConnectCallback.
    /// </summary>
    public static async Task<Stream> ConnectViaSocks5Async(
        string proxyHost, int proxyPort, string targetHost, int targetPort, CancellationToken ct)
    {
        Socket? socket = null;
        NetworkStream? stream = null;
        try
        {
            var proxyIp = IPAddress.TryParse(proxyHost, out var parsed) ? parsed : IPAddress.Loopback;
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(new IPEndPoint(proxyIp, proxyPort), ct);
            stream = new NetworkStream(socket, ownsSocket: true);
            var greeting = BuildGreeting();
            await stream.WriteAsync(greeting, ct);
            var greetingReply = await ReadExactAsync(stream, 2, ct);
            if (greetingReply[0] != 5 || greetingReply[1] != 0)
            {
                throw new IOException("SOCKS5 greeting rejected");
            }
            var request = BuildConnectRequest(targetHost, targetPort);
            await stream.WriteAsync(request, ct);
            var head = await ReadExactAsync(stream, 4, ct);
            if (head[0] != 5) throw new IOException("bad SOCKS5 reply");
            if (head[1] != 0) throw new IOException("SOCKS5 connect error " + head[1]);
            int addrLen;
            if (head[3] == 1) addrLen = 4;
            else if (head[3] == 4) addrLen = 16;
            else if (head[3] == 3)
            {
                var lenByte = await ReadExactAsync(stream, 1, ct);
                addrLen = lenByte[0];
            }
            else
            {
                throw new IOException("unsupported SOCKS5 address type");
            }
            await ReadExactAsync(stream, addrLen + 2, ct);
            return stream;
        }
        catch
        {
            stream?.Dispose();
            socket?.Dispose();
            throw;
        }
    }

    public static async Task<ProbeResult> ProbeAsync(
        string proxyHost, int proxyPort, string targetHost, int targetPort, string path, int timeoutMs, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(proxyHost, proxyPort, cts.Token);
            using var stream = tcp.GetStream();

            var greeting = BuildGreeting();
            await stream.WriteAsync(greeting, cts.Token);
            var greetingReply = await ReadExactAsync(stream, 2, cts.Token);
            if (greetingReply[0] != 5 || greetingReply[1] != 0)
            {
                return new ProbeResult(false, 0, sw.ElapsedMilliseconds, "SOCKS5 greeting rejected");
            }

            var request = BuildConnectRequest(targetHost, targetPort);
            await stream.WriteAsync(request, cts.Token);
            var head = await ReadExactAsync(stream, 4, cts.Token);
            if (head[0] != 5) return new ProbeResult(false, 0, sw.ElapsedMilliseconds, "bad SOCKS5 reply");
            if (head[1] != 0) return new ProbeResult(false, 0, sw.ElapsedMilliseconds, "SOCKS5 connect error " + head[1]);
            int addrLen;
            if (head[3] == 1) addrLen = 4;
            else if (head[3] == 4) addrLen = 16;
            else if (head[3] == 3)
            {
                var lenByte = await ReadExactAsync(stream, 1, cts.Token);
                addrLen = lenByte[0];
            }
            else
            {
                return new ProbeResult(false, 0, sw.ElapsedMilliseconds, "unsupported SOCKS5 address type");
            }
            await ReadExactAsync(stream, addrLen + 2, cts.Token);

            var http = Encoding.ASCII.GetBytes(
                "GET " + path + " HTTP/1.1\r\nHost: " + targetHost + "\r\nUser-Agent: PiaConfig-HealthTest/0.2\r\nAccept: */*\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(http, cts.Token);

            using var ms = new MemoryStream();
            var buffer = new byte[4096];
            int status = 0;
            bool headersDone = false;
            while (true)
            {
                int n = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cts.Token);
                if (n <= 0) break;
                ms.Write(buffer, 0, n);
                var text = Encoding.ASCII.GetString(ms.ToArray());
                int headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd >= 0)
                {
                    var statusLine = text.Substring(0, headerEnd).Split("\r\n")[0];
                    var parts = statusLine.Split(' ');
                    if (parts.Length >= 2) int.TryParse(parts[1], out status);
                    headersDone = true;
                    break;
                }
                if (ms.Length > 32768) break;
            }
            var elapsed = sw.ElapsedMilliseconds;
            if (!headersDone)
            {
                return new ProbeResult(false, 0, elapsed, ct.IsCancellationRequested ? "canceled" : "no HTTP response within timeout");
            }
            bool ok = status >= 200 && status < 400;
            return new ProbeResult(ok, status, elapsed, ok ? "" : "HTTP " + status);
        }
        catch (OperationCanceledException)
        {
            var reason = ct.IsCancellationRequested ? "canceled" : "timeout";
            return new ProbeResult(false, 0, sw.ElapsedMilliseconds, reason);
        }
        catch (Exception ex)
        {
            return new ProbeResult(false, 0, sw.ElapsedMilliseconds, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        int read = 0;
        while (read < count)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read, count - read), ct);
            if (n <= 0) throw new IOException("connection closed by proxy");
            read += n;
        }
        return buffer;
    }
}
