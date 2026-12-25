using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace PiaConfig;

/// <summary>
/// Manages the single Windows Scheduled Task PIAConfigTunnelWatchdog using the Task Scheduler COM API
/// with an explicit restrictive security descriptor. No credentials are stored in the task.
/// </summary>
public static class WatchdogTaskManager
{
    public const string TaskName = "PIAConfigTunnelWatchdog";
    public const string TaskSddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)";
    public const string TaskArguments = "watchdog";
    public const string Interval = "PT1M";
    public const string ExecutionTimeLimit = "PT2M";

    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonServiceAccount = 5;
    private const string SystemSid = "S-1-5-18";

    public static string ExpectedInstalledExe()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PiaConfig", "PiaConfig.exe");
    }

    public static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool ValidateExecutablePathCore(string? exePath, string expectedExe, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(exePath))
        {
            reason = "executable path is empty";
            return false;
        }
        if (string.IsNullOrWhiteSpace(expectedExe))
        {
            reason = "expected installed path is empty";
            return false;
        }
        string full;
        string expected;
        try
        {
            full = Path.GetFullPath(exePath);
            expected = Path.GetFullPath(expectedExe);
        }
        catch (Exception ex)
        {
            reason = "invalid executable path: " + ex.GetType().Name;
            return false;
        }
        if (!string.Equals(full, expected, StringComparison.OrdinalIgnoreCase))
        {
            reason = "executable is not at the installed path (" + expected + ")";
            return false;
        }
        return true;
    }

    public static bool ValidateInstalledExecutable(string? exePath, out string reason)
    {
        if (!ValidateExecutablePathCore(exePath, ExpectedInstalledExe(), out reason)) return false;
        var full = Path.GetFullPath(exePath!);
        if (!File.Exists(full))
        {
            reason = "installed executable not found: " + full;
            return false;
        }
        if (HasReparsePoint(full))
        {
            reason = "installed executable is a reparse point";
            return false;
        }
        var dir = Path.GetDirectoryName(full) ?? "";
        if (dir.Length == 0 || !Directory.Exists(dir))
        {
            reason = "installed directory is missing";
            return false;
        }
        if (HasReparsePoint(dir))
        {
            reason = "installed directory is a reparse point";
            return false;
        }
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(programFiles) && HasReparsePoint(programFiles))
        {
            reason = "Program Files directory is a reparse point";
            return false;
        }
        reason = "";
        return true;
    }

    private static bool HasReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return true;
        }
    }

    public static string BuildTaskXml(string exePath)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var workingDir = "";
        try { workingDir = Path.GetDirectoryName(Path.GetFullPath(exePath)) ?? ""; } catch { }
        var doc = new XDocument(
            new XElement(ns + "Task", new XAttribute("version", "1.2"),
                new XElement(ns + "RegistrationInfo",
                    new XElement(ns + "Description", "PiaConfig tunnel watchdog (cleanup only)"),
                    new XElement(ns + "URI", "\\" + TaskName)),
                new XElement(ns + "Triggers",
                    new XElement(ns + "TimeTrigger",
                        new XElement(ns + "Repetition",
                            new XElement(ns + "Interval", Interval),
                            new XElement(ns + "StopAtDurationEnd", "false")),
                        new XElement(ns + "StartBoundary", "2020-01-01T00:00:00Z"),
                        new XElement(ns + "Enabled", "true"))),
                new XElement(ns + "Principals",
                    new XElement(ns + "Principal", new XAttribute("id", "Author"),
                        new XElement(ns + "UserId", SystemSid),
                        new XElement(ns + "RunLevel", "HighestAvailable"))),
                new XElement(ns + "Settings",
                    new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                    new XElement(ns + "StopIfGoingOnBatteries", "false"),
                    new XElement(ns + "AllowHardTerminate", "true"),
                    new XElement(ns + "StartWhenAvailable", "true"),
                    new XElement(ns + "RunOnlyIfNetworkAvailable", "false"),
                    new XElement(ns + "IdleSettings",
                        new XElement(ns + "StopOnIdleEnd", "false"),
                        new XElement(ns + "RestartOnIdle", "false")),
                    new XElement(ns + "AllowStartOnDemand", "true"),
                    new XElement(ns + "Enabled", "true"),
                    new XElement(ns + "Hidden", "true"),
                    new XElement(ns + "RunOnlyIfIdle", "false"),
                    new XElement(ns + "WakeToRun", "false"),
                    new XElement(ns + "ExecutionTimeLimit", ExecutionTimeLimit),
                    new XElement(ns + "Priority", "7")),
                new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                    new XElement(ns + "Exec",
                        new XElement(ns + "Command", exePath),
                        new XElement(ns + "Arguments", TaskArguments),
                        new XElement(ns + "WorkingDirectory", workingDir)))));
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" + doc.Root!.ToString(SaveOptions.DisableFormatting);
    }

    public static bool ValidateTaskXml(string xml, string expectedExe, out string reason)
    {
        reason = "";
        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml);
        }
        catch (Exception ex)
        {
            reason = "task XML could not be parsed: " + ex.GetType().Name;
            return false;
        }
        var root = doc.Root;
        if (root is null || !string.Equals(root.Name.LocalName, "Task", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task XML root is not Task";
            return false;
        }
        var principal = Descendants(root, "Principal").FirstOrDefault();
        if (principal is null)
        {
            reason = "task XML has no Principal";
            return false;
        }
        string userId = ChildValue(principal, "UserId");
        if (!string.Equals(userId, SystemSid, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(userId, "SYSTEM", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(userId, "NT AUTHORITY\\SYSTEM", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task principal is not SYSTEM (" + userId + ")";
            return false;
        }
        string logonType = ChildValue(principal, "LogonType");
        if (logonType.Length > 0 &&
            !string.Equals(logonType, "ServiceAccount", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(logonType, "Password", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(logonType, "S4U", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(logonType, "InteractiveToken", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(logonType, "InteractiveTokenOrPassword", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task logon type is not recognized (" + logonType + ")";
            return false;
        }
        string runLevel = ChildValue(principal, "RunLevel");
        if (!string.Equals(runLevel, "HighestAvailable", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task run level is not HighestAvailable (" + runLevel + ")";
            return false;
        }
        var actions = Descendants(root, "Exec").ToList();
        if (actions.Count != 1)
        {
            reason = "task must define exactly one Exec action";
            return false;
        }
        string command = ChildValue(actions[0], "Command").Trim().Trim('"');
        if (!PathsEqual(command, expectedExe))
        {
            reason = "task command does not match the installed executable (" + command + ")";
            return false;
        }
        string arguments = ChildValue(actions[0], "Arguments").Trim();
        if (!string.Equals(arguments, TaskArguments, StringComparison.Ordinal))
        {
            reason = "task arguments must be exactly 'watchdog' (" + arguments + ")";
            return false;
        }
        var timeTriggers = Descendants(root, "TimeTrigger").ToList();
        if (timeTriggers.Count != 1)
        {
            reason = "task must define exactly one TimeTrigger";
            return false;
        }
        var repetition = timeTriggers[0].Elements().FirstOrDefault(e => e.Name.LocalName == "Repetition");
        string interval = repetition is null ? "" : ChildValue(repetition, "Interval");
        if (!string.Equals(interval, Interval, StringComparison.OrdinalIgnoreCase))
        {
            reason = "task repetition interval must be PT1M (" + interval + ")";
            return false;
        }
        string startBoundary = ChildValue(timeTriggers[0], "StartBoundary");
        if (startBoundary.Length == 0)
        {
            reason = "task trigger has no StartBoundary";
            return false;
        }
        if (!string.Equals(SettingValue(root, "MultipleInstancesPolicy"), "IgnoreNew", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task MultipleInstancesPolicy must be IgnoreNew";
            return false;
        }
        string limit = SettingValue(root, "ExecutionTimeLimit");
        if (!string.Equals(limit, ExecutionTimeLimit, StringComparison.OrdinalIgnoreCase))
        {
            reason = "task ExecutionTimeLimit must be PT2M (" + limit + ")";
            return false;
        }
        if (!string.Equals(SettingValue(root, "Hidden"), "true", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task must be hidden";
            return false;
        }
        string enabled = SettingValue(root, "Enabled");
        if (enabled.Length > 0 && !string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task must be enabled";
            return false;
        }
        return true;
    }

    private static IEnumerable<XElement> Descendants(XElement root, string localName)
    {
        return root.Descendants().Where(e => string.Equals(e.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase));
    }

    private static string ChildValue(XElement parent, string localName)
    {
        var el = parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase));
        return el?.Value ?? "";
    }

    private static string SettingValue(XElement root, string localName)
    {
        var settings = root.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Settings", StringComparison.OrdinalIgnoreCase));
        return settings is null ? "" : ChildValue(settings, localName);
    }

    public static bool EnsureInstalled(out string? error)
    {
        error = null;
        var exe = AppPaths.ExePath;
        if (!ValidateInstalledExecutable(exe, out var pathReason))
        {
            error = pathReason;
            return false;
        }
        var xml = BuildTaskXml(exe);
        if (!TryGetRoot(out var rootObj, out var connectError))
        {
            error = connectError;
            return false;
        }
        dynamic root = rootObj!;
        try
        {
            try
            {
                dynamic task = root.RegisterTask(TaskName, xml, TaskCreateOrUpdate, "SYSTEM", null, TaskLogonServiceAccount, TaskSddl);
                _ = task;
            }
            catch (Exception first)
            {
                try
                {
                    dynamic task = root.RegisterTask(TaskName, xml, TaskCreateOrUpdate, "SYSTEM", "", TaskLogonServiceAccount, TaskSddl);
                    _ = task;
                }
                catch (Exception ex)
                {
                    error = "RegisterTask failed: " + ex.GetType().Name + ": " + ex.Message + " (null-password attempt: " + first.Message + ")";
                    AppLog.Error("PC-8204", "watchdog task registration failed: " + error);
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            error = "RegisterTask failed: " + ex.GetType().Name + ": " + ex.Message;
            AppLog.Error("PC-8204", "watchdog task registration failed: " + error);
            return false;
        }
        if (!VerifyInstalled(out var verifyError))
        {
            error = verifyError;
            TryDeleteTask(rootObj!, out _, out var deleteError);
            if (deleteError is not null)
            {
                error += "; cleanup delete: " + deleteError;
            }
            AppLog.Error("PC-8204", "watchdog task verification failed: " + error);
            return false;
        }
        AppLog.Info("PC-8205", "watchdog scheduled task installed and verified as SYSTEM/HighestAvailable");
        return true;
    }

    public static bool IsInstalled(out bool installed, out string? error)
    {
        installed = false;
        error = null;
        if (!TryGetRoot(out var rootObj, out var connectError))
        {
            error = connectError;
            return false;
        }
        return TryGetTaskExists(rootObj!, out installed, out error);
    }

    public static bool VerifyInstalled(out string? error)
    {
        error = null;
        if (!TryGetRoot(out var rootObj, out var connectError))
        {
            error = connectError;
            return false;
        }
        dynamic root = rootObj!;
        if (!TryGetTaskExists(rootObj!, out bool exists, out var existsError))
        {
            error = existsError;
            return false;
        }
        if (!exists)
        {
            error = "watchdog scheduled task is not installed";
            return false;
        }
        string xml;
        try
        {
            dynamic task = root.GetTask(TaskName);
            xml = (string)task.Xml;
        }
        catch (Exception ex)
        {
            error = "could not read watchdog task: " + ex.Message;
            return false;
        }
        if (!ValidateTaskXml(xml, ExpectedInstalledExe(), out var reason))
        {
            error = reason;
            return false;
        }
        return true;
    }

    public static bool TryRemove(out string? error)
    {
        error = null;
        if (!TryGetRoot(out var rootObj, out var connectError))
        {
            error = connectError;
            return false;
        }
        return TryDeleteTask(rootObj!, out _, out error);
    }

    private static bool TryDeleteTask(object rootObj, out bool existed, out string? error)
    {
        existed = false;
        error = null;
        dynamic root = rootObj;
        if (!TryGetTaskExists(rootObj, out bool exists, out var existsError))
        {
            error = existsError;
            return false;
        }
        existed = exists;
        if (!exists) return true;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                root.DeleteTask(TaskName, 0);
            }
            catch (Exception ex)
            {
                error = "DeleteTask failed: " + ex.Message;
            }
            if (!TryGetTaskExists(rootObj, out bool stillThere, out var checkError))
            {
                error = checkError;
                return false;
            }
            if (!stillThere)
            {
                error = null;
                return true;
            }
            Thread.Sleep(250);
        }
        error ??= "watchdog scheduled task still exists after delete";
        return false;
    }

    private static bool TryGetTaskExists(object rootObj, out bool exists, out string? error)
    {
        exists = false;
        error = null;
        dynamic root = rootObj;
        try
        {
            dynamic task = root.GetTask(TaskName);
            _ = task;
            exists = true;
            return true;
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x80070002) ||
                                      ex.HResult == unchecked((int)0x80070490) ||
                                      ex is FileNotFoundException ||
                                      ex is DirectoryNotFoundException ||
                                      ex.Message.Contains("cannot find", StringComparison.OrdinalIgnoreCase) ||
                                      ex.Message.Contains("not exist", StringComparison.OrdinalIgnoreCase))
        {
            exists = false;
            return true;
        }
        catch (Exception ex)
        {
            error = "GetTask failed: " + ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    private static bool TryGetRoot(out object? root, out string? error)
    {
        root = null;
        error = null;
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null)
            {
                error = "Task Scheduler COM type Schedule.Service is not available";
                return false;
            }
            object? serviceObj = Activator.CreateInstance(type);
            if (serviceObj is null)
            {
                error = "Task Scheduler COM object could not be created";
                return false;
            }
            dynamic service = serviceObj;
            service.Connect();
            dynamic folder = service.GetFolder("\\");
            root = (object)folder;
            return true;
        }
        catch (Exception ex)
        {
            error = "Task Scheduler COM connection failed: " + ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }
}
