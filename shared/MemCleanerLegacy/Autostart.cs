using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace MemCleanerLegacy
{
    internal static class Autostart
    {
        private const string TaskPrefix = "memcleaner-";
        private const string TaskArguments = "--tray";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "memcleaner";
        private const string TaskOwnershipMarker = "MemCleaner.ManagedStartupTask|";
        private const int GenericWriteBits = 0x50000000;

        public static string TaskName
        {
            get
            {
                using (var identity = WindowsIdentity.GetCurrent())
                using (var algorithm = SHA256.Create())
                {
                    if (identity.User == null)
                    {
                        throw new InvalidOperationException("The current Windows user SID is unavailable.");
                    }
                    var hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(identity.User.Value));
                    var builder = new StringBuilder(TaskPrefix);
                    for (var index = 0; index < 10; index++)
                    {
                        builder.Append(hash[index].ToString("x2"));
                    }
                    return builder.ToString();
                }
            }
        }

        public static string Apply(bool enabled, string executable)
        {
            if (!enabled)
            {
                return RemoveCurrentTasks();
            }

            if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
            {
                return L.T("autostartNoPath");
            }

            string path;
            try
            {
                path = Path.GetFullPath(executable);
            }
            catch (Exception error)
            {
                return L.F("autostartFailed", error.Message);
            }

            if (!IsTrustedLocation(path))
            {
                return L.T("autostartRejected");
            }

            try
            {
                return Platform.IsXp ? ApplyRunKey(path) : ApplyTask(path);
            }
            catch (Exception error)
            {
                LegacyLog.Error("Startup registration failed.", error);
                return L.F("autostartFailed", error.Message);
            }
        }

        public static string RemoveAllOwnedTasks()
        {
            var registryResult = RemoveRunKey(true);
            if (Platform.IsXp)
            {
                return registryResult;
            }

            var taskResult = RemoveScheduledTasks(true);
            return string.IsNullOrEmpty(registryResult) ? taskResult : registryResult;
        }

        private static string RemoveCurrentTasks()
        {
            if (Platform.IsXp)
            {
                return RemoveRunKey();
            }

            return RemoveScheduledTasks(false);
        }

        private static string RemoveRunKey()
        {
            return RemoveRunKey(false);
        }

        private static string RemoveRunKey(bool allUsers)
        {
            try
            {
                var executablePath = Path.GetFullPath(System.Windows.Forms.Application.ExecutablePath);
                if (!allUsers)
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        RemoveOwnedRunValue(key, executablePath);
                    }
                    return string.Empty;
                }

                using (var users = Registry.Users)
                {
                    foreach (var sid in users.GetSubKeyNames())
                    {
                        if (!sid.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        using (var key = users.OpenSubKey(sid + "\\" + RunKey, true))
                        {
                            RemoveOwnedRunValue(key, executablePath);
                        }
                    }
                }
                return string.Empty;
            }
            catch (Exception error)
            {
                LegacyLog.Error("The registry startup entry could not be removed.", error);
                return L.T("autostartDeleteFailed");
            }
        }

        private static void RemoveOwnedRunValue(RegistryKey key, string executablePath)
        {
            if (key == null)
            {
                return;
            }

            var command = key.GetValue(RunValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if (string.IsNullOrEmpty(command) || command.Trim().Length == 0)
            {
                return;
            }

            command = Environment.ExpandEnvironmentVariables(command.Trim());
            string commandPath;
            if (command.StartsWith("\"", StringComparison.Ordinal))
            {
                var endQuote = command.IndexOf('\"', 1);
                if (endQuote <= 1)
                {
                    return;
                }
                commandPath = command.Substring(1, endQuote - 1);
            }
            else
            {
                var executableEnd = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (executableEnd < 0)
                {
                    return;
                }
                commandPath = command.Substring(0, executableEnd + 4).Trim();
            }

            try
            {
                if (string.Equals(Path.GetFullPath(commandPath), executablePath, StringComparison.OrdinalIgnoreCase))
                {
                    key.DeleteValue(RunValue, false);
                }
            }
            catch (Exception error)
            {
                LegacyLog.Warn("A startup registry command could not be validated: " + error.Message);
            }
        }

        private static string ApplyRunKey(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key == null)
                {
                    return L.T("autostartFailedEmpty");
                }

                key.SetValue(RunValue, "\"" + path + "\" " + TaskArguments);
            }

            return string.Empty;
        }

        private static string ApplyTask(string path)
        {
            try
            {
                string userId;
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    if (identity.User == null || string.IsNullOrEmpty(identity.Name))
                    {
                        return L.T("autostartFailedEmpty");
                    }
                    userId = identity.Name;
                }

                TaskSchedulerBridge.Register(TaskName, BuildTaskXml(path, userId), userId);
                var registryResult = RemoveRunKey();
                var legacyTaskResult = RemoveScheduledTasks(false, false, true);
                return string.IsNullOrEmpty(registryResult) ? legacyTaskResult : registryResult;
            }
            catch (Exception error)
            {
                LegacyLog.Error("The scheduled startup task could not be registered.", error);
                return L.T("autostartCreateFailed");
            }
        }

        private static bool IsTrustedLocation(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var file = new FileInfo(fullPath);
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0
                || HasWritableAccessForUntrustedPrincipal(file.GetAccessControl(), true))
            {
                return false;
            }

            var directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory) || !DirectoryTrusted(directory, true))
            {
                return false;
            }

            directory = Path.GetDirectoryName(directory);
            while (!string.IsNullOrEmpty(directory))
            {
                if (!DirectoryTrusted(directory, false))
                {
                    return false;
                }
                directory = Path.GetDirectoryName(directory);
            }

            return true;
        }

        private static bool DirectoryTrusted(string path, bool allowCreation)
        {
            try
            {
                var directory = new DirectoryInfo(path);
                return directory.Exists
                    && (directory.Attributes & FileAttributes.ReparsePoint) == 0
                    && !HasWritableAccessForUntrustedPrincipal(directory.GetAccessControl(), allowCreation);
            }
            catch (Exception error)
            {
                if (error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException)
                {
                    return false;
                }
                throw;
            }
        }

        private static bool HasWritableAccessForUntrustedPrincipal(FileSystemSecurity security, bool includeCreation)
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var untrusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Value,
                    new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null).Value,
                    new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value,
                    new SecurityIdentifier(WellKnownSidType.NTAuthoritySid, null).Value
                };

                if (identity.User != null)
                {
                    untrusted.Add(identity.User.Value);
                }

                if (identity.Groups != null)
                {
                    foreach (var group in identity.Groups)
                    {
                        var sid = group as SecurityIdentifier;
                        if (sid != null
                            && !sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                            && !sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
                        {
                            untrusted.Add(sid.Value);
                        }
                    }
                }

                var writeRights = FileSystemRights.Delete
                    | FileSystemRights.DeleteSubdirectoriesAndFiles
                    | FileSystemRights.ChangePermissions
                    | FileSystemRights.TakeOwnership;

                if (includeCreation)
                {
                    writeRights |= FileSystemRights.WriteData | FileSystemRights.AppendData;
                }
                var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier));
                foreach (FileSystemAccessRule rule in rules)
                {
                    if (rule.AccessControlType != AccessControlType.Allow
                        || (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0
                        || (((int)rule.FileSystemRights & (int)writeRights) == 0 && ((int)rule.FileSystemRights & GenericWriteBits) == 0))
                    {
                        continue;
                    }

                    var sid = (SecurityIdentifier)rule.IdentityReference;
                    if (sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
                        || sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
                    {
                        continue;
                    }

                    if (untrusted.Contains(sid.Value))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string RemoveScheduledTasks(bool allOwnedTasks, bool removeCurrentTask = true, bool removeLegacyCurrentName = true)
        {
            try
            {
                var currentName = TaskName;
                var legacyName = LegacyTaskName();
                var targets = new List<string>();
                foreach (var task in TaskSchedulerBridge.GetTaskDescriptions())
                {
                    var isCurrent = removeCurrentTask && string.Equals(task.Key, currentName, StringComparison.OrdinalIgnoreCase);
                    var isLegacy = removeLegacyCurrentName && string.Equals(task.Key, legacyName, StringComparison.OrdinalIgnoreCase);
                    var isOwned = IsOwnedTaskDescription(task.Value);
                    if ((allOwnedTasks && task.Key.StartsWith(TaskPrefix, StringComparison.OrdinalIgnoreCase) && isOwned)
                        || (!allOwnedTasks && (isCurrent || isLegacy) && isOwned))
                    {
                        targets.Add(task.Key);
                    }
                }

                foreach (var name in targets)
                {
                    TaskSchedulerBridge.Delete(name);
                }
                return string.Empty;
            }
            catch (Exception error)
            {
                LegacyLog.Error("Scheduled tasks could not be removed.", error);
                return L.T("autostartDeleteFailed");
            }
        }

        private static bool IsOwnedTaskDescription(string description)
        {
            return description.StartsWith(TaskOwnershipMarker.TrimEnd('|'), StringComparison.OrdinalIgnoreCase)
                || description.IndexOf("\nmemcleaner starts with Windows and watches memory in the background", StringComparison.Ordinal) >= 0
                || description.IndexOf("\nmemcleaner запускается вместе с Windows и следит за памятью в фоне", StringComparison.Ordinal) >= 0;
        }

        private static string LegacyTaskName()
        {
            var name = Environment.UserName.ToLowerInvariant();
            var builder = new StringBuilder();
            foreach (var character in name)
            {
                if (char.IsLetterOrDigit(character))
                {
                    builder.Append(character);
                }
            }
            return TaskPrefix + builder;
        }

        private static string BuildTaskXml(string executablePath, string userId)
        {
            var user = SecurityElement.Escape(userId);
            var command = SecurityElement.Escape(executablePath);
            var directory = SecurityElement.Escape(Path.GetDirectoryName(executablePath));
            var uri = SecurityElement.Escape(TaskOwnershipMarker.TrimEnd('|'));
            var description = SecurityElement.Escape(L.T("autostartTaskDescription"));

            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n"
                + "  <RegistrationInfo><URI>" + uri + "</URI><Description>" + description + "</Description></RegistrationInfo>\n"
                + "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger></Triggers>\n"
                + "  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n"
                + "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>\n"
                + "  <Actions Context=\"Author\"><Exec><Command>" + command + "</Command><Arguments>" + TaskArguments + "</Arguments><WorkingDirectory>" + directory + "</WorkingDirectory></Exec></Actions>\n"
                + "</Task>";
        }

    }
}
