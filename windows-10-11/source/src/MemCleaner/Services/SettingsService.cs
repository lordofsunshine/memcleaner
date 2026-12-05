using System.IO;
using System.Text.Json;
using MemCleaner.Models;

namespace MemCleaner.Services;

public sealed class SettingsService
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AppSettings Load()
    {
        var path = AppPaths.SettingsFile;

        try
        {
            if (!File.Exists(path))
            {
                return AppSettings.CreateDefault();
            }

            SafeFileStore.ValidateExistingFile(path);
            if (new FileInfo(path).Length > MaxBytes)
            {
                LogService.Warn("The settings file is too large; default settings were loaded.");
                Backup(path);
                return AppSettings.CreateDefault();
            }

            using var stream = SafeFileStore.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                Backup(path);
                return AppSettings.CreateDefault();
            }

            var settings = AppSettings.CreateDefault();
            var values = document.RootElement;
            Read<bool>(values, "AutoCleanEnabled", value => settings.AutoCleanEnabled = value);
            Read<bool>(values, "UseInterval", value => settings.UseInterval = value);
            Read<int>(values, "IntervalMinutes", value => settings.IntervalMinutes = value);
            Read<bool>(values, "UseThreshold", value => settings.UseThreshold = value);
            Read<int>(values, "ThresholdPercent", value => settings.ThresholdPercent = value);
            Read<int>(values, "CooldownMinutes", value => settings.CooldownMinutes = value);
            ReadAreas(values, settings);
            Read<string>(values, "ExcludedProcesses", value => settings.ExcludedProcesses = value);
            Read<bool>(values, "StartWithWindows", value => settings.StartWithWindows = value);
            Read<bool>(values, "MinimizeToTray", value => settings.MinimizeToTray = value);
            Read<bool>(values, "NotifyOnClean", value => settings.NotifyOnClean = value);
            Read<bool>(values, "HotkeyEnabled", value => settings.HotkeyEnabled = value);
            Read<string>(values, "Language", value => settings.Language = value);
            settings.Clamp();
            return settings;
        }
        catch (JsonException error)
        {
            LogService.Error("The settings document is syntactically invalid; default settings were loaded.", error);
            Backup(path);
            return AppSettings.CreateDefault();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            LogService.Error("Could not read settings.", error);
            return AppSettings.CreateDefault();
        }
    }

    public bool Save(AppSettings settings)
    {
        try
        {
            var snapshot = settings.Clone();
            snapshot.Clamp();
            SafeFileStore.WriteAllTextAtomic(AppPaths.SettingsFile, JsonSerializer.Serialize(snapshot, Options));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            LogService.Error("Could not save settings.", error);
            return false;
        }
    }

    private static void Read<T>(JsonElement source, string name, Action<T> assign)
    {
        if (!TryGet(source, name, out var value))
        {
            return;
        }

        try
        {
            var parsed = value.Deserialize<T>();
            if (parsed is not null)
            {
                assign(parsed);
            }
        }
        catch (JsonException)
        {
            LogService.Warn("Invalid settings value was ignored: " + name);
        }
        catch (NotSupportedException)
        {
            LogService.Warn("Unsupported settings value was ignored: " + name);
        }
    }

    private static void ReadAreas(JsonElement source, AppSettings settings)
    {
        if (!TryGet(source, "Areas", out var value))
        {
            return;
        }

        var validMask = (int)(CleanupArea.WorkingSets | CleanupArea.StandbyList | CleanupArea.ModifiedPageList | CleanupArea.SystemFileCache);
        if (value.ValueKind == JsonValueKind.String
            && Enum.TryParse<CleanupArea>(value.GetString(), true, out var named)
            && (int)named >= 0)
        {
            settings.Areas = (CleanupArea)((int)named & validMask);
            return;
        }

        if (value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var numeric)
            && numeric >= 0)
        {
            settings.Areas = (CleanupArea)(numeric & validMask);
            return;
        }

        LogService.Warn("Invalid settings value was ignored: Areas");
    }

    private static bool TryGet(JsonElement source, string name, out JsonElement value)
    {
        foreach (var property in source.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static void Backup(string path)
    {
        try
        {
            if (File.Exists(path) && SafeFileStore.IsSafePath(path, false))
            {
                var backup = path + ".bak";
                if (File.Exists(backup) && SafeFileStore.IsSafePath(backup, false))
                {
                    File.Delete(backup);
                }
                File.Move(path, backup);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not create a settings backup: " + error.Message);
        }
    }
}
