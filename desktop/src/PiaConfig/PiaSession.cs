using System.IO;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

/// <summary>DPAPI-encrypted cache of the PIA token (never stored or logged in plaintext).</summary>
public static class TokenStore
{
    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "token.dat");
    public static readonly TimeSpan MaxTokenAge = TimeSpan.FromHours(20);

    private sealed class StoredToken
    {
        public string? username { get; set; }
        public string? token { get; set; }
        public DateTimeOffset obtainedAtUtc { get; set; }
    }

    public static void Save(string username, string token, string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (path is null)
            {
                AppPaths.EnsureDataDir();
            }
            else
            {
                var dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            var stored = new StoredToken { username = username, token = token, obtainedAtUtc = DateTimeOffset.UtcNow };
            var json = JsonSerializer.Serialize(stored);
            var blob = Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(json)));
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, blob, new UTF8Encoding(false));
            File.Move(tmp, p, true);
            if (path is null) AppPaths.RestrictAcl(p, directory: false);
        }
        catch
        {
            // token cache is best effort
        }
    }

    private static bool TryReadStored(string? path, out StoredToken? stored)
    {
        stored = null;
        try
        {
            var p = path ?? DefaultPath;
            if (!File.Exists(p)) return false;
            var blob = Convert.FromBase64String(File.ReadAllText(p).Trim());
            var json = Encoding.UTF8.GetString(Dpapi.Unprotect(blob));
            stored = JsonSerializer.Deserialize<StoredToken>(json);
            return stored is not null;
        }
        catch
        {
            return false;
        }
    }

    public static string? TryLoad(string username, TimeSpan maxAge, string? path = null)
    {
        try
        {
            if (!TryReadStored(path, out var stored) || stored?.token is null || stored.username is null) return null;
            if (!string.Equals(stored.username, username, StringComparison.OrdinalIgnoreCase)) return null;
            var age = DateTimeOffset.UtcNow - stored.obtainedAtUtc;
            if (age < TimeSpan.FromMinutes(-5) || age > maxAge) return null;
            return stored.token;
        }
        catch
        {
            return null;
        }
    }

    public static DateTimeOffset? TryGetObtainedAtUtc(string? username, string? path = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(username)) return null;
            if (!TryReadStored(path, out var stored) || stored?.username is null) return null;
            if (!string.Equals(stored.username.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase)) return null;
            return stored.obtainedAtUtc;
        }
        catch
        {
            return null;
        }
    }

    public static void Delete(string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath;
            if (File.Exists(p)) File.Delete(p);
        }
        catch
        {
        }
    }
}

public static class PiaSession
{
    /// <summary>Returns a cached token when possible (to avoid PIA's token endpoint rate limit) or fetches a new one.</summary>
    public static async Task<string> GetTokenAsync(
        string username, string password, bool forceRefresh = false, CancellationToken ct = default, string? tokenPath = null)
    {
        if (!forceRefresh)
        {
            var cached = TokenStore.TryLoad(username, TokenStore.MaxTokenAge, tokenPath);
            if (!string.IsNullOrEmpty(cached)) return cached!;
        }
        if (string.IsNullOrEmpty(password))
        {
            throw new PiaStepException("PC-1002", "stored session has no password and no valid cached token; sign in again or use the PIA client session import");
        }
        var token = await PiaApi.GetTokenAsync(username, password, ct);
        TokenStore.Save(username, token, tokenPath);
        return token;
    }
}
