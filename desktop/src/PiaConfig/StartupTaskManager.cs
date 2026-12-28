using System.IO;
using System.Security.Principal;
using System.Xml.Linq;

namespace PiaConfig;

/// <summary>
/// Manages the optional PiaConfigStartup scheduled task so the app starts when the user logs in.
/// A Scheduled Task is used instead of the Run key because the app runs elevated as Administrator.
/// </summary>
public static class StartupTaskManager
{
    public const string TaskName = "PiaConfigStartup";
    public const string TaskSddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)";
    public const string ExecutionTimeLimit = "PT0S";

    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;

    public static string CurrentUserAccount()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            string name = identity.Name ?? "";
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            return identity.User?.Value ?? "";
        }
        catch
        {
            return Environment.UserName ?? "";
        }
    }

    public static string BuildTaskXml(string exePath, string userId)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        string workingDir = "";
        try { workingDir = Path.GetDirectoryName(Path.GetFullPath(exePath)) ?? ""; } catch { }
        var doc = new XDocument(
            new XElement(ns + "Task", new XAttribute("version", "1.2"),
                new XElement(ns + "RegistrationInfo",
                    new XElement(ns + "Description", "PiaConfig start at user logon"),
                    new XElement(ns + "URI", "\\" + TaskName)),
                new XElement(ns + "Triggers",
                    new XElement(ns + "LogonTrigger",
                        new XElement(ns + "Enabled", "true"),
                        string.IsNullOrWhiteSpace(userId) ? null : new XElement(ns + "UserId", userId))),
                new XElement(ns + "Principals",
                    new XElement(ns + "Principal", new XAttribute("id", "Author"),
                        new XElement(ns + "UserId", userId ?? ""),
                        new XElement(ns + "LogonType", "InteractiveToken"),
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
                    new XElement(ns + "Hidden", "false"),
                    new XElement(ns + "RunOnlyIfIdle", "false"),
                    new XElement(ns + "WakeToRun", "false"),
                    new XElement(ns + "ExecutionTimeLimit", ExecutionTimeLimit),
                    new XElement(ns + "Priority", "7")),
                new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                    new XElement(ns + "Exec",
                        new XElement(ns + "Command", exePath),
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
        if (string.IsNullOrWhiteSpace(userId))
        {
            reason = "task principal has no UserId";
            return false;
        }
        string logonType = ChildValue(principal, "LogonType");
        if (!string.Equals(logonType, "InteractiveToken", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task logon type must be InteractiveToken (" + logonType + ")";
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
        if (arguments.Length > 0)
        {
            reason = "task arguments must be empty (" + arguments + ")";
            return false;
        }
        var logonTriggers = Descendants(root, "LogonTrigger").ToList();
        if (logonTriggers.Count != 1)
        {
            reason = "task must define exactly one LogonTrigger";
            return false;
        }
        string triggerEnabled = ChildValue(logonTriggers[0], "Enabled");
        if (triggerEnabled.Length > 0 && !string.Equals(triggerEnabled, "true", StringComparison.OrdinalIgnoreCase))
        {
            reason = "logon trigger must be enabled";
            return false;
        }
        if (!string.Equals(SettingValue(root, "MultipleInstancesPolicy"), "IgnoreNew", StringComparison.OrdinalIgnoreCase))
        {
            reason = "task MultipleInstancesPolicy must be IgnoreNew";
            return false;
        }
        if (!string.Equals(SettingValue(root, "ExecutionTimeLimit"), ExecutionTimeLimit, StringComparison.OrdinalIgnoreCase))
        {
            reason = "task ExecutionTimeLimit must be PT0S";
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

    public static bool SetEnabled(bool enabled, string? exePath, out string? error)
    {
        error = null;
        if (!enabled) return TryRemove(out error);
        string exe = string.IsNullOrWhiteSpace(exePath) ? AppPaths.ExePath : exePath!;
        string full;
        try
        {
            full = Path.GetFullPath(exe);
        }
        catch (Exception ex)
        {
            error = "invalid executable path: " + ex.GetType().Name;
            return false;
        }
        if (!File.Exists(full))
        {
            error = "executable not found: " + full;
            return false;
        }
        string userId = CurrentUserAccount();
        if (string.IsNullOrWhiteSpace(userId))
        {
            error = "current user account could not be resolved";
            return false;
        }
        string xml = BuildTaskXml(full, userId);
        if (!ValidateTaskXml(xml, full, out var reason))
        {
            error = reason;
            return false;
        }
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
                dynamic task = root.RegisterTask(TaskName, xml, TaskCreateOrUpdate, userId, null, TaskLogonInteractiveToken, TaskSddl);
                _ = task;
            }
            catch (Exception first)
            {
                try
                {
                    dynamic task = root.RegisterTask(TaskName, xml, TaskCreateOrUpdate, userId, "", TaskLogonInteractiveToken, TaskSddl);
                    _ = task;
                }
                catch (Exception ex)
                {
                    error = "RegisterTask failed: " + ex.GetType().Name + ": " + ex.Message +
                            " (null-password attempt: " + first.Message + ")";
                    AppLog.Error("PC-8316", "startup task registration failed: " + error);
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            error = "RegisterTask failed: " + ex.GetType().Name + ": " + ex.Message;
            AppLog.Error("PC-8316", "startup task registration failed: " + error);
            return false;
        }
        if (!VerifyInstalled(full, out var verifyError))
        {
            error = verifyError;
            TryDeleteTask(rootObj!, out _, out _);
            AppLog.Error("PC-8316", "startup task verification failed: " + error);
            return false;
        }
        AppLog.Info("PC-8317", "startup scheduled task installed");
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

    public static bool VerifyInstalled(string expectedExe, out string? error)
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
            error = "startup scheduled task is not installed";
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
            error = "could not read startup task: " + ex.Message;
            return false;
        }
        if (!ValidateTaskXml(xml, expectedExe, out var reason))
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

    private static bool PathsEqual(string? left, string? right)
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
        error ??= "startup scheduled task still exists after delete";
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
