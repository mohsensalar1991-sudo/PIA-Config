using System.IO;

using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed class PiaState
{
    public string Status { get; set; } = "connecting";
    public string Region { get; set; } = "";
    public string ServerIp { get; set; } = "";
    public string ServerCn { get; set; } = "";
    public int ServerPort { get; set; }
    public string PeerIp { get; set; } = "";
    public List<string> DnsServers { get; set; } = new();
    public int TunnelIfIndex { get; set; }
    public string EndpointIp { get; set; } = "";
    public int EndpointIfIndex { get; set; }
    public string EndpointNextHop { get; set; } = "";
    public string ExitPublicIp { get; set; } = "";
    public string BaselinePublicIp { get; set; } = "";
    public List<string> BaselineRoutes { get; set; } = new();
    public List<string> BaselineDns { get; set; } = new();
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public static class StateStore
{
    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static PiaState? Load()
    {
        try
        {
            if (!File.Exists(AppPaths.StateFile)) return null;
            return JsonSerializer.Deserialize<PiaState>(File.ReadAllText(AppPaths.StateFile), ReadOpts);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(PiaState state)
    {
        AppPaths.EnsureDataDir();
        state.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var tmp = AppPaths.StateFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, WriteOpts), new UTF8Encoding(false));
        File.Move(tmp, AppPaths.StateFile, true);
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(AppPaths.StateFile)) File.Delete(AppPaths.StateFile);
        }
        catch
        {
        }
    }
}
