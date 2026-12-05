using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MemCleaner.Interop;
using MemCleaner.Localization;
using MemCleaner.Models;

namespace MemCleaner.Services;

public sealed class MemoryCleanerService
{
    private readonly MemoryProbe _probe;

    public MemoryCleanerService(MemoryProbe probe)
    {
        _probe = probe;
    }

    public Task<CleanResult> CleanAsync(CleanupArea areas, string exclusions, CancellationToken token = default)
        => Task.Run(() => Clean(areas, exclusions, token), token);

    private CleanResult Clean(CleanupArea areas, string exclusions, CancellationToken token)
    {
        if (areas == CleanupArea.None)
        {
            return new CleanResult { Errors = new[] { Loc.T("validationAreas") } };
        }

        var before = _probe.Read();
        var stopwatch = Stopwatch.StartNew();
        var errors = new List<string>();
        var completed = 0;
        var excluded = ProcessExclusionParser.Parse(exclusions);

        if (!token.IsCancellationRequested && areas.HasFlag(CleanupArea.WorkingSets))
        {
            RunArea(errors, "areaWorkingSets", () =>
            {
                if (excluded.Count == 0)
                {
                    try
                    {
                        using var privilege = EnablePrivilege("SeProfileSingleProcessPrivilege");
                        SetMemoryList(NativeMethods.MemoryEmptyWorkingSets);
                        return;
                    }
                    catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException and not ThreadAbortException)
                    {
                        LogService.Warn("The system-wide working-set operation was unavailable; using process-level cleanup: " + error.Message);
                    }
                }

                var processResult = TrimWorkingSets(excluded, token);
                if (processResult.Succeeded == 0)
                {
                    throw new InvalidOperationException(Loc.T("errorWorkingSetsNone"));
                }
                if (processResult.Failed > 0)
                {
                    errors.Add(Loc.F("errorWorkingSetsPartial", processResult.Succeeded, processResult.Failed));
                }
            }, ref completed);
        }

        if (!token.IsCancellationRequested && areas.HasFlag(CleanupArea.StandbyList))
        {
            RunArea(errors, "areaStandby", () =>
            {
                using var privilege = EnablePrivilege("SeProfileSingleProcessPrivilege");
                SetMemoryList(NativeMethods.MemoryPurgeStandbyList);
            }, ref completed);
        }

        if (!token.IsCancellationRequested && areas.HasFlag(CleanupArea.ModifiedPageList))
        {
            RunArea(errors, "areaModified", () =>
            {
                SetMemoryList(NativeMethods.MemoryFlushModifiedList);
            }, ref completed);
        }

        if (!token.IsCancellationRequested && areas.HasFlag(CleanupArea.SystemFileCache))
        {
            RunArea(errors, "areaFileCache", () =>
            {
                using var privilege = EnablePrivilege("SeIncreaseQuotaPrivilege");
                FlushFileCache();
            }, ref completed);
        }

        stopwatch.Stop();
        var after = _probe.Read();
        var increase = after.AvailableBytes > before.AvailableBytes
            ? after.AvailableBytes - before.AvailableBytes
            : 0;

        foreach (var error in errors)
        {
            LogService.Warn("Cleanup operation failed: " + error);
        }

