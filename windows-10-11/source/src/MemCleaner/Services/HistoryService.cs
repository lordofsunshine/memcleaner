using System.IO;
using System.Text.Json;
using MemCleaner.Models;

namespace MemCleaner.Services;

public sealed class HistoryService
{
    public const int Limit = 40;
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly object _sync = new();
    private List<CleanupRecord>? _records;

    public List<CleanupRecord> Load()
    {
        lock (_sync)
        {
            _records ??= LoadCore();
            return _records.ToList();
        }
    }

    public bool Append(CleanupRecord record)
    {
        lock (_sync)
        {
            _records ??= LoadCore();
            var updated = new List<CleanupRecord>(_records.Count + 1) { record };
            updated.AddRange(_records.Take(Limit - 1));

            if (!Save(updated))
            {
                return false;
            }

            _records = updated;
            return true;
        }
    }

    private static List<CleanupRecord> LoadCore()
    {
        var path = AppPaths.HistoryFile;
        try
        {
            if (!File.Exists(path))
            {
                return new List<CleanupRecord>();
            }

            SafeFileStore.ValidateExistingFile(path);
            if (new FileInfo(path).Length > MaxBytes)
            {
                LogService.Warn("The history file is too large; a backup was created.");
                Backup(path);
                return new List<CleanupRecord>();
            }

            using var stream = SafeFileStore.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("The history document must contain an array.");
            }

            var hasLegacyMetric = document.RootElement.EnumerateArray().Any(item =>
                item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("FreedBytes", out _)
                && !item.TryGetProperty("AvailableIncreaseBytes", out _));
            if (hasLegacyMetric)
            {
                LogService.Warn("The previous history used a non-comparable cleanup metric and was moved to a backup.");
                Backup(path);
                return new List<CleanupRecord>();
            }

            var records = document.RootElement.Deserialize<List<CleanupRecord>>(Options);
            return (records ?? new List<CleanupRecord>())
                .Where(record => record is not null && record.Timestamp.Year > 2000)
                .OrderByDescending(record => record.Timestamp)
                .Take(Limit)
                .ToList();
        }
        catch (JsonException error)
        {
            LogService.Error("The history file is invalid.", error);
            Backup(path);
            return new List<CleanupRecord>();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            LogService.Error("Could not read history.", error);
            return new List<CleanupRecord>();
        }
    }

    private static bool Save(List<CleanupRecord> records)
    {
        try
        {
            SafeFileStore.WriteAllTextAtomic(AppPaths.HistoryFile, JsonSerializer.Serialize(records, Options));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            LogService.Error("Could not save history.", error);
            return false;
        }
    }

    private static void Backup(string path)
    {
        try
        {
            if (!File.Exists(path) || !SafeFileStore.IsSafePath(path, false))
            {
                return;
            }

            var backup = path + ".bak";
            if (File.Exists(backup) && SafeFileStore.IsSafePath(backup, false))
            {
                File.Delete(backup);
            }
            File.Move(path, backup);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not create a history backup: " + error.Message);
        }
    }
}
