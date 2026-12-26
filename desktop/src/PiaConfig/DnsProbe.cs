using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace PiaConfig;

public sealed class DnsProbeFailure
{
    public int ServerIndex { get; init; }
    public int Attempt { get; init; }
    public string Error { get; init; } = "";
    public long ElapsedMs { get; init; }
}

public sealed class DnsProbeResult
{
    public bool Ok { get; init; }
    public long ElapsedMs { get; init; }
    public int ServerCount { get; init; }
    public int AttemptsPerServer { get; init; }
    public string Error { get; init; } = "";
    public List<DnsProbeFailure> Failures { get; init; } = new();
}

/// <summary>
/// Direct UDP DNS probe sent to the tunnel's own DNS servers. It bypasses the Windows DNS client
/// cache (and hosts file), so an answer cached before the tunnel stopped working cannot be
/// mistaken for a working tunnel data path. Each server gets multiple attempts within the total
/// timeout budget because tunnel latency and UDP packet loss can drop a single query.
/// </summary>
public static class DnsProbe
{
    public const int DnsPort = 53;
    public const int DefaultAttempts = 3;

    public static byte[] BuildQuery(string host, ushort transactionId)
    {
        var labels = (host ?? "").Trim().TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length == 0) throw new ArgumentException("host is empty", nameof(host));
        int nameLength = 1;
        foreach (var label in labels)
        {
            if (label.Length == 0 || label.Length > 63) throw new ArgumentException("invalid DNS label", nameof(host));
            nameLength += label.Length + 1;
        }
        if (nameLength > 255) throw new ArgumentException("host name is too long", nameof(host));
        var packet = new byte[12 + nameLength + 4];
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(0, 2), transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2, 2), 0x0100); // standard query, recursion desired
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(4, 2), 1); // QDCOUNT
        int pos = 12;
        foreach (var label in labels)
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            packet[pos++] = (byte)bytes.Length;
            Array.Copy(bytes, 0, packet, pos, bytes.Length);
            pos += bytes.Length;
        }
        packet[pos++] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(pos, 2), 1); // QTYPE A
        pos += 2;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(pos, 2), 1); // QCLASS IN
        return packet;
    }

    public static bool IsValidResponse(ReadOnlySpan<byte> response, ushort transactionId)
    {
        if (response.Length < 12) return false;
        if (BinaryPrimitives.ReadUInt16BigEndian(response.Slice(0, 2)) != transactionId) return false;
        ushort flags = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(2, 2));
        bool isResponse = (flags & 0x8000) != 0;
        int rcode = flags & 0x000F;
        if (!isResponse || rcode != 0) return false;
        ushort qdcount = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(4, 2));
        ushort ancount = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(6, 2));
        return qdcount >= 1 && ancount > 0;
    }

    public static List<IPAddress> SelectServers(IEnumerable<string>? dnsServers)
    {
        var result = new List<IPAddress>();
        if (dnsServers is null) return result;
        foreach (var raw in dnsServers)
        {
            var text = (raw ?? "").Trim();
            if (text.Length == 0) continue;
            if (!IPAddress.TryParse(text, out var ip)) continue;
            if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
            if (result.Any(existing => existing.Equals(ip))) continue;
            result.Add(ip);
        }
        return result;
    }

    public static async Task<bool> QueryAsync(string host, IReadOnlyList<IPAddress> servers, int timeoutMs, CancellationToken ct = default)
    {
        var result = await QueryDetailedAsync(host, servers, timeoutMs, DefaultAttempts, DnsPort, ct);
        return result.Ok;
    }

    public static async Task<DnsProbeResult> QueryDetailedAsync(
        string host,
        IReadOnlyList<IPAddress> servers,
        int timeoutMs,
        int attempts = DefaultAttempts,
        int port = DnsPort,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        int budget = Math.Max(200, timeoutMs);
        int attemptsPerServer = Math.Max(1, attempts);
        if (servers.Count == 0)
        {
            return new DnsProbeResult
            {
                Ok = false,
                ElapsedMs = 0,
                ServerCount = 0,
                AttemptsPerServer = attemptsPerServer,
                Error = "no-dns-servers",
            };
        }
        using var totalCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        totalCts.CancelAfter(budget);
        var failures = new List<DnsProbeFailure>();
        var failureGate = new object();
        var tasks = new List<Task<bool>>();

        async Task<bool> RunServerAsync(IPAddress server, int serverIndex)
        {
            var serverSw = Stopwatch.StartNew();
            for (int attempt = 1; attempt <= attemptsPerServer; attempt++)
            {
                int remaining = budget - (int)serverSw.ElapsedMilliseconds;
                if (remaining <= 150 || totalCts.IsCancellationRequested) break;
                int leftAttempts = attemptsPerServer - attempt + 1;
                int attemptTimeout = Math.Max(150, remaining / Math.Max(1, leftAttempts));
                var outcome = await QueryServerAttemptAsync(host, server, port, attemptTimeout, totalCts.Token);
                if (outcome.Ok) return true;
                lock (failureGate)
                {
                    failures.Add(new DnsProbeFailure
                    {
                        ServerIndex = serverIndex,
                        Attempt = attempt,
                        Error = outcome.Error,
                        ElapsedMs = outcome.ElapsedMs,
                    });
                }
            }
            return false;
        }

        List<DnsProbeFailure> SnapshotFailures()
        {
            lock (failureGate)
            {
                return failures.OrderBy(f => f.ServerIndex).ThenBy(f => f.Attempt).ToList();
            }
        }

        for (int i = 0; i < servers.Count; i++)
        {
            int serverIndex = i + 1;
            tasks.Add(RunServerAsync(servers[i], serverIndex));
        }
        while (tasks.Count > 0)
        {
            var done = await Task.WhenAny(tasks);
            tasks.Remove(done);
            bool ok;
            try { ok = await done; } catch { ok = false; }
            if (ok)
            {
                try { totalCts.Cancel(); } catch { }
                try { await Task.WhenAll(tasks); } catch { }
                return new DnsProbeResult
                {
                    Ok = true,
                    ElapsedMs = sw.ElapsedMilliseconds,
                    ServerCount = servers.Count,
                    AttemptsPerServer = attemptsPerServer,
                    Failures = SnapshotFailures(),
                };
            }
        }
        var ordered = SnapshotFailures();
        return new DnsProbeResult
        {
            Ok = false,
            ElapsedMs = sw.ElapsedMilliseconds,
            ServerCount = servers.Count,
            AttemptsPerServer = attemptsPerServer,
            Error = ordered.Count == 0 ? "timeout" : "",
            Failures = ordered,
        };
    }

    private readonly record struct DnsAttemptOutcome(bool Ok, string Error, long ElapsedMs);

    private static async Task<DnsAttemptOutcome> QueryServerAttemptAsync(string host, IPAddress server, int port, int timeoutMs, CancellationToken totalToken)
    {
        var sw = Stopwatch.StartNew();
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(totalToken);
        attemptCts.CancelAfter(Math.Max(100, timeoutMs));
        try
        {
            ushort id = (ushort)RandomNumberGenerator.GetInt32(1, 65536);
            byte[] query = BuildQuery(host, id);
            using var client = new UdpClient(AddressFamily.InterNetwork);
            await client.SendAsync(query, new IPEndPoint(server, port), attemptCts.Token);
            var received = await client.ReceiveAsync(attemptCts.Token);
            bool valid = IsValidResponse(received.Buffer, id);
            return new DnsAttemptOutcome(valid, valid ? "" : "invalid-response", sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            return new DnsAttemptOutcome(false, "timeout", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return new DnsAttemptOutcome(false, ProbeDiagnostics.Describe(ex), sw.ElapsedMilliseconds);
        }
    }
}
