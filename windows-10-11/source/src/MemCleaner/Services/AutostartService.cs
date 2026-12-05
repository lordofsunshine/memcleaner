using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using MemCleaner.Localization;

namespace MemCleaner.Services;

public sealed record AutostartResult(bool Success, string Message);

public sealed class AutostartService
{
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;
    private const int TaskEnumerateHidden = 1;
    private const string TaskOwnershipMarker = "MemCleaner.ManagedStartupTask|";
    private const int GenericWriteBits = 0x50000000;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public string TaskName { get; } = BuildTaskName();

    public async Task<AutostartResult> ApplyAsync(bool enabled, string? executablePath)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Apply(enabled, executablePath)).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static bool RemoveAllOwnedTasks()
    {
        object? service = null;
        object? folder = null;
        object? tasks = null;
        try
        {
            service = CreateTaskService();
            dynamic scheduler = service;
            scheduler.Connect();
            folder = scheduler.GetFolder("\\");
            dynamic taskFolder = folder;
            tasks = taskFolder.GetTasks(TaskEnumerateHidden);
            dynamic collection = tasks;
            var names = new List<string>();
            for (var index = 1; index <= (int)collection.Count; index++)
            {
                object task = collection.Item(index);
                try
                {
                    dynamic scheduledTask = task;
                    var name = (string)scheduledTask.Name;
                    if (name.StartsWith("memcleaner-", StringComparison.OrdinalIgnoreCase)
                        && IsOwnedTask(task))
                    {
                        names.Add(name);
                    }
                }
                finally
                {
                    ReleaseCom(task);
                }
            }

            foreach (var name in names)
            {
                taskFolder.DeleteTask(name, 0);
            }

            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            LogService.Error("Could not remove scheduled tasks during uninstall.", error);
            return false;
        }
        finally
        {
            ReleaseCom(tasks);
            ReleaseCom(folder);
            ReleaseCom(service);
        }
    }

    private AutostartResult Apply(bool enabled, string? executablePath)
    {
        object? service = null;
        object? folder = null;
        try
        {
            service = CreateTaskService();
            dynamic scheduler = service;
            scheduler.Connect();
            folder = scheduler.GetFolder("\\");
            dynamic taskFolder = folder;

            if (!enabled)
            {
                DeleteOwnedTask(taskFolder, TaskName);
                DeleteOwnedTask(taskFolder, BuildLegacyTaskName());
                LogService.Info("The scheduled startup task was removed.");
                return new AutostartResult(true, string.Empty);
            }

            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return new AutostartResult(false, Loc.T("autostartNoPath"));
            }

            string path;
            try
            {
                path = Path.GetFullPath(executablePath);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return new AutostartResult(false, Loc.T("autostartBadPath"));
            }

            if (!File.Exists(path) || !IsTrustedLocation(path))
            {
                LogService.Warn("Startup registration was rejected for an untrusted executable path.");
                return new AutostartResult(false, Loc.T("autostartRejected"));
            }

            using var identity = WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value;
            var userName = identity.Name;
            if (string.IsNullOrWhiteSpace(sid) || string.IsNullOrWhiteSpace(userName))
            {
                return new AutostartResult(false, Loc.T("autostartBadPath"));
            }

            object registeredTask = taskFolder.RegisterTask(
                TaskName,
                BuildTaskXml(path, userName),
                TaskCreateOrUpdate,
                userName,
                null,
                TaskLogonInteractiveToken,
                null);
            ReleaseCom(registeredTask);
            try
            {
                DeleteOwnedTask(taskFolder, BuildLegacyTaskName());
            }
            catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
            {
                LogService.Warn("The legacy startup task could not be removed: " + error.Message);
            }
            LogService.Info("The scheduled startup task was registered.");
            return new AutostartResult(true, string.Empty);
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            LogService.Error("Could not update the scheduled startup task.", error);
            return new AutostartResult(false, enabled ? Loc.T("autostartCreateFailed") : Loc.T("autostartDeleteFailed"));
        }
        finally
        {
            ReleaseCom(folder);
            ReleaseCom(service);
        }
    }

    private static void DeleteOwnedTask(dynamic folder, string name)
    {
        object? task;
        if (!TryGetTask(folder, name, out task))
        {
            return;
        }

        try
        {
            if (IsOwnedTask(task!))
            {
                folder.DeleteTask(name, 0);
            }
        }
        finally
        {
            ReleaseCom(task);
        }
    }

    private static bool IsOwnedTask(object task)
    {
        object? definition = null;
        object? registrationInfo = null;
        try
        {
            dynamic scheduledTask = task;
            definition = scheduledTask.Definition;
            dynamic taskDefinition = definition;
            registrationInfo = taskDefinition.RegistrationInfo;
            dynamic registration = registrationInfo;
            var uri = (string?)registration.URI;
            if (string.Equals(uri, TaskOwnershipMarker.TrimEnd('|'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return IsOwnedTaskDescription((string?)registration.Description);
        }
        finally
        {
            ReleaseCom(registrationInfo);
            ReleaseCom(definition);
        }
    }

    private static bool IsOwnedTaskDescription(string? description)
    {
        return description?.StartsWith(TaskOwnershipMarker, StringComparison.OrdinalIgnoreCase) == true
            || string.Equals(description, "memcleaner starts with Windows and watches memory in the background", StringComparison.Ordinal)
            || string.Equals(description, "memcleaner запускается вместе с Windows и следит за памятью в фоне", StringComparison.Ordinal);
    }

    private static bool TryGetTask(dynamic folder, string name, out object? task)
    {
        try
        {
            task = folder.GetTask(name);
            return true;
        }
        catch (Exception error) when (IsTaskNotFound(error))
        {
            task = null;
            return false;
        }
    }

    private static bool IsTaskNotFound(Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (IsTaskNotFound(current.HResult))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsTaskNotFound(int hresult)
        => hresult == unchecked((int)0x80070002)
           || hresult == unchecked((int)0x80070003)
           || hresult == unchecked((int)0x8004130F);

    private static object CreateTaskService()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service", true)
            ?? throw new COMException("Task Scheduler COM service is unavailable.");
        return Activator.CreateInstance(type)
            ?? throw new COMException("Task Scheduler COM service could not be created.");
    }

    private static void ReleaseCom(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            try
            {
                Marshal.FinalReleaseComObject(value);
            }
            catch (InvalidComObjectException)
            {
            }
        }
    }

    private static string BuildTaskName()
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        if (string.IsNullOrWhiteSpace(sid))
        {
            throw new InvalidOperationException("The current Windows user SID is unavailable.");
        }
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sid));
        return "memcleaner-" + Convert.ToHexString(bytes.AsSpan(0, 10)).ToLowerInvariant();
    }

    private static string BuildLegacyTaskName()
    {
        var builder = new StringBuilder();
        foreach (var character in Environment.UserName.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
        }
        return "memcleaner-" + builder;
    }

    private static string BuildTaskXml(string executablePath, string userName)
    {
        var user = SecurityElement.Escape(userName) ?? string.Empty;
        var command = SecurityElement.Escape(executablePath) ?? string.Empty;
        var directory = SecurityElement.Escape(Path.GetDirectoryName(executablePath)) ?? string.Empty;
        var uri = SecurityElement.Escape(TaskOwnershipMarker.TrimEnd('|')) ?? string.Empty;
        var description = SecurityElement.Escape(Loc.T("autostartTaskDescription")) ?? string.Empty;
        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><URI>{uri}</URI><Description>{description}</Description></RegistrationInfo>
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger></Triggers>
  <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>
  <Actions Context="Author"><Exec><Command>{command}</Command><Arguments>--tray</Arguments><WorkingDirectory>{directory}</WorkingDirectory></Exec></Actions>
</Task>
""";
    }

    private static bool IsTrustedLocation(string path)
    {
        if (!SafeFileStore.IsSafePath(path, false))
        {
            return false;
        }

        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory) || !IsDirectoryTrusted(directory, true))
        {
            return false;
        }

        directory = Path.GetDirectoryName(directory);
        while (!string.IsNullOrEmpty(directory))
        {
            if (!IsDirectoryTrusted(directory, false))
            {
                return false;
            }
            directory = Path.GetDirectoryName(directory);
        }

        return IsFileTrusted(path);
    }

    private static bool IsDirectoryTrusted(string path, bool allowCreation)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }
            return !HasWritableAccessForUntrustedPrincipal(info.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)), allowCreation);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static bool IsFileTrusted(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }
            return !HasWritableAccessForUntrustedPrincipal(info.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)), true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static bool HasWritableAccessForUntrustedPrincipal(AuthorizationRuleCollection rules, bool includeCreation)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var untrustedSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Value,
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null).Value,
            new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value,
            new SecurityIdentifier(WellKnownSidType.NTAuthoritySid, null).Value
        };

        if (identity.User is not null)
        {
            untrustedSids.Add(identity.User.Value);
        }

        if (identity.Groups is not null)
        {
            foreach (var group in identity.Groups)
            {
                if (group is SecurityIdentifier sid
                    && !sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                    && !sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
                {
                    untrustedSids.Add(sid.Value);
                }
            }
        }

        var writable = FileSystemRights.Delete
                       | FileSystemRights.DeleteSubdirectoriesAndFiles
                       | FileSystemRights.ChangePermissions
                       | FileSystemRights.TakeOwnership;

        if (includeCreation)
        {
            writable |= FileSystemRights.WriteData | FileSystemRights.AppendData;
        }

        foreach (FileSystemAccessRule rule in rules)
        {
            if (rule.AccessControlType != AccessControlType.Allow
                || rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                || ((int)rule.FileSystemRights & (int)writable) == 0
                   && ((int)rule.FileSystemRights & GenericWriteBits) == 0)
            {
                continue;
            }

            if (rule.IdentityReference is not SecurityIdentifier sid)
            {
                return true;
            }

            if (sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                || sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
            {
                continue;
            }

            if (untrustedSids.Contains(sid.Value))
            {
                return true;
            }
        }

        return false;
    }
}
