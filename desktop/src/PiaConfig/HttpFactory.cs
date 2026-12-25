using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace PiaConfig;

/// <summary>
/// Shared HTTP handler settings: IPv4 is preferred for connections (the tunnel is IPv4-only and
/// PIA's endpoints are IPv4), avoiding IPv6 timeouts or leaks on machines with broken IPv6 while
/// still falling back to IPv6 when only IPv6 addresses exist.
/// </summary>
public static class HttpFactory
{
    public static SocketsHttpHandler CreateHandler(bool useProxy, int connectTimeoutMs, bool allowAutoRedirect = false, string? pinnedIp = null)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = useProxy,
            AllowAutoRedirect = allowAutoRedirect,
            ConnectTimeout = TimeSpan.FromMilliseconds(connectTimeoutMs),
        };
        handler.ConnectCallback = async (context, ct) =>
        {
            IPAddress[] addresses;
            if (!string.IsNullOrEmpty(pinnedIp) && IPAddress.TryParse(pinnedIp, out var pinned))
            {
                // Connect to one specific address while keeping TLS SNI/Host as the original hostname.
                addresses = new[] { pinned };
            }
            else if (IPAddress.TryParse(context.DnsEndPoint.Host, out var literal))
            {
                addresses = new[] { literal };
            }
            else
            {
                addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
            }
            var ordered = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .Concat(addresses.Where(a => a.AddressFamily != AddressFamily.InterNetwork))
                .ToArray();
            if (ordered.Length == 0)
                throw new HttpRequestException("no address found for " + context.DnsEndPoint.Host);
            Exception? lastError = null;
            foreach (var address in ordered)
            {
                ct.ThrowIfCancellationRequested();
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (OperationCanceledException)
                {
                    socket.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    socket.Dispose();
                }
            }
            throw lastError ?? new HttpRequestException("could not connect to " + context.DnsEndPoint.Host);
        };
        return handler;
    }
}
