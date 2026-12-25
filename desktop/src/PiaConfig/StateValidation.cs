using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace PiaConfig;

public sealed class StateValidationResult
{
    public StateFileStatus Status { get; init; }
    public PiaState? State { get; init; }
    public string Reason { get; init; } = "";
}

/// <summary>
/// Semantic validation of state.json. Syntactically valid JSON is not enough: the deserialized
/// state must contain the fields written by every connect and must be internally consistent before
/// it can authorize baseline restoration or PIAConfig-owned cleanup.
/// </summary>
public static class StateValidation
{
    private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };

    public static StateValidationResult Validate(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Invalid(StateFileStatus.CorruptJson, "invalid JSON: " + Short(ex.Message));
        }
        catch (Exception ex)
        {
            return Invalid(StateFileStatus.CorruptJson, "invalid JSON: " + ex.GetType().Name);
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid(StateFileStatus.InvalidState, "root is not a JSON object");
            }
            if (!TryProp(root, "status", out var statusEl) || statusEl.ValueKind != JsonValueKind.String)
            {
                return Invalid(StateFileStatus.InvalidState, "missing or non-string required field 'status'");
            }
            string status = statusEl.GetString() ?? "";
            bool connecting = string.Equals(status, "connecting", StringComparison.OrdinalIgnoreCase);
            bool connected = string.Equals(status, "connected", StringComparison.OrdinalIgnoreCase);
            if (!connecting && !connected)
            {
                return Invalid(StateFileStatus.InvalidState, "unknown status '" + Short(status) + "'");
            }
            if (!RequireNonEmptyString(root, "region", out string reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIpv4(root, "serverIp", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireNonEmptyString(root, "serverCn", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIntRange(root, "serverPort", 1, 65535, out _, out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIpv4(root, "peerIp", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIpv4Array(root, "dnsServers", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIntRange(root, "tunnelIfIndex", 0, int.MaxValue, out int tunnelIfIndex, out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (connected && tunnelIfIndex <= 0)
            {
                return Invalid(StateFileStatus.InvalidState, "connected state requires tunnelIfIndex > 0");
            }
            if (!RequireIpv4(root, "endpointIp", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIntRange(root, "endpointIfIndex", 1, int.MaxValue, out _, out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireIpv4(root, "endpointNextHop", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireRouteSnapshot(root, "baselineRoutes", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!RequireDnsSnapshot(root, "baselineDns", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!OptionalIpv4(root, "baselinePublicIp", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!OptionalIpv4(root, "exitPublicIp", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!OptionalTimestamp(root, "startedAtUtc", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
            if (!OptionalTimestamp(root, "updatedAtUtc", out reason)) return Invalid(StateFileStatus.InvalidState, reason);
        }

        PiaState? state;
        try
        {
            state = JsonSerializer.Deserialize<PiaState>(json, ReadOpts);
        }
        catch (Exception ex)
        {
            return Invalid(StateFileStatus.InvalidState, "state could not be deserialized: " + ex.GetType().Name);
        }
        if (state is null)
        {
            return Invalid(StateFileStatus.InvalidState, "state is null");
        }
        return new StateValidationResult { Status = StateFileStatus.Valid, State = state };
    }

    private static StateValidationResult Invalid(StateFileStatus status, string reason)
    {
        return new StateValidationResult { Status = status, Reason = reason };
    }

    private static bool TryProp(JsonElement obj, string name, out JsonElement value)
    {
        bool found = false;
        value = default;
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                found = true;
            }
        }
        return found;
    }

    private static bool RequireNonEmptyString(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.String)
        {
            reason = "missing or non-string required field '" + name + "'";
            return false;
        }
        string value = el.GetString() ?? "";
        if (string.IsNullOrWhiteSpace(value))
        {
            reason = "required field '" + name + "' is empty";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool RequireIpv4(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.String)
        {
            reason = "missing or non-string required field '" + name + "'";
            return false;
        }
        if (!IsIpv4(el.GetString()))
        {
            reason = "field '" + name + "' is not a valid IPv4 address";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool RequireIntRange(JsonElement root, string name, int min, int max, out int value, out string reason)
    {
        value = 0;
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out value))
        {
            reason = "missing or non-integer required field '" + name + "'";
            return false;
        }
        if (value < min || value > max)
        {
            reason = "field '" + name + "' is out of range (" + value.ToString(CultureInfo.InvariantCulture) + ")";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool RequireIpv4Array(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            reason = "missing or non-array required field '" + name + "'";
            return false;
        }
        if (el.GetArrayLength() == 0)
        {
            reason = "required array '" + name + "' is empty";
            return false;
        }
        int i = 0;
        foreach (var item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !IsIpv4(item.GetString()))
            {
                reason = "field '" + name + "' entry " + i.ToString(CultureInfo.InvariantCulture) + " is not a valid IPv4 address";
                return false;
            }
            i++;
        }
        reason = "";
        return true;
    }

    private static bool RequireRouteSnapshot(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            reason = "missing or non-array required baseline snapshot '" + name + "'";
            return false;
        }
        if (el.GetArrayLength() == 0)
        {
            reason = "required baseline snapshot '" + name + "' is empty";
            return false;
        }
        int i = 0;
        foreach (var item in el.EnumerateArray())
        {
            string why = "";
            if (item.ValueKind != JsonValueKind.String || !IsValidRouteEntry(item.GetString(), out why))
            {
                reason = "baselineRoutes entry " + i.ToString(CultureInfo.InvariantCulture) + " is malformed" +
                         (item.ValueKind == JsonValueKind.String && why.Length > 0 ? " (" + why + ")" : "");
                return false;
            }
            i++;
        }
        reason = "";
        return true;
    }

    private static bool RequireDnsSnapshot(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            reason = "missing or non-array required baseline snapshot '" + name + "'";
            return false;
        }
        if (el.GetArrayLength() == 0)
        {
            reason = "required baseline snapshot '" + name + "' is empty";
            return false;
        }
        int i = 0;
        foreach (var item in el.EnumerateArray())
        {
            string why = "";
            if (item.ValueKind != JsonValueKind.String || !IsValidDnsEntry(item.GetString(), out why))
            {
                reason = "baselineDns entry " + i.ToString(CultureInfo.InvariantCulture) + " is malformed" +
                         (item.ValueKind == JsonValueKind.String && why.Length > 0 ? " (" + why + ")" : "");
                return false;
            }
            i++;
        }
        reason = "";
        return true;
    }

    private static bool OptionalIpv4(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el))
        {
            reason = "";
            return true;
        }
        if (el.ValueKind != JsonValueKind.String)
        {
            reason = "optional field '" + name + "' is not a string";
            return false;
        }
        string value = el.GetString() ?? "";
        if (value.Length > 0 && !IsIpv4(value))
        {
            reason = "optional field '" + name + "' is not a valid IPv4 address";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool OptionalTimestamp(JsonElement root, string name, out string reason)
    {
        if (!TryProp(root, name, out var el))
        {
            reason = "";
            return true;
        }
        if (el.ValueKind != JsonValueKind.String ||
            !DateTimeOffset.TryParse(el.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
        {
            reason = "optional field '" + name + "' is not a valid timestamp";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool IsValidRouteEntry(string? entry, out string why)
    {
        why = "";
        if (string.IsNullOrWhiteSpace(entry))
        {
            why = "empty entry";
            return false;
        }
        var parts = entry.Split('|');
        if (parts.Length != 4)
        {
            why = "expected 4 pipe-separated parts";
            return false;
        }
        string prefix = parts[0].Trim();
        int slash = prefix.IndexOf('/');
        if (slash <= 0 || slash == prefix.Length - 1)
        {
            why = "destination prefix is not CIDR";
            return false;
        }
        string addressPart = prefix.Substring(0, slash);
        string lengthPart = prefix.Substring(slash + 1);
        if (!IPAddress.TryParse(addressPart, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            why = "invalid destination IPv4 address";
            return false;
        }
        if (!int.TryParse(lengthPart, NumberStyles.None, CultureInfo.InvariantCulture, out int prefixLength) ||
            prefixLength < 0 || prefixLength > 32)
        {
            why = "invalid prefix length";
            return false;
        }
        if (!IsIpv4(parts[1].Trim()))
        {
            why = "invalid next hop";
            return false;
        }
        if (!int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int ifIndex) || ifIndex <= 0)
        {
            why = "invalid interface index";
            return false;
        }
        if (!int.TryParse(parts[3].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int metric) || metric < 0)
        {
            why = "invalid route metric";
            return false;
        }
        return true;
    }

    private static bool IsValidDnsEntry(string? entry, out string why)
    {
        why = "";
        if (string.IsNullOrWhiteSpace(entry))
        {
            why = "empty entry";
            return false;
        }
        int sep = entry.IndexOf('|');
        if (sep <= 0)
        {
            why = "expected InterfaceIndex|Servers";
            return false;
        }
        if (entry.IndexOf('|', sep + 1) >= 0)
        {
            why = "unexpected extra '|'";
            return false;
        }
        string ifPart = entry.Substring(0, sep).Trim();
        if (!int.TryParse(ifPart, NumberStyles.None, CultureInfo.InvariantCulture, out int ifIndex) || ifIndex <= 0)
        {
            why = "invalid interface index";
            return false;
        }
        string servers = entry.Substring(sep + 1);
        if (servers.Length == 0) return true;
        foreach (var part in servers.Split(','))
        {
            if (!IsIpv4(part.Trim()))
            {
                why = "invalid DNS server address";
                return false;
            }
        }
        return true;
    }

    private static bool IsIpv4(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!IPAddress.TryParse(value.Trim(), out var ip)) return false;
        return ip.AddressFamily == AddressFamily.InterNetwork;
    }

    private static string Short(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length > 160 ? text.Substring(0, 160) : text;
    }
}
