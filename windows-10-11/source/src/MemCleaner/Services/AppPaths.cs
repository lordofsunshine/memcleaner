using System.IO;
using System.Security.Principal;
using System.Threading;

namespace MemCleaner.Services;

public static class AppPaths
{
    private static readonly Lazy<string> DataRoot = new(ResolveRoot, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<string> InstanceToken = new(ResolveInstanceToken, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string Root => DataRoot.Value;
    public static string InstanceKey => InstanceToken.Value;
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string HistoryFile => Path.Combine(Root, "history.json");
    public static string LogFile => Path.Combine(Root, "log.txt");

    private static string ResolveRoot()
    {
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrWhiteSpace(common))
        {
            throw new IOException("The common application data directory is unavailable.");
        }

        var sharedRoot = Path.Combine(common, "MemCleaner");
        SafeFileStore.EnsureSafeDirectory(sharedRoot);

        var userRoot = Path.Combine(sharedRoot, "Users");
        SafeFileStore.EnsureSafeDirectory(userRoot);

        var userKey = GetUserKey();
        var root = Path.Combine(userRoot, userKey);
        SafeFileStore.EnsureSafeDirectory(root);

        MigrateFromDirectory(Path.Combine(sharedRoot, userKey), root);
        MigrateFromLegacyLocations(root);
        return root;
    }

    private static string GetUserKey()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value;
        if (string.IsNullOrWhiteSpace(sid))
        {
            throw new IOException("The current Windows user SID is unavailable.");
        }
        return sid.Replace('-', '_');
    }

    private static void MigrateFromLegacyLocations(string root)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var sources = new[]
        {
            string.IsNullOrWhiteSpace(local) ? null : Path.Combine(local, "memcleaner"),
            string.IsNullOrWhiteSpace(roaming) ? null : Path.Combine(roaming, "MemCleaner")
        };

        foreach (var source in sources)
        {
            MigrateFromDirectory(source, root);
        }
    }

    private static void MigrateFromDirectory(string? source, string target)
    {
        if (string.IsNullOrWhiteSpace(source)
            || string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(source)
            || !SafeFileStore.IsSafePath(source, false))
        {
            return;
        }

        foreach (var name in new[] { "settings.json", "history.json" })
        {
            var sourceFile = Path.Combine(source, name);
            var targetFile = Path.Combine(target, name);

            try
            {
                if (!File.Exists(sourceFile) || File.Exists(targetFile)
                    || !SafeFileStore.IsSafePath(sourceFile, false))
                {
                    continue;
                }

                using var input = SafeFileStore.OpenRead(sourceFile);
                if (input.Length > 8 * 1024 * 1024)
                {
                    System.Diagnostics.Trace.WriteLine("A legacy data file exceeded the migration size limit and was skipped: " + name);
                    continue;
                }
                SafeFileStore.CopyToNewAtomic(input, targetFile, 8 * 1024 * 1024);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                System.Diagnostics.Trace.WriteLine("A legacy data file could not be migrated: " + error.Message);
            }
        }
    }
    private static string ResolveInstanceToken()
    {
        var path = Path.Combine(Root, "instance.key");
        if (File.Exists(path))
        {
            return ReadInstanceToken(path);
        }

        var token = Guid.NewGuid().ToString("N");
        try
        {
            using var stream = SafeFileStore.CreateNew(path);
            using var writer = new StreamWriter(stream, System.Text.Encoding.ASCII, 1024, true);
            writer.Write(token);
            writer.Flush();
            stream.Flush(true);
            return token;
        }
        catch (IOException) when (File.Exists(path))
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    return ReadInstanceToken(path);
                }
                catch (IOException) when (attempt < 19)
                {
                    Thread.Sleep(25);
                }
            }
            throw new IOException("The protected application instance key could not be read.");
        }
    }

    private static string ReadInstanceToken(string path)
    {
        SafeFileStore.ValidateExistingFile(path);
        using var stream = SafeFileStore.OpenRead(path);
        using var reader = new StreamReader(stream, System.Text.Encoding.ASCII);
        var token = reader.ReadToEnd().Trim();
        if (token.Length != 32 || !token.All(Uri.IsHexDigit))
        {
            throw new IOException("The protected application instance key is invalid.");
        }
        return token;
    }

}
