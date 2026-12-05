using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MemCleanerLegacy
{
    internal sealed class HistoryEntry
    {
        public DateTime Time;
        public ulong AvailableIncrease;
        public string Trigger;
    }

    internal static class HistoryStore
    {
        private static readonly string FilePath = LegacyStorage.HistoryFile;
        private const int RecordLimit = 200;
        private const long MaximumFileBytes = 128 * 1024;
        private static int _recordCount = -1;

        public static List<HistoryEntry> Load()
        {
            var entries = new List<HistoryEntry>();

            try
            {
                if (!LegacyStorage.Exists(FilePath))
                {
                    return entries;
                }

                LegacyStorage.ValidateExistingFile(FilePath);
                var info = new FileInfo(FilePath);
                if (info.Length > MaximumFileBytes)
                {
                    TrimFile();
                }

                string[] lines;
                using (var stream = LegacyStorage.OpenRead(FilePath))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var list = new List<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        list.Add(line);
                    }
                    lines = list.ToArray();
                    _recordCount = lines.Length;
                }

                foreach (var line in lines)
                {
                    var parts = line.Split('|');

                    if (parts.Length != 3)
                    {
                        continue;
                    }

                    DateTime time;
                    ulong freed;

                    if (!DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                    {
                        continue;
                    }

                    if (!ulong.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out freed))
                    {
                        continue;
                    }

                    entries.Insert(0, new HistoryEntry { Time = time, AvailableIncrease = freed, Trigger = parts[2] });
                }
            }
            catch (Exception error)
            {
                LegacyLog.Error("Cleanup history could not be loaded.", error);
            }

            if (_recordCount > RecordLimit)
            {
                var trimmedCount = TrimFile();
                if (trimmedCount >= 0)
                {
                    _recordCount = trimmedCount;
                }
            }

            if (entries.Count > RecordLimit)
            {
                entries.RemoveRange(RecordLimit, entries.Count - RecordLimit);
            }

            return entries;
        }

        public static bool Append(HistoryEntry entry)
        {
            try
            {
                if (_recordCount < 0)
                {
                    Load();
                    if (_recordCount < 0)
                    {
                        _recordCount = 0;
                    }
                }

                var line = entry.Time.ToString("s", CultureInfo.InvariantCulture)
                    + "|" + entry.AvailableIncrease.ToString(CultureInfo.InvariantCulture)
                    + "|" + entry.Trigger + Environment.NewLine;

                using (var stream = LegacyStorage.OpenAppend(FilePath))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(line);
                }

                _recordCount++;

                var info = new FileInfo(FilePath);
                if (_recordCount > RecordLimit || info.Length > MaximumFileBytes)
                {
                    var trimmedCount = TrimFile();
                    if (trimmedCount >= 0)
                    {
                        _recordCount = trimmedCount;
                    }
                }
                return true;
            }
            catch (Exception error)
            {
                LegacyLog.Error("Cleanup history could not be saved.", error);
                return false;
            }
        }

        private static int TrimFile()
        {
            try
            {
                if (!LegacyStorage.Exists(FilePath))
                {
                    return 0;
                }

                string[] lines;
                using (var stream = LegacyStorage.OpenRead(FilePath))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var items = new List<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        items.Add(line);
                    }
                    lines = items.ToArray();
                }
                var keep = Math.Min(RecordLimit, lines.Length);
                var start = lines.Length - keep;
                var trimmed = new string[keep];
                Array.Copy(lines, start, trimmed, 0, keep);
                LegacyStorage.WriteAllTextAtomic(FilePath, trimmed.Length == 0 ? string.Empty : string.Join(Environment.NewLine, trimmed) + Environment.NewLine);
                return trimmed.Length;
            }
            catch (Exception error)
            {
                LegacyLog.Error("Cleanup history could not be trimmed.", error);
                return -1;
            }
        }
    }
}