        return new CleanResult
        {
            AvailableIncreaseBytes = increase,
            Duration = stopwatch.Elapsed,
            Succeeded = errors.Count == 0 && !token.IsCancellationRequested && completed > 0,
            Cancelled = token.IsCancellationRequested,
            CompletedAreas = completed,
            Errors = errors
        };
    }

    private static void RunArea(ICollection<string> errors, string areaKey, Action action, ref int completed)
    {
        try
        {
            action();
            completed++;
        }
        catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException and not StackOverflowException and not AccessViolationException and not ThreadAbortException)
        {
            errors.Add(Loc.F("errorAreaPrefix", Loc.T(areaKey), error.Message));
        }
    }

    private static (int Succeeded, int Failed) TrimWorkingSets(HashSet<string> excluded, CancellationToken token)
    {
        using var debugPrivilege = TryEnablePrivilege("SeDebugPrivilege");
        var current = Environment.ProcessId;
        var succeeded = 0;
        var failed = 0;

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                token.ThrowIfCancellationRequested();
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

                if (excluded.Contains(name))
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
                        succeeded++;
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
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or UnauthorizedAccessException)
            {
                failed++;
            }
            finally
            {
                process.Dispose();
            }
        }

        if (failed > 0)
        {
            LogService.Warn($"Working sets changed for {succeeded} processes; {failed} processes were skipped.");
        }

        return (succeeded, failed);
    }

    private static void SetMemoryList(int command)
    {
        if (!NativeMethods.HasMemoryListApi())
        {
            throw new PlatformNotSupportedException("The Windows memory list API is unavailable.");
        }

        var buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(buffer, command);
            var status = NativeMethods.NtSetSystemInformation(NativeMethods.SystemMemoryListInformation, buffer, sizeof(int));
            if (status < 0)
            {
                throw new InvalidOperationException(Loc.F("errorNtStatus", status));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void FlushFileCache()
    {
        var info = new NativeMethods.FileCacheInformation
        {
            MinimumWorkingSet = new UIntPtr(ulong.MaxValue),
            MaximumWorkingSet = new UIntPtr(ulong.MaxValue)
        };
        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.FileCacheInformation>());
        try
        {
            Marshal.StructureToPtr(info, buffer, false);
            var status = NativeMethods.NtSetSystemInformation(
                NativeMethods.SystemFileCacheInformation,
                buffer,
                Marshal.SizeOf<NativeMethods.FileCacheInformation>());
            if (status < 0)
            {
                LogService.Warn($"File cache limits reset returned 0x{status:X8}; the cache flush will continue.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        if (!NativeMethods.SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), Loc.T("errorFileCache"));
        }
    }

    private static PrivilegeLease? TryEnablePrivilege(string name)
    {
        try
        {
            return EnablePrivilege(name);
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException and not ThreadAbortException)
        {
            LogService.Warn("Optional privilege " + name + " is unavailable; accessible processes will still be processed: " + error.Message);
            return null;
        }
    }

    private static PrivilegeLease EnablePrivilege(string name)
    {
        if (!NativeMethods.OpenProcessToken(
                NativeMethods.GetCurrentProcess(),
                NativeMethods.TokenAdjustPrivileges | NativeMethods.TokenQuery,
                out var token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the process token for privilege " + name + ".");
        }

        IntPtr previous = IntPtr.Zero;
        try
        {
            if (!NativeMethods.LookupPrivilegeValue(null, name, out var luid))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Privilege " + name + " is not available on this system.");
            }

            var requested = new NativeMethods.TokenPrivileges
            {
                Count = 1,
                Luid = luid,
                Attributes = NativeMethods.SePrivilegeEnabled
            };
            previous = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.TokenPrivileges>());
            Marshal.SetLastPInvokeError(0);
            var adjusted = NativeMethods.AdjustTokenPrivileges(
                token,
                false,
                ref requested,
                Marshal.SizeOf<NativeMethods.TokenPrivileges>(),
                previous,
                IntPtr.Zero);
            var error = Marshal.GetLastPInvokeError();

            if (!adjusted || error == NativeMethods.ErrorNotAllAssigned)
            {
                if (adjusted)
                {
                    RestorePrivilege(token, previous);
                }
                throw new Win32Exception(error == 0 ? Marshal.GetLastWin32Error() : error, "Privilege " + name + " could not be enabled.");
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
        var previous = Marshal.PtrToStructure<NativeMethods.TokenPrivileges>(previousPointer);
        Marshal.SetLastPInvokeError(0);
        var restored = NativeMethods.AdjustTokenPrivileges(token, false, ref previous, 0, IntPtr.Zero, IntPtr.Zero);
        var error = Marshal.GetLastPInvokeError();
        if (!restored || error == NativeMethods.ErrorNotAllAssigned)
        {
            LogService.Warn("The previous privilege state could not be fully restored (" + error + ").");
        }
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
                _previous = IntPtr.Zero;
                _token = IntPtr.Zero;
            }
        }
    }
}
