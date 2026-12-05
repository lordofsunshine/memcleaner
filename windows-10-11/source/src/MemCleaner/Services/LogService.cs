using System.IO;
using System.Text;
using System.Threading;

namespace MemCleaner.Services;

public static class LogService
{
    private const long MaxBytes = 512 * 1024;
    private const int FlushThresholdBytes = 8192;
    private static readonly object Sync = new();
    private static long _lastWriteFailure;
    private static FileStream? _stream;
    private static StreamWriter? _writer;
    private static string? _path;
    private static long _writtenBytes;
    private static long _pendingBytes;
    private static bool _shutdown;

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? error = null) => Write("ERROR", message, error);

    private static void Write(string level, string message, Exception? error)
    {
        try
        {
            lock (Sync)
            {
                if (_shutdown)
                {
                    System.Diagnostics.Trace.WriteLine(message);
                    return;
                }

                EnsureWriter();
                var line = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)
                    + "Z " + level + " " + message;
                if (error is not null)
                {
                    line += " | " + error;
                }

                _writer!.WriteLine(line);
                _pendingBytes += Encoding.UTF8.GetByteCount(line) + Encoding.UTF8.GetByteCount(Environment.NewLine);

                if (_pendingBytes >= FlushThresholdBytes)
                {
                    FlushWriter();
                }

                if (_writtenBytes + _pendingBytes >= MaxBytes)
                {
                    FlushWriter();
                    Rotate();
                }
            }
        }
        catch (Exception)
        {
            lock (Sync)
            {
                try
                {
                    CloseWriter();
                }
                catch (Exception closeError)
                {
                    System.Diagnostics.Trace.WriteLine(closeError.Message);
                }
            }
            var now = Environment.TickCount64;
            var previous = Interlocked.Read(ref _lastWriteFailure);
            if (now - previous > 30000 && Interlocked.CompareExchange(ref _lastWriteFailure, now, previous) == previous)
            {
                System.Diagnostics.Trace.WriteLine("memcleaner could not write its log file.");
            }
        }
    }

    public static void Shutdown()
    {
        lock (Sync)
        {
            if (_shutdown)
            {
                return;
            }

            _shutdown = true;
            try
            {
                CloseWriter();
            }
            catch (Exception error)
            {
                System.Diagnostics.Trace.WriteLine("The application log could not be flushed: " + error.Message);
            }
        }
    }

    private static void EnsureWriter()
    {
        var path = AppPaths.LogFile;
        if (_writer is not null && string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CloseWriter();
        if (File.Exists(path))
        {
            SafeFileStore.ValidateExistingFile(path);
            _writtenBytes = new FileInfo(path).Length;
        }
        else
        {
            _writtenBytes = 0;
        }

        _stream = SafeFileStore.OpenAppend(path);
        _writer = new StreamWriter(_stream, new UTF8Encoding(false), 4096, true);
        _path = path;
    }

    private static void FlushWriter()
    {
        if (_writer is null)
        {
            return;
        }

        _writer.Flush();
        _writtenBytes += _pendingBytes;
        _pendingBytes = 0;
        _stream?.Flush(true);
    }

    private static void Rotate()
    {
        var path = _path;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        CloseWriter();
        var backup = path + ".old";
        if (File.Exists(backup))
        {
            SafeFileStore.ValidateExistingFile(backup);
            File.Delete(backup);
        }
        if (File.Exists(path))
        {
            SafeFileStore.ValidateExistingFile(path);
            File.Move(path, backup);
        }

        _path = null;
        EnsureWriter();
    }

    private static void CloseWriter()
    {
        try
        {
            if (_writer is not null)
            {
                _writer.Flush();
                _writtenBytes += _pendingBytes;
                _pendingBytes = 0;
                _writer.Dispose();
            }
        }
        finally
        {
            _writer = null;
            try
            {
                _stream?.Dispose();
            }
            finally
            {
                _stream = null;
                _path = null;
            }
        }
    }
}
