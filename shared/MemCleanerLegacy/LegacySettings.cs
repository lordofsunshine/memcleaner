using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MemCleanerLegacy
{
    internal sealed class LegacySettings
    {
        private static readonly string FilePath = LegacyStorage.SettingsFile;

        public bool AutoEnabled;
        public bool UseInterval = true;
        public bool UseThreshold;
        public int IntervalMinutes = 30;
        public int ThresholdPercent = 80;
        public int CooldownMinutes = 5;
        public CleanAreas Areas = CleanAreas.WorkingSets | CleanAreas.Standby | CleanAreas.Modified | CleanAreas.FileCache;
        public string Language = "system";
        public bool MinimizeToTray = true;
        public bool NotifyOnClean = true;
        public bool StartWithWindows;
        public string Excluded = string.Empty;

        public static LegacySettings Load()
        {
            var settings = new LegacySettings();
            var supported = MemoryEngine.SupportedAreas;

            try
            {
                if (!LegacyStorage.Exists(FilePath))
                {
                    settings.Areas &= supported;
                    return settings;
                }

                LegacyStorage.ValidateExistingFile(FilePath);
                var info = new FileInfo(FilePath);

                if (info.Length > 64 * 1024)
                {
                    LegacyLog.Warn("The settings file exceeded the supported size and defaults were applied.");
                    settings.Areas &= supported;
                    return settings;
                }

                string[] lines;
                using (var stream = LegacyStorage.OpenRead(FilePath))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var list = new System.Collections.Generic.List<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        list.Add(line);
                    }
                    lines = list.ToArray();
                }

                foreach (var line in lines)
                {
                    var trimmed = line.Trim();

                    if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var index = trimmed.IndexOf('=');

                    if (index <= 0)
                    {
                        continue;
                    }

                    var key = trimmed.Substring(0, index).Trim();
                    var value = trimmed.Substring(index + 1).Trim();
                    settings.Apply(key, value);
                }
            }
            catch (Exception error)
            {
                LegacyLog.Error("Settings could not be loaded. Defaults were applied to invalid values.", error);
            }

            settings.IntervalMinutes = Clamp(settings.IntervalMinutes, 1, 180);
            settings.ThresholdPercent = Clamp(settings.ThresholdPercent, 40, 99);
            settings.CooldownMinutes = Clamp(settings.CooldownMinutes, 1, 120);
            settings.Language = L.Normalize(settings.Language);
            settings.Areas &= supported;
            if (!settings.UseInterval && !settings.UseThreshold)
            {
                settings.AutoEnabled = false;
            }

            if (settings.Areas == CleanAreas.None)
            {
                settings.Areas = CleanAreas.WorkingSets;
            }

            return settings;
        }

        public bool Save()
        {
            try
            {
                var builder = new StringBuilder();
                builder.AppendLine("# memcleaner legacy settings");
                builder.AppendLine("AutoEnabled=" + (AutoEnabled ? "1" : "0"));
                builder.AppendLine("UseInterval=" + (UseInterval ? "1" : "0"));
                builder.AppendLine("UseThreshold=" + (UseThreshold ? "1" : "0"));
                builder.AppendLine("IntervalMinutes=" + IntervalMinutes.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("ThresholdPercent=" + ThresholdPercent.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("CooldownMinutes=" + CooldownMinutes.ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("Areas=" + ((int)Areas).ToString(CultureInfo.InvariantCulture));
                builder.AppendLine("Language=" + Language);
                builder.AppendLine("MinimizeToTray=" + (MinimizeToTray ? "1" : "0"));
                builder.AppendLine("NotifyOnClean=" + (NotifyOnClean ? "1" : "0"));
                builder.AppendLine("StartWithWindows=" + (StartWithWindows ? "1" : "0"));
                builder.AppendLine("Excluded=" + Excluded.Replace("\r", " ").Replace("\n", " "));

                LegacyStorage.WriteAllTextAtomic(FilePath, builder.ToString());
                return true;
            }
            catch (Exception error)
            {
                LegacyLog.Error("Settings could not be saved.", error);
                return false;
            }
        }

        private void Apply(string key, string value)
        {
            int number;

            switch (key)
            {
                case "AutoEnabled":
                    if (TryParseBoolean(value, out var autoEnabled))
                    {
                        AutoEnabled = autoEnabled;
                    }
                    break;
                case "UseInterval":
                    if (TryParseBoolean(value, out var useInterval))
                    {
                        UseInterval = useInterval;
                    }
                    break;
                case "UseThreshold":
                    if (TryParseBoolean(value, out var useThreshold))
                    {
                        UseThreshold = useThreshold;
                    }
                    break;
                case "IntervalMinutes":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                    {
                        IntervalMinutes = number;
                    }
                    break;
                case "ThresholdPercent":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                    {
                        ThresholdPercent = number;
                    }
                    break;
                case "CooldownMinutes":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                    {
                        CooldownMinutes = number;
                    }
                    break;
                case "Areas":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 0)
                    {
                        Areas = (CleanAreas)number & MemoryEngine.SupportedAreas;
                    }
                    break;
                case "Language":
                    Language = L.Normalize(value);
                    break;
                case "MinimizeToTray":
                    if (TryParseBoolean(value, out var minimizeToTray))
                    {
                        MinimizeToTray = minimizeToTray;
                    }
                    break;
                case "NotifyOnClean":
                    if (TryParseBoolean(value, out var notifyOnClean))
                    {
                        NotifyOnClean = notifyOnClean;
                    }
                    break;
                case "StartWithWindows":
                    if (TryParseBoolean(value, out var startWithWindows))
                    {
                        StartWithWindows = startWithWindows;
                    }
                    break;
                case "Excluded":
                    Excluded = value;
                    break;
            }
        }


        private static bool TryParseBoolean(string value, out bool result)
        {
            if (value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
            {
                result = true;
                return true;
            }
            if (value == "0" || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            {
                result = false;
                return true;
            }
            result = false;
            return false;
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            if (value < minimum)
            {
                return minimum;
            }

            return value > maximum ? maximum : value;
        }
    }
}
