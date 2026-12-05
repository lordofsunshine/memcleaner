using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace MemCleaner.Services;

internal static class SafeFileStore
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileAppendData = 0x00000004;
    private const uint ReadAttributes = 0x00000080;
    private const uint ShareRead = 0x00000001;
    private const uint ShareWrite = 0x00000002;
    private const uint ShareDelete = 0x00000004;
    private const uint OpenExisting = 3;
    private const uint OpenAlways = 4;
    private const uint DispositionCreateNew = 1;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileAttributeReparsePoint = 0x00000400;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(
        string name,
        uint access,
        uint share,
        IntPtr security,
        uint creationDisposition,
        uint flags,
        IntPtr template);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);

    public static bool IsSafePath(string path, bool allowMissingLeaf = true)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath);

            if (string.IsNullOrEmpty(root))
            {
                return false;
            }

            var relative = fullPath.Substring(root.Length);
            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var current = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            for (var index = 0; index < parts.Length; index++)
            {
                var part = parts[index];
                if (part.Length == 0)
                {
                    continue;
                }

                current = Path.Combine(current, part);
                var isLeaf = index == parts.Length - 1;
                using (var handle = OpenPath(current, ReadAttributes, OpenExisting))
                {
                    if (handle.IsInvalid)
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (isLeaf && allowMissingLeaf && (error == ErrorFileNotFound || error == ErrorPathNotFound))
                        {
                            continue;
                        }
                        return false;
                    }

                    if (!GetFileInformationByHandle(handle, out var information)
                        || (information.FileAttributes & FileAttributeReparsePoint) != 0)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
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
        return OpenStream(path, GenericWrite, DispositionCreateNew, FileAccess.Write, 0);
    }

    private static FileStream OpenStream(string path, uint access, uint disposition, FileAccess fileAccess, uint? share = null)
    {
        var handle = OpenPath(path, access, disposition, share ?? (ShareRead | ShareWrite | ShareDelete));
        try
        {
            EnsureRegularFile(handle, path);
            return new FileStream(handle, fileAccess, 4096, false);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public static void ValidateExistingFile(string path)
    {
        EnsureSafeParent(path);
        using var handle = OpenPath(path, ReadAttributes, OpenExisting);
        EnsureRegularFile(handle, path);
    }

    public static void EnsureSafeDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var parent = Directory.GetParent(fullPath)?.FullName;

        if (string.IsNullOrEmpty(parent) || !IsSafePath(parent, false))
        {
            throw new IOException("The parent of the application data directory is not safe.");
        }

        var security = new DirectorySecurity();
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        security.SetOwner(administrators);
        security.SetAccessRuleProtection(true, false);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        security.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));

        var directory = new DirectoryInfo(fullPath);
        if (!directory.Exists)
        {
            directory.Create(security);
        }
        else
        {
            if (!IsSafePath(fullPath, false))
            {
                throw new IOException("A storage directory contains a reparse point or cannot be verified.");
            }

            if (!HasHardenedSecurity(directory, administrators, system))
            {
                directory.SetAccessControl(security);
            }
        }

        if (!IsSafePath(fullPath, false))
        {
            throw new IOException("The application data directory changed during initialization.");
        }
        ValidateDirectorySecurity(directory, administrators, system);
    }

    private static bool HasHardenedSecurity(DirectoryInfo directory, SecurityIdentifier administrators, SecurityIdentifier system)
    {
        try
        {
            ValidateDirectorySecurity(directory, administrators, system);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static void ValidateDirectorySecurity(DirectoryInfo directory, SecurityIdentifier administrators, SecurityIdentifier system)
    {
        var security = directory.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        if (owner is null || !owner.Equals(administrators) || !security.AreAccessRulesProtected)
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

    public static void CopyToNewAtomic(Stream source, string destination, long maximumBytes)
    {
        var fullPath = Path.GetFullPath(destination);
        EnsureSafeParent(fullPath);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var output = CreateNew(temporary))
            {
                var buffer = new byte[81920];
                long copied = 0;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    copied += read;
                    if (copied > maximumBytes)
                    {
                        throw new IOException("The migration source exceeded the permitted size.");
                    }
                    output.Write(buffer, 0, read);
                }
                output.Flush(true);
            }

            if (File.Exists(fullPath))
            {
                throw new IOException("The migration destination already exists.");
            }

            File.Move(temporary, fullPath);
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
        var fullPath = Path.GetFullPath(path);
        EnsureSafeParent(fullPath);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var stream = CreateNew(temporary))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(true);
            }

            if (File.Exists(fullPath))
            {
                ValidateExistingFile(fullPath);
                File.Replace(temporary, fullPath, null, true);
            }
            else
            {
                File.Move(temporary, fullPath);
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

    private static SafeFileHandle OpenPath(string path, uint access, uint disposition, uint share = ShareRead | ShareWrite | ShareDelete)
    {
        return CreateFile(
            Path.GetFullPath(path),
            access,
            share,
            IntPtr.Zero,
            disposition,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics,
            IntPtr.Zero);
    }

    private static void EnsureRegularFile(SafeFileHandle handle, string path)
    {
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The storage file could not be opened.");
        }

        if (!GetFileInformationByHandle(handle, out var information))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The storage file could not be inspected.");
        }

        if ((information.FileAttributes & FileAttributeReparsePoint) != 0)
        {
            throw new IOException("Reparse points are not allowed for application data files: " + path);
        }

        if ((information.FileAttributes & (uint)FileAttributes.Directory) != 0)
        {
            throw new IOException("A directory cannot be used as an application data file: " + path);
        }
    }

    private static void EnsureSafeParent(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));

        if (string.IsNullOrEmpty(directory) || !IsSafePath(directory, false))
        {
            throw new IOException("The parent directory is not safe for application data access.");
        }
    }
}
