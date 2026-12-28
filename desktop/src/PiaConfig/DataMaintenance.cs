using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace PiaConfig;

public sealed record BackupParseResult(bool Ok, UiSettings? Settings, string Error);

public sealed record DataResetResult(bool Ok, IReadOnlyList<string> DeletedFiles, string Error);

public sealed class DataFilePaths
{
    public string DataDir { get; init; } = "";
    public string Settings { get; init; } = "";
    public string Health { get; init; } = "";
    public string Cache { get; init; } = "";
    public string Usage { get; init; } = "";
    public string Credentials { get; init; } = "";
    public string Token { get; init; } = "";
    public string LogFile { get; init; } = "";

    public static DataFilePaths Default => new()
    {
        DataDir = AppPaths.DataDir,
        Settings = SettingsStore.DefaultPath,
        Health = ServerHealthStore.DefaultPath,
        Cache = AppPaths.ServerlistCache,
        Usage = AppPaths.UsageFile,
        Credentials = AppPaths.CredentialsFile,
        Token = TokenStore.DefaultPath,
        LogFile = AppPaths.LogFile,
    };

    public static DataFilePaths ForDataDir(string dataDir)
    {
        return new DataFilePaths
        {
            DataDir = dataDir,
            Settings = Path.Combine(dataDir, "settings.json"),
            Health = Path.Combine(dataDir, "server-health.json"),
            Cache = Path.Combine(dataDir, "serverlist-v7.json"),
            Usage = Path.Combine(dataDir, "usage.json"),
            Credentials = Path.Combine(dataDir, "credentials.dat"),
            Token = Path.Combine(dataDir, "token.dat"),
            LogFile = Path.Combine(dataDir, "logs", "pia-config.log"),
        };
    }
}

/// <summary>
/// Settings backup (JSON), restore validation and data reset. Backups never contain the
/// DPAPI credentials or token; reset keeps credentials and token files untouched.
/// </summary>
public static class DataMaintenanceService
{
    public const string BackupKind = "PiaConfigBackup";
    public const int BackupVersion = 1;

    private sealed class BackupEnvelope
    {
        public string App { get; set; } = "PiaConfig";
        public string Kind { get; set; } = BackupKind;
        public int Version { get; set; } = BackupVersion;
        public DateTimeOffset ExportedAtUtc { get; set; }
        public UiSettings? Settings { get; set; }
    }

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static string BuildBackupFileName(DateTimeOffset nowLocal)
    {
        return "PiaConfig-backup-" + nowLocal.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json";
    }

    public static string BuildBackupJson(UiSettings? settings)
    {
        var copy = settings is null ? new UiSettings() : CloneSettings(settings);
        SettingsStore.Sanitize(copy);
        var envelope = new BackupEnvelope
        {
            App = "PiaConfig",
            Kind = BackupKind,
            Version = BackupVersion,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Settings = copy,
        };
        return JsonSerializer.Serialize(envelope, WriteOpts);
    }

