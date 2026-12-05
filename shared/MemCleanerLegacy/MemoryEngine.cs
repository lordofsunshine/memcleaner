using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace MemCleanerLegacy
{
    [Flags]
    internal enum CleanAreas
    {
        None = 0,
        WorkingSets = 1,
        Standby = 2,
        Modified = 4,
        FileCache = 8
    }

    internal sealed class MemorySnapshot
    {
        public ulong TotalBytes;
        public ulong AvailableBytes;
        public ulong CommitBytes;
        public ulong CommitLimitBytes;
        public ulong CacheBytes;
        public ulong StandbyBytes;
        public ulong ModifiedBytes;
        public double UsedPercent;
        public double AvailablePercent
        {
            get { return TotalBytes == 0 ? 0 : AvailableBytes * 100.0 / TotalBytes; }
        }
    }

    internal sealed class CleanOutcome
    {
        public ulong AvailableIncreaseBytes;
        public TimeSpan Duration;
        public int CompletedAreas;
        public List<string> Errors = new List<string>();
        public bool Succeeded
        {
            get { return Errors.Count == 0 && CompletedAreas > 0; }
        }
    }

    internal static class MemoryEngine
    {
        private const ulong DefaultPageSize = 4096;
        private static long _lastMemoryListWarningTicks;

        public static MemorySnapshot Read()
        {
            var status = new NativeMethods.MemoryStatusEx();
            status.Length = (uint)Marshal.SizeOf(typeof(NativeMethods.MemoryStatusEx));

            if (!NativeMethods.GlobalMemoryStatusEx(ref status))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("errorRead"));
            }

            var used = status.TotalPhysical > status.AvailablePhysical
                ? status.TotalPhysical - status.AvailablePhysical
                : 0;
            var snapshot = new MemorySnapshot
            {
                TotalBytes = status.TotalPhysical,
                AvailableBytes = status.AvailablePhysical,
                CommitBytes = status.TotalPageFile > status.AvailablePageFile ? status.TotalPageFile - status.AvailablePageFile : 0,
                CommitLimitBytes = status.TotalPageFile,
                UsedPercent = status.TotalPhysical == 0 ? 0 : used * 100.0 / status.TotalPhysical
            };

            var info = new NativeMethods.PerformanceInformation();
            info.Size = (uint)Marshal.SizeOf(typeof(NativeMethods.PerformanceInformation));

            if (NativeMethods.GetPerformanceInfo(ref info, info.Size))
            {
                var pageSize = info.PageSize.ToUInt64();
                if (pageSize == 0)
                {
                    pageSize = DefaultPageSize;
                }

                snapshot.CacheBytes = Multiply(info.SystemCache.ToUInt64(), pageSize);
                if (snapshot.CacheBytes > snapshot.TotalBytes)
                {
                    snapshot.CacheBytes = snapshot.TotalBytes;
                }

                ReadMemoryLists(snapshot, pageSize);
            }

            return snapshot;
        }

        public static CleanAreas SupportedAreas
        {
            get
            {
                var areas = CleanAreas.WorkingSets;
                if (Platform.SupportsMemoryLists)
                {
                    areas |= CleanAreas.Standby | CleanAreas.Modified;
                }
                if (Platform.SupportsFileCache)
                {
                    areas |= CleanAreas.FileCache;
                }
                return areas;
            }
        }

        public static CleanOutcome Clean(CleanAreas areas, string excluded)
        {
            if (areas == CleanAreas.None)
            {
                throw new InvalidOperationException(L.T("validationAreas"));
            }

            var watch = Stopwatch.StartNew();
            var outcome = new CleanOutcome();
            var unsupported = areas & ~SupportedAreas;
            if (unsupported != CleanAreas.None)
            {
                outcome.Errors.Add(L.F("errorUnsupportedAreas", (int)unsupported));
                areas &= SupportedAreas;
            }
            if (areas == CleanAreas.None)
            {
                throw new InvalidOperationException(L.T("validationAreas"));
            }
            var before = Read();

            if (areas.Has(CleanAreas.WorkingSets))
            {
                RunArea(outcome, "areaWorkingSets", delegate
                {
                    var exclusions = ParseExclusions(excluded);
                    if (exclusions.Count == 0 && Platform.SupportsMemoryLists)
                    {
                        try
                        {
                            using (EnablePrivilege("SeProfileSingleProcessPrivilege"))
                            {
                                SetMemoryList(NativeMethods.MemoryEmptyWorkingSets);
                            }
                            return;
                        }
                        catch (Exception error)
                        {
                            if (error is OutOfMemoryException || error is StackOverflowException || error is AccessViolationException || error is ThreadAbortException)
                            {
                                throw;
                            }
                            LegacyLog.Warn("The system-wide working-set operation was unavailable; using process-level cleanup: " + error.Message);
                        }
                    }

                    using (TryEnablePrivilege("SeDebugPrivilege"))
                    {
                        TrimWorkingSets(exclusions, outcome);
                    }
                });
            }

            if (areas.Has(CleanAreas.Standby) && Platform.SupportsMemoryLists)
            {
                RunArea(outcome, "areaStandby", delegate
                {
                    using (EnablePrivilege("SeProfileSingleProcessPrivilege"))
                    {
                        SetMemoryList(NativeMethods.MemoryPurgeStandbyList);
                    }
                });
            }

            if (areas.Has(CleanAreas.Modified) && Platform.SupportsMemoryLists)
            {
                RunArea(outcome, "areaModified", delegate
                {
                    SetMemoryList(NativeMethods.MemoryFlushModifiedList);
                });
            }

            if (areas.Has(CleanAreas.FileCache) && Platform.SupportsFileCache)
            {
                RunArea(outcome, "areaFileCache", delegate
                {
                    using (EnablePrivilege("SeIncreaseQuotaPrivilege"))
                    {
                        FlushFileCache();
                    }
                });
            }

            watch.Stop();
            outcome.Duration = watch.Elapsed;
            var after = Read();
            outcome.AvailableIncreaseBytes = after.AvailableBytes > before.AvailableBytes ? after.AvailableBytes - before.AvailableBytes : 0;
            return outcome;
        }

        private static void RunArea(CleanOutcome outcome, string key, Action action)
        {
            try
            {
                action();
                outcome.CompletedAreas++;
            }
            catch (Exception error)
            {
                if (error is OutOfMemoryException || error is StackOverflowException || error is AccessViolationException || error is ThreadAbortException)
                {
                    throw;
                }
                outcome.Errors.Add(L.F("errorArea", L.T(key), error.Message));
                LegacyLog.Error("Cleanup area failed: " + key, error);
            }
        }

        private static HashSet<string> ParseExclusions(string excluded)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in (excluded ?? string.Empty).Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var name = raw.Trim().Trim('"');
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(0, name.Length - 4);
                }
                if (name.Length > 0)
                {
                    names.Add(name);
                }
            }
            return names;
        }

        private static void TrimWorkingSets(HashSet<string> names, CleanOutcome outcome)
        {
            var current = Process.GetCurrentProcess().Id;
            var trimmed = 0;
            var failed = 0;

            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (process.Id == current || process.Id <= 4)
                    {
                        continue;
                    }

                    string name;
                    try
                    {
                        name = process.ProcessName;
                    }
                    catch (InvalidOperationException)
                    {
                        continue;
                    }

                    if (names.Contains(name))
                    {
                        continue;
                    }

                    var handle = NativeMethods.OpenProcess(
                        NativeMethods.ProcessSetQuota | NativeMethods.ProcessQueryInformation,
                        false,
                        process.Id);

                    if (handle == IntPtr.Zero)
                    {
                        failed++;
                        continue;
                    }

                    try
                    {
                        if (NativeMethods.EmptyWorkingSet(handle))
                        {
                            trimmed++;
                        }
                        else
                        {
                            failed++;
                        }
                    }
                    finally
                    {
                        NativeMethods.CloseHandle(handle);
                    }
                }
                catch (Exception error)
                {
                    if (error is OutOfMemoryException || error is StackOverflowException || error is AccessViolationException || error is ThreadAbortException)
                    {
                        throw;
                    }
                    failed++;
                    LegacyLog.Warn("A process working set could not be changed: " + error.Message);
                }
                finally
                {
                    process.Dispose();
                }
            }

            if (failed > 0 && trimmed > 0)
            {
                outcome.Errors.Add(L.F("errorWorkingSetsPartial", trimmed, failed));
            }
            else if (failed > 0)
            {
                outcome.Errors.Add(L.F("errorWorkingSets", failed));
            }

            if (trimmed == 0)
            {
                outcome.Errors.Add(L.T("errorWorkingSetsNone"));
                LegacyLog.Warn("No eligible process working sets were changed.");
            }
        }

        private static void SetMemoryList(int command)
        {
            var value = command;
            var status = NativeMethods.NtSetSystemInformation(0x50, ref value, 4);
            if (status < 0)
            {
                throw new InvalidOperationException(L.F("errorNtStatus", status));
            }
            System.Threading.Thread.Sleep(120);
        }

        private static void FlushFileCache()
        {
            var flush = new IntPtr(-1);
            if (!NativeMethods.SetSystemFileCacheSize(flush, flush, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("errorFileCache"));
            }
        }

        private static PrivilegeLease TryEnablePrivilege(string name)
        {
            try
            {
                return EnablePrivilege(name);
            }
            catch (Exception error)
            {
                if (error is OutOfMemoryException || error is StackOverflowException || error is AccessViolationException || error is ThreadAbortException)
                {
                    throw;
                }
                LegacyLog.Warn("Optional privilege " + name + " is unavailable; accessible processes will still be processed: " + error.Message);
                return null;
            }
        }

        private static PrivilegeLease EnablePrivilege(string name)
        {
            IntPtr token;
            if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), NativeMethods.TokenAdjustPrivileges | NativeMethods.TokenQuery, out token))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the process token for " + name + ".");
            }

            IntPtr previous = IntPtr.Zero;
            try
            {
                NativeMethods.Luid luid;
                if (!NativeMethods.LookupPrivilegeValue(null, name, out luid))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Privilege " + name + " is unavailable.");
                }

                var requested = new NativeMethods.TokenPrivileges
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = NativeMethods.SePrivilegeEnabled
                };

                previous = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeMethods.TokenPrivileges)));
                NativeMethods.SetLastError(0);
                var adjusted = NativeMethods.AdjustTokenPrivileges(
                    token,
                    false,
                    ref requested,
                    Marshal.SizeOf(typeof(NativeMethods.TokenPrivileges)),
                    previous,
                    out _);
                var error = Marshal.GetLastWin32Error();

                if (!adjusted || error == NativeMethods.ErrorNotAllAssigned)
                {
                    if (adjusted)
                    {
                        RestorePrivilege(token, previous);
                    }
                    throw new Win32Exception(error, "Privilege " + name + " could not be enabled.");
                }

                var lease = new PrivilegeLease(token, previous);
                token = IntPtr.Zero;
                previous = IntPtr.Zero;
                return lease;
            }
            finally
            {
                if (previous != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(previous);
                }
                if (token != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(token);
                }
            }
        }

        private static void RestorePrivilege(IntPtr token, IntPtr previousPointer)
        {
            var previous = (NativeMethods.TokenPrivileges)Marshal.PtrToStructure(previousPointer, typeof(NativeMethods.TokenPrivileges));
            NativeMethods.SetLastError(0);
            var restored = NativeMethods.AdjustTokenPrivileges(token, false, ref previous, 0, IntPtr.Zero, out _);
            var error = Marshal.GetLastWin32Error();
            if (!restored || error == NativeMethods.ErrorNotAllAssigned)
            {
                LegacyLog.Warn("The previous privilege state could not be fully restored (" + error + ").");
            }
        }

        private static void ReadMemoryLists(MemorySnapshot snapshot, ulong pageSize)
        {
            if (!Platform.SupportsMemoryLists)
            {
                return;
            }

            var buffer = Marshal.AllocHGlobal(256);
            try
            {
                for (var index = 0; index < 32; index++)
                {
                    Marshal.WriteInt64(buffer, index * 8, 0);
                }

                int returned;
                var status = NativeMethods.NtQuerySystemInformation(NativeMethods.SystemMemoryListInformation, buffer, 256, out returned);
                if (status < 0 || returned < IntPtr.Size * 13)
                {
                    WarnMemoryListUnavailable(status);
                    return;
                }

                var pointerSize = IntPtr.Size;
                var modified = SaturatingAdd(ReadPointer(buffer, pointerSize * 2), ReadPointer(buffer, pointerSize * 3));
                ulong standby = 0;
                for (var index = 0; index < 8; index++)
                {
                    standby = SaturatingAdd(standby, ReadPointer(buffer, pointerSize * (5 + index)));
                }

                snapshot.StandbyBytes = Multiply(standby, pageSize);
                snapshot.ModifiedBytes = Multiply(modified, pageSize);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }


        private static void WarnMemoryListUnavailable(int status)
        {
            var now = DateTime.UtcNow.Ticks;
            var previous = Interlocked.Read(ref _lastMemoryListWarningTicks);
            if (now - previous >= TimeSpan.TicksPerMinute
                && Interlocked.CompareExchange(ref _lastMemoryListWarningTicks, now, previous) == previous)
            {
                LegacyLog.Warn("System memory list counters are not available: 0x" + status.ToString("X8"));
            }
        }

        private static ulong ReadPointer(IntPtr buffer, int offset)
        {
            return IntPtr.Size == 8
                ? unchecked((ulong)Marshal.ReadInt64(buffer, offset))
                : unchecked((uint)Marshal.ReadInt32(buffer, offset));
        }

        private static ulong SaturatingAdd(ulong left, ulong right)
        {
            return ulong.MaxValue - left < right ? ulong.MaxValue : left + right;
        }

        private static ulong Multiply(ulong count, ulong size)
        {
            return size == 0 || count > ulong.MaxValue / size ? 0 : count * size;
        }

        private sealed class PrivilegeLease : IDisposable
        {
            private IntPtr _token;
            private IntPtr _previous;

            public PrivilegeLease(IntPtr token, IntPtr previous)
            {
                _token = token;
                _previous = previous;
            }

            public void Dispose()
            {
                if (_token == IntPtr.Zero)
                {
                    return;
                }

                try
                {
                    RestorePrivilege(_token, _previous);
                }
                finally
                {
                    Marshal.FreeHGlobal(_previous);
                    NativeMethods.CloseHandle(_token);
                    _token = IntPtr.Zero;
                    _previous = IntPtr.Zero;
                }
            }
        }
    }

    internal static class Humanize
    {
        public static string Bytes(double bytes)
        {
            var absolute = Math.Abs(bytes);
            if (absolute >= 1024d * 1024 * 1024)
            {
                return L.F("unitGb", (bytes / (1024d * 1024 * 1024)).ToString("0.0", L.Culture));
            }
            if (absolute >= 1024 * 1024)
            {
                return L.F("unitMb", (bytes / (1024d * 1024)).ToString("0", L.Culture));
            }
            if (absolute >= 1024)
            {
                return L.F("unitKb", (bytes / 1024d).ToString("0", L.Culture));
            }
            return L.F("unitBytes", bytes.ToString("0", L.Culture));
        }

        public static string Percent(double value)
        {
            return L.F("unitPercent", value.ToString("0", L.Culture));
        }
    }
}
