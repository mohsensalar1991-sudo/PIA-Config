using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace PiaConfig;

/// <summary>
/// Direct UDP DNS probe sent to the tunnel's own DNS servers. It bypasses the Windows DNS client
/// cache (and hosts file), so an answer cached before the tunnel stopped working cannot be
/// mistaken for a working tunnel data path.
/// </summary>
public static class DnsProbe
{
    public const int DnsPort = 53;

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
        if (servers.Count == 0) return false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Math.Max(200, timeoutMs));
        var tasks = new List<Task<bool>>();
        foreach (var server in servers)
        {
            tasks.Add(QueryServerAsync(host, server, cts.Token));
        }
        while (tasks.Count > 0)
        {
            var done = await Task.WhenAny(tasks);
            tasks.Remove(done);
            if (await done)
            {
                try { cts.Cancel(); } catch { }
                return true;
            }
        }
        return false;
    }

    private static async Task<bool> QueryServerAsync(string host, IPAddress server, CancellationToken token)
    {
        try
        {
            ushort id = (ushort)RandomNumberGenerator.GetInt32(1, 65536);
            byte[] query = BuildQuery(host, id);
            using var client = new UdpClient(AddressFamily.InterNetwork);
            await client.SendAsync(query, new IPEndPoint(server, DnsPort), token);
            var received = await client.ReceiveAsync(token);
            return IsValidResponse(received.Buffer, id);
        }
        catch
        {
            return false;
        }
    }
}