    public static BackupParseResult TryParseBackup(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new BackupParseResult(false, null, "فایل پشتیبان خالی است.");
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new BackupParseResult(false, null, "فایل پشتیبان معتبر نیست.");
            }
            if (!doc.RootElement.TryGetProperty("kind", out var kindElement) ||
                kindElement.ValueKind != JsonValueKind.String ||
                !string.Equals(kindElement.GetString(), BackupKind, StringComparison.OrdinalIgnoreCase))
            {
                return new BackupParseResult(false, null, "فایل پشتیبان مربوط به PiaConfig نیست.");
            }
            if (doc.RootElement.TryGetProperty("version", out var versionElement) &&
                versionElement.ValueKind == JsonValueKind.Number &&
                versionElement.TryGetInt32(out int version) &&
                version > BackupVersion)
            {
                return new BackupParseResult(false, null, "نسخه فایل پشتیبان پشتیبانی نمی شود.");
            }
            if (!doc.RootElement.TryGetProperty("settings", out var settingsElement) ||
                settingsElement.ValueKind != JsonValueKind.Object)
            {
                return new BackupParseResult(false, null, "تنظیمات در فایل پشتیبان پیدا نشد.");
            }
            var parsed = settingsElement.Deserialize<UiSettings>(ReadOpts);
            if (parsed is null) return new BackupParseResult(false, null, "فایل پشتیبان معتبر نیست.");
            var settings = SettingsStore.Sanitize(parsed);
            return new BackupParseResult(true, settings, "");
        }
        catch (JsonException)
        {
            return new BackupParseResult(false, null, "فایل پشتیبان معتبر نیست.");
        }
        catch (Exception ex)
        {
            return new BackupParseResult(false, null, "خواندن فایل پشتیبان ناموفق بود: " + ex.GetType().Name);
        }
    }

    public static bool WriteBackupFile(UiSettings? settings, string path, out string error)
    {
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "مسیر فایل پشتیبان مشخص نیست.";
                return false;
            }
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, BuildBackupJson(settings), new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            error = "ذخیره فایل پشتیبان ناموفق بود: " + ex.GetType().Name;
            return false;
        }
    }

    public static bool TryReadBackupFile(string path, out BackupParseResult result)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                result = new BackupParseResult(false, null, "فایل پشتیبان پیدا نشد.");
                return false;
            }
            result = TryParseBackup(File.ReadAllText(path));
            return result.Ok;
        }
        catch (Exception ex)
        {
            result = new BackupParseResult(false, null, "خواندن فایل پشتیبان ناموفق بود: " + ex.GetType().Name);
            return false;
        }
    }

    public static DataResetResult ResetData(DataFilePaths paths)
    {
        if (paths is null) return new DataResetResult(false, Array.Empty<string>(), "مسیرهای داده مشخص نیستند.");
        var deleted = new List<string>();
        var errors = new List<string>();
        Delete(paths.Health, deleted, errors);
        Delete(paths.Cache, deleted, errors);
        Delete(ServerListCache.MetaPathFor(paths.Cache), deleted, errors);
        Delete(paths.Usage, deleted, errors);
        try
        {
            SettingsStore.Save(new UiSettings(), paths.Settings);
        }
        catch (Exception ex)
        {
            errors.Add("settings: " + ex.GetType().Name);
        }
        return new DataResetResult(errors.Count == 0, deleted, string.Join("; ", errors));
    }

    private static void Delete(string path, List<string> deleted, List<string> errors)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            File.Delete(path);
            deleted.Add(path);
        }
        catch (Exception ex)
        {
            errors.Add(Path.GetFileName(path) + ": " + ex.GetType().Name);
        }
    }

    private static UiSettings CloneSettings(UiSettings settings)
    {
        try
        {
            var json = JsonSerializer.Serialize(settings, WriteOpts);
            return JsonSerializer.Deserialize<UiSettings>(json, ReadOpts) ?? new UiSettings();
        }
        catch
        {
            return new UiSettings();
        }
    }
}

public sealed record DiagnosticReportResult(bool Ok, string Text, string Error);

public static class DiagnosticReportService
{
    public static string BuildFileName(DateTimeOffset nowLocal)
    {
        return "PiaConfig-diagnostics-" + nowLocal.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json";
    }

    public static async Task<DiagnosticReportResult> CaptureAsync(Func<Action<string>, Task<int>>? runner = null)
    {
        var lines = new List<string>();
        try
        {
            int code;
            if (runner is null)
            {
                var manager = new ConnectionManager(lines.Add, _ => { });
                code = await manager.DiagnoseAsync();
            }
            else
            {
                code = await runner(lines.Add);
            }
            string text = string.Join(Environment.NewLine, lines).Trim();
            if (code != 0)
            {
                return new DiagnosticReportResult(false, text, "تهیه گزارش تشخیصی ناموفق بود.");
            }
            if (text.Length == 0)
            {
                return new DiagnosticReportResult(false, text, "گزارش تشخیصی خالی بود.");
            }
            return new DiagnosticReportResult(true, text + Environment.NewLine, "");
        }
        catch (Exception ex)
        {
            return new DiagnosticReportResult(false, "", "تهیه گزارش تشخیصی ناموفق بود: " + ex.GetType().Name);
        }
    }

    public static bool Save(string? text, string path, out string error)
    {
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "مسیر فایل گزارش مشخص نیست.";
                return false;
            }
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text ?? "", new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            error = "ذخیره گزارش تشخیصی ناموفق بود: " + ex.GetType().Name;
            return false;
        }
    }
}
