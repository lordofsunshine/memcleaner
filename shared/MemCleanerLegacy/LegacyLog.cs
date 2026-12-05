using System;
using System.IO;
using System.Text;

namespace MemCleanerLegacy
{
    internal static class LegacyLog
    {
        private static readonly object Sync = new object();
        private static long _lastFailureTicks;
        private const long MaximumBytes = 512 * 1024;

        public static void Info(string message)
        {
            Write("INFO", message, null);
        }

        public static void Warn(string message)
        {
            Write("WARN", message, null);
        }

        public static void Error(string message, Exception error)
        {
            Write("ERROR", message, error);
        }

        public static void WriteEmergency(string message)
        {
            System.Diagnostics.Trace.WriteLine(DateTime.UtcNow.ToString("o") + " " + message);
        }

        private static void Write(string level, string message, Exception error)
        {
            lock (Sync)
            {
                try
                {
                    var file = LegacyStorage.LogFile;
                    var info = new FileInfo(file);
                    if (info.Exists && info.Length > MaximumBytes)
                    {
                        var backup = file + ".1";
                        if (File.Exists(backup))
                        {
                            LegacyStorage.ValidateExistingFile(backup);
                            File.Delete(backup);
                        }
                        LegacyStorage.ValidateExistingFile(file);
                        File.Move(file, backup);
                    }

                    var line = DateTime.UtcNow.ToString("o") + " [" + level + "] " + message;
                    if (error != null)
                    {
                        line += " | " + error.GetType().FullName + ": " + error.Message;
                    }
                    using (var stream = LegacyStorage.OpenAppend(file))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        writer.WriteLine(line);
                    }
                }
                catch (Exception)
                {
                    var now = Environment.TickCount;
                    if (unchecked(now - _lastFailureTicks) > 30000)
                    {
                        _lastFailureTicks = now;
                        WriteEmergency("Application logging is unavailable.");
                    }
                }
            }
        }
    }
}
