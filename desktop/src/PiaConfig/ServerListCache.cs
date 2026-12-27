using System.IO;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

/// <summary>Stores the last good server list plus its fetch timestamp (non-secret, restricted data dir).</summary>
public static class ServerListCache
{
    private sealed class Meta
    {
        public DateTimeOffset fetchedAtUtc { get; set; }
    }

    /// <summary>Cached server lists are used immediately only while fresh; older copies require a network fetch.</summary>
    public static readonly TimeSpan FreshLifetime = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions MetaReadOpts = new() { PropertyNameCaseInsensitive = true };

    public static bool IsFresh(DateTimeOffset? fetchedAtUtc, DateTimeOffset nowUtc)
    {
        if (!fetchedAtUtc.HasValue) return false;
        var age = nowUtc - fetchedAtUtc.Value;
        return age >= TimeSpan.FromMinutes(-5) && age <= FreshLifetime;
    }

    public static string MetaPathFor(string cachePath) => cachePath + ".meta.json";

    public static void Write(string rawText, DateTimeOffset fetchedAtUtc, string? cachePath = null)
    {
        try
        {
            var path = cachePath ?? AppPaths.ServerlistCache;
            if (cachePath is null)
            {
                AppPaths.EnsureDataDir();
            }
            else
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            WriteAtomic(path, rawText);
            WriteAtomic(MetaPathFor(path), JsonSerializer.Serialize(new Meta { fetchedAtUtc = fetchedAtUtc }));
            ServerNaming.InvalidateCache();
        }
        catch
        {
            // cache writes are best effort
        }
    }

    public static (string Raw, DateTimeOffset? FetchedAtUtc)? TryRead(string? cachePath = null)
    {
        try
        {
            var path = cachePath ?? AppPaths.ServerlistCache;
            if (!File.Exists(path)) return null;
            var raw = File.ReadAllText(path);
            DateTimeOffset? fetched = null;
            var metaPath = MetaPathFor(path);
            if (File.Exists(metaPath))
            {
                try
                {
                    var meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(metaPath), MetaReadOpts);
                    if (meta is not null && meta.fetchedAtUtc != default) fetched = meta.fetchedAtUtc;
                }
                catch
                {
                }
            }
            if (fetched is null)
            {
                try { fetched = File.GetLastWriteTimeUtc(path); } catch { }
            }
            return (raw, fetched);
        }
        catch
        {
            return null;
        }
    }

    private static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
