using System.Globalization;

namespace PiaConfig;

public sealed class BuiltConfig
{
    public string Text { get; init; } = "";
    public List<string> UnexpectedObfuscationKeys { get; init; } = new();
}

public static class ConfigBuilder
{
    private static readonly (string Key, string ConfKey)[] NumericMap =
    {
        ("jc", "Jc"), ("jmin", "Jmin"), ("jmax", "Jmax"),
        ("s1", "S1"), ("s2", "S2"), ("s3", "S3"), ("s4", "S4"),
    };

    private static readonly (string Key, string ConfKey)[] HeaderMap =
    {
        ("h1", "H1"), ("h2", "H2"), ("h3", "H3"), ("h4", "H4"),
    };

    private static readonly (string Key, string ConfKey)[] StringMap =
    {
        ("i1", "I1"), ("i2", "I2"), ("i3", "I3"), ("i4", "I4"), ("i5", "I5"),
        ("header_protection_key", "HeaderProtectionKey"),
        ("content_padding_addition", "ContentPaddingAddition"),
        ("rekey_after_time", "RekeyAfterTime"),
        ("rekey_timeout", "RekeyTimeout"),
        ("reject_after_time", "RejectAfterTime"),
        ("keepalive_timeout", "KeepaliveTimeout"),
        ("max_handshake_attempts", "MaxHandshakeAttempts"),
    };

    private static readonly (string Key, string ConfKey)[] BoolMap =
    {
        ("random_trailers", "RandomTrailers"), ("disable_cookies", "DisableCookies"),
    };

    public static BuiltConfig Build(AwgKeyResponse resp, string privateKeyBase64, string? overrideEndpoint = null)
    {
        var lines = new List<string>
        {
            "[Interface]",
            "PrivateKey = " + Clean(privateKeyBase64),
            "Address = " + Clean(resp.PeerIp) + "/32",
        };
        var dns = CleanDns(resp.DnsServers);
        lines.Add("DNS = " + string.Join(", ", dns));
        lines.Add("MTU = 1380");

        var unexpected = AppendObfuscation(lines, resp.Obfuscation);

        // Option B (Phase 0 finding): the app owns routes and DNS; the tunnel service must not add
        // its own default route or enable its kill-switch firewall rules.
        lines.Add("Table = off");
        lines.Add("");
        lines.Add("[Peer]");
        lines.Add("PublicKey = " + Clean(resp.ServerKey));
        var endpoint = Clean(overrideEndpoint ?? (Clean(resp.ServerIp) + ":" + resp.ServerPort.ToString(CultureInfo.InvariantCulture)));
        lines.Add("Endpoint = " + endpoint);
        lines.Add("AllowedIPs = 0.0.0.0/1, 128.0.0.0/1");
        lines.Add("PersistentKeepalive = 25");

        return new BuiltConfig
        {
            Text = string.Join("\r\n", lines) + "\r\n",
            UnexpectedObfuscationKeys = unexpected,
        };
    }

    /// <summary>Config for the userspace wireproxy-awg used by server health tests (no system routes).</summary>
    public static BuiltConfig BuildWireproxy(AwgKeyResponse resp, string privateKeyBase64, int socksPort)
    {
        var lines = new List<string>
        {
            "[Interface]",
            "PrivateKey = " + Clean(privateKeyBase64),
            "Address = " + Clean(resp.PeerIp) + "/32",
        };
        var dns = CleanDns(resp.DnsServers);
        lines.Add("DNS = " + string.Join(", ", dns));
        lines.Add("MTU = 1380");
        var unexpected = AppendObfuscation(lines, resp.Obfuscation);
        lines.Add("");
        lines.Add("[Peer]");
        lines.Add("PublicKey = " + Clean(resp.ServerKey));
        lines.Add("Endpoint = " + Clean(resp.ServerIp) + ":" + resp.ServerPort.ToString(CultureInfo.InvariantCulture));
        lines.Add("AllowedIPs = 0.0.0.0/0");
        lines.Add("PersistentKeepalive = 25");
        lines.Add("");
        lines.Add("[Socks5]");
        lines.Add("BindAddress = 127.0.0.1:" + socksPort.ToString(CultureInfo.InvariantCulture));
        return new BuiltConfig
        {
            Text = string.Join("\r\n", lines) + "\r\n",
            UnexpectedObfuscationKeys = unexpected,
        };
    }

    private static string Clean(string? value)
    {
        return (value ?? "").Replace("\r", "").Replace("\n", "").Trim();
    }

    private static List<string> CleanDns(List<string> servers)
    {
        var cleaned = servers.Select(Clean).Where(s => s.Length > 0).ToList();
        if (cleaned.Count == 0) cleaned.AddRange(new[] { "10.0.0.243", "10.0.0.242" });
        return cleaned;
    }

    private static List<string> AppendObfuscation(List<string> lines, Dictionary<string, string> obf)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, confKey) in NumericMap)
        {
            if (obf.TryGetValue(key, out var v)) { lines.Add(confKey + " = " + Clean(v)); used.Add(key); }
        }
        foreach (var (key, confKey) in HeaderMap)
        {
            if (obf.TryGetValue(key, out var v)) { lines.Add(confKey + " = " + Clean(v)); used.Add(key); }
        }
        foreach (var (key, confKey) in StringMap)
        {
            if (obf.TryGetValue(key, out var v)) { lines.Add(confKey + " = " + Clean(v)); used.Add(key); }
        }
        foreach (var (key, confKey) in BoolMap)
        {
            if (obf.TryGetValue(key, out var v)) { lines.Add(confKey + " = " + NormalizeBool(Clean(v))); used.Add(key); }
        }
        return obf.Keys.Where(k => !used.Contains(k)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string NormalizeBool(string v)
    {
        v = v.Trim().ToLowerInvariant();
        return (v == "1" || v == "true" || v == "on" || v == "yes") ? "on" : "off";
    }
}
