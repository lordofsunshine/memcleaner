using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace MemCleanerLegacy
{
    internal static class LegacyStorage
    {
        private const uint GenericRead = 0x80000000;
        private const uint FileAppendData = 0x00000004;
        private const uint ReadAttributes = 0x00000080;
        private const uint ShareRead = 0x00000001;
        private const uint ShareWrite = 0x00000002;
        private const uint ShareDelete = 0x00000004;
        private const uint OpenExisting = 3;
        private const uint OpenAlways = 4;
        private const uint DispositionCreateNew = 1;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const uint ReparsePoint = 0x00000400;
        private const uint DirectoryAttribute = 0x00000010;

        private static readonly string RootPath = ResolveRoot();

        public static string Root
        {
            get { return RootPath; }
        }

        public static string InstanceKey
        {
            get { return ResolveInstanceKey(); }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(RootPath, "legacy-settings.ini"); }
        }

        public static string HistoryFile
        {
            get { return Path.Combine(RootPath, "legacy-history.txt"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(RootPath, "legacy-log.txt"); }
        }

        private static string ResolveRoot()
        {
            var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (string.IsNullOrEmpty(common))
            {
                throw new IOException("The common application data directory is unavailable.");
            }

            var shared = Path.Combine(common, "MemCleaner");
            EnsureDirectory(shared);
            var users = Path.Combine(shared, "Users");
            EnsureDirectory(users);
            var root = Path.Combine(users, GetSidKey());
            EnsureDirectory(root);
            MigrateLegacyData(root);
            return root;
        }

        private static string GetSidKey()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                if (identity.User == null)
                {
                    throw new IOException("The current Windows user SID is unavailable.");
                }
                return identity.User.Value.Replace('-', '_');
            }
        }

        public static void EnsureDirectory(string path)
        {
            var full = Path.GetFullPath(path);
            var parent = Directory.GetParent(full);
            if (parent == null || !IsSafePath(parent.FullName, false))
            {
                throw new IOException("The application data parent directory is not safe.");
            }

            var security = new DirectorySecurity();
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            security.SetOwner(administrators);
            security.SetAccessRuleProtection(true, false);
            var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));

            var directory = new DirectoryInfo(full);
            if (!directory.Exists)
            {
                directory.Create(security);
            }
            else
            {
                if (!IsSafePath(full, false))
                {
                    throw new IOException("The application data directory contains a reparse point.");
                }

                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                if (!HasHardenedSecurity(directory, administrators, system))
                {
                    directory.SetAccessControl(security);
                }
            }

            if (!IsSafePath(full, false))
            {
                throw new IOException("The application data directory changed during initialization.");
            }
            ValidateDirectorySecurity(directory, administrators, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));
        }

        private static bool HasHardenedSecurity(DirectoryInfo directory, SecurityIdentifier administrators, SecurityIdentifier system)
        {
            try
            {
                ValidateDirectorySecurity(directory, administrators, system);
                return true;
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

        private static void ValidateDirectorySecurity(DirectoryInfo directory, SecurityIdentifier administrators, SecurityIdentifier system)
        {
            var security = directory.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            var owner = (SecurityIdentifier)security.GetOwner(typeof(SecurityIdentifier));
            if (!owner.Equals(administrators) || !security.AreAccessRulesProtected)
            {
                throw new IOException("The application data directory does not have a protected owner and ACL.");
            }

            var hasAdministrators = false;
            var hasSystem = false;
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow)
                {
                    continue;
                }

                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (sid.Equals(administrators))
                {
                    hasAdministrators |= (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl;
                    continue;
                }
                if (sid.Equals(system))
                {
                    hasSystem |= (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl;
                    continue;
                }

                throw new IOException("The application data directory grants access to an unexpected principal.");
            }

            if (!hasAdministrators || !hasSystem)
            {
                throw new IOException("The application data directory is missing required system access rules.");
            }
        }

        private static void MigrateLegacyData(string root)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local))
            {
                return;
            }

            var sourceRoot = Path.Combine(local, "memcleaner");
            if (!Directory.Exists(sourceRoot) || !IsSafePath(sourceRoot, false))
            {
                return;
            }

            var names = new[] { "legacy-settings.ini", "legacy-history.txt" };
            foreach (var name in names)
            {
                var source = Path.Combine(sourceRoot, name);
                var target = Path.Combine(root, name);
                try
                {
                    if (!File.Exists(source) || File.Exists(target) || !IsSafePath(source, false))
                    {
                        continue;
                    }
                    using (var input = OpenRead(source))
                    {
                        if (input.Length > 8 * 1024 * 1024)
                        {
                            LegacyLog.WriteEmergency("A legacy data file exceeded the migration size limit and was skipped: " + name);
                            continue;
                        }
                        CopyToNewAtomic(input, target, 8 * 1024 * 1024);
                    }
                }
                catch (Exception error)
                {
                    LegacyLog.WriteEmergency("Legacy data migration failed: " + error.Message);
                }
            }
        }


        private static string ResolveInstanceKey()
        {
            var path = Path.Combine(RootPath, "instance.key");
            if (Exists(path))
            {
                return ReadInstanceKey(path);
            }

            var token = Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = CreateNewExclusive(path))
                using (var writer = new StreamWriter(stream, System.Text.Encoding.ASCII))
                {
                    writer.Write(token);
                    writer.Flush();
                    FlushToDisk(stream);
                }
                return token;
            }
            catch (IOException)
            {
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    try
                    {
                        if (Exists(path))
                        {
                            return ReadInstanceKey(path);
                        }
                    }
                    catch (IOException)
                    {
                        if (attempt == 19)
                        {
                            throw;
                        }
                    }
                    Thread.Sleep(25);
                }
                throw new IOException("The protected application instance key could not be read.");
            }
        }

        private static string ReadInstanceKey(string path)
        {
            ValidateExistingFile(path);
            using (var stream = OpenRead(path))
            using (var reader = new StreamReader(stream, System.Text.Encoding.ASCII))
            {
                var token = reader.ReadToEnd().Trim();
                if (token.Length != 32 || !IsHex(token))
                {
                    throw new IOException("The protected application instance key is invalid.");
                }
                return token;
            }
        }

        private static bool IsHex(string value)
        {
            foreach (var character in value)
            {
                if (!Uri.IsHexDigit(character))
                {
                    return false;
                }
            }
            return true;
        }

        private static FileStream CreateNewExclusive(string path)
        {
            EnsureSafeParent(path);
            var handle = OpenPath(path, 0x40000000, DispositionCreateNew, 0);
            try
            {
                EnsureRegularFile(handle, path);
                return new FileStream(handle, FileAccess.Write);
            }
            catch
            {
                if (handle != IntPtr.Zero && handle != new IntPtr(-1))
                {
                    NativeMethods.CloseHandle(handle);
                }
                throw;
            }
        }

        public static FileStream OpenRead(string path)
        {
            EnsureSafeParent(path);
            return OpenStream(path, GenericRead, OpenExisting, FileAccess.Read);
        }

        public static FileStream OpenAppend(string path)
        {
            EnsureSafeParent(path);
            return OpenStream(path, FileAppendData, OpenAlways, FileAccess.Write);
        }

        public static FileStream CreateNew(string path)
        {
            EnsureSafeParent(path);
            return OpenStream(path, 0x40000000, DispositionCreateNew, FileAccess.Write);
        }

        private static FileStream OpenStream(string path, uint access, uint disposition, FileAccess fileAccess)
        {
            var handle = OpenPath(path, access, disposition);
            try
            {
                EnsureRegularFile(handle, path);
                return new FileStream(handle, fileAccess);
            }
            catch
            {
                if (handle != IntPtr.Zero && handle != new IntPtr(-1))
                {
                    NativeMethods.CloseHandle(handle);
                }
                throw;
            }
        }

        public static bool Exists(string path)
        {
            if (!File.Exists(path))
            {
                return false;
            }
            using (var stream = OpenRead(path))
            {
                return true;
            }
        }

        private static void CopyToNewAtomic(Stream source, string destination, long maximumBytes)
        {
            EnsureSafeParent(destination);
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = CreateNew(temporary))
                {
                    var buffer = new byte[81920];
                    int read;
                    long copied = 0;
                    while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        copied += read;
                        if (copied > maximumBytes)
                        {
                            throw new IOException("The migration source exceeded the permitted size.");
                        }
                        output.Write(buffer, 0, read);
                    }
                    FlushToDisk(output);
                }

                if (File.Exists(destination))
                {
                    throw new IOException("The migration destination already exists.");
                }
                File.Move(temporary, destination);
            }
            finally
            {
                try
                {
                    if (File.Exists(temporary))
                    {
                        ValidateExistingFile(temporary);
                        File.Delete(temporary);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        public static void WriteAllTextAtomic(string path, string content)
        {
            EnsureSafeParent(path);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = CreateNew(temporary))
                using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
                {
                    writer.Write(content);
                    writer.Flush();
                    FlushToDisk(stream);
                }

                if (File.Exists(path))
                {
                    ValidateExistingFile(path);
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(temporary))
                    {
                        ValidateExistingFile(temporary);
                        File.Delete(temporary);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        public static void ValidateExistingFile(string path)
        {
            EnsureSafeParent(path);
            var handle = OpenPath(path, ReadAttributes, OpenExisting);
            try
            {
                EnsureRegularFile(handle, path);
            }
            finally
            {
                NativeMethods.CloseHandle(handle);
            }
        }

        private static bool IsSafePath(string path, bool allowMissingLeaf)
        {
            try
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root))
                {
                    return false;
                }

                var current = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var parts = full.Substring(root.Length).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                for (var index = 0; index < parts.Length; index++)
                {
                    if (parts[index].Length == 0)
                    {
                        continue;
                    }
                    current = Path.Combine(current, parts[index]);
                    var handle = OpenPath(current, ReadAttributes, OpenExisting);
                    if (handle == IntPtr.Zero || handle == new IntPtr(-1))
                    {
                        if (allowMissingLeaf && index == parts.Length - 1)
                        {
                            continue;
                        }
                        return false;
                    }

                    try
                    {
                        NativeMethods.ByHandleFileInformation info;
                        if (!NativeMethods.GetFileInformationByHandle(handle, out info) || (info.FileAttributes & ReparsePoint) != 0)
                        {
                            return false;
                        }
                    }
                    finally
                    {
                        NativeMethods.CloseHandle(handle);
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void EnsureSafeParent(string path)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(parent) || !IsSafePath(parent, false))
            {
                throw new IOException("The application data parent directory is not safe.");
            }
        }

        private static void FlushToDisk(FileStream stream)
        {
            stream.Flush();
            if (!NativeMethods.FlushFileBuffers(stream.Handle))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "The application data file could not be flushed to disk.");
            }
        }

        private static IntPtr OpenPath(string path, uint access, uint disposition, uint share = ShareRead | ShareWrite | ShareDelete)
        {
            return NativeMethods.CreateFile(Path.GetFullPath(path), access, share, IntPtr.Zero, disposition, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        }

        private static void EnsureRegularFile(IntPtr handle, string path)
        {
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                throw new IOException("The application data file could not be opened.");
            }

            NativeMethods.ByHandleFileInformation info;
            if (!NativeMethods.GetFileInformationByHandle(handle, out info))
            {
                throw new IOException("The application data file could not be inspected.");
            }
            if ((info.FileAttributes & ReparsePoint) != 0 || (info.FileAttributes & DirectoryAttribute) != 0)
            {
                throw new IOException("The application data path is not a regular file: " + path);
            }
        }


    }
}
