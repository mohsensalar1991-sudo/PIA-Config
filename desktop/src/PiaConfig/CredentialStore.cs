using System.IO;

using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed record Credentials(string Username, string Password);

public static class CredentialStore
{
    private sealed class Stored
    {
        public string? username { get; set; }
        public string? password_dpapi { get; set; }
    }

    public static void Save(string username, string password)
    {
        AppPaths.EnsureDataDir();
        var stored = new Stored
        {
            username = username,
            password_dpapi = Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(password))),
        };
        var tmp = AppPaths.CredentialsFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(stored), new UTF8Encoding(false));
        File.Move(tmp, AppPaths.CredentialsFile, true);
        AppPaths.RestrictAcl(AppPaths.CredentialsFile, directory: false);
    }

    public static string? LoadUsername()
    {
        try
        {
            if (!File.Exists(AppPaths.CredentialsFile)) return null;
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(AppPaths.CredentialsFile));
            return string.IsNullOrWhiteSpace(stored?.username) ? null : stored!.username;
        }
        catch
        {
            return null;
        }
    }

    public static Credentials? Load()
    {
        try
        {
            if (!File.Exists(AppPaths.CredentialsFile)) return null;
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(AppPaths.CredentialsFile));
            if (stored?.username is null || stored.password_dpapi is null) return null;
            var bytes = Dpapi.Unprotect(Convert.FromBase64String(stored.password_dpapi));
            return new Credentials(stored.username, Encoding.UTF8.GetString(bytes));
        }
        catch (Exception ex)
        {
            AppLog.Warn("PC-1003", "stored credentials could not be loaded: " + ex.GetType().Name);
            return null;
        }
    }
}
