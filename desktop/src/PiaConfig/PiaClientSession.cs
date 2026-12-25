using System.IO;
using System.Text.Json;

namespace PiaConfig;

/// <summary>
/// Reads the signed-in PIA desktop client session (account.json, readable by Administrators) so the
/// user can sign in without a network request when the token endpoint is unreachable.
/// </summary>
public static class PiaClientSession
{
    public const string DefaultAccountJsonPath = @"C:\Program Files\Private Internet Access\data\account.json";

    public sealed record SessionInfo(string Username, string Token);

    public static SessionInfo? ParseAccountJson(string json, out string error)
    {
        error = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "account.json is not a JSON object";
                return null;
            }
            if (root.TryGetProperty("loggedIn", out var loggedIn) && loggedIn.ValueKind == JsonValueKind.False)
            {
                error = "the PIA client is not logged in";
                return null;
            }
            var username = GetString(root, "username");
            var token = GetString(root, "token");
            if (username.Length == 0 || token.Length == 0)
            {
                error = "account.json has no username or token";
                return null;
            }
            return new SessionInfo(username, token);
        }
        catch (JsonException)
        {
            error = "account.json is not valid JSON";
            return null;
        }
    }

    public static SessionInfo? TryRead(string? accountJsonPath, out string error)
    {
        error = "";
        try
        {
            var path = string.IsNullOrWhiteSpace(accountJsonPath) ? DefaultAccountJsonPath : accountJsonPath;
            if (!File.Exists(path))
            {
                error = "PIA client account.json was not found at " + path;
                return null;
            }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return ParseAccountJson(reader.ReadToEnd(), out error);
        }
        catch (Exception ex)
        {
            error = "could not read account.json (" + ex.GetType().Name + ")";
            return null;
        }
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : "";
    }
}
