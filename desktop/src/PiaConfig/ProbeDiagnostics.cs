using System.IO;
using System.Net.Http;
using System.Net.Sockets;

namespace PiaConfig;

/// <summary>
/// Formats probe failures using only safe categories (exception type, socket error, HTTP request
/// error) and elapsed milliseconds. Exception messages are not logged because they can contain
/// IP addresses.
/// </summary>
public static class ProbeDiagnostics
{
    public static string Describe(Exception ex)
    {
        if (ex is OperationCanceledException || ex is TimeoutException) return "timeout";
        if (ex is HttpRequestException httpEx)
        {
            string category = httpEx.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "http-dns",
                HttpRequestError.ConnectionError => "http-connect",
                HttpRequestError.SecureConnectionError => "http-tls",
                HttpRequestError.HttpProtocolError => "http-protocol",
                HttpRequestError.ProxyTunnelError => "http-proxy",
                HttpRequestError.ResponseEnded => "http-ended",
                HttpRequestError.InvalidResponse => "http-invalid",
                _ => "http-error",
            };
            return category + ClassifyInner(httpEx.InnerException);
        }
        if (ex is SocketException socketEx) return "socket-" + socketEx.SocketErrorCode;
        if (ex is IOException ioEx && ioEx.InnerException is not null) return "io-" + Describe(ioEx.InnerException);
        return "exception-" + ex.GetType().Name;
    }

    private static string ClassifyInner(Exception? inner)
    {
        if (inner is null) return "";
        if (inner is SocketException socketEx) return ":" + socketEx.SocketErrorCode;
        if (inner is OperationCanceledException) return ":timeout";
        return ":" + inner.GetType().Name;
    }
}
