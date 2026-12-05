using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using MemCleaner.Interop;
using MemCleaner.Models;

namespace MemCleaner.Services;

public sealed class MemoryProbe
{
    private const ulong DefaultPageSize = 4096;
    private static long _lastPerformanceWarning;

    public MemorySnapshot Read()
    {
        var status = new NativeMethods.MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>()
        };

        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GlobalMemoryStatusEx failed.");
        }

        var info = new NativeMethods.PerformanceInformation
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.PerformanceInformation>()
        };
        var hasInfo = NativeMethods.GetPerformanceInfo(ref info, info.Size);
        var pageSize = ResolvePageSize(info.PageSize, hasInfo);
        var cached = hasInfo ? Multiply(info.SystemCache.ToUInt64(), pageSize) : 0;
        var commit = hasInfo ? Multiply(info.CommitTotal.ToUInt64(), pageSize) : 0;
        var limit = hasInfo ? Multiply(info.CommitLimit.ToUInt64(), pageSize) : 0;
        var memoryLists = ReadMemoryLists(pageSize, out var standby, out var modified);

        if (!hasInfo || !memoryLists)
        {
            WarnRateLimited("One or more extended memory counters are unavailable.");
        }

        if (cached > status.TotalPhys)
        {
            cached = status.TotalPhys;
        }

        if (limit > 0 && commit > limit)
        {
            commit = limit;
        }

        return new MemorySnapshot
        {
            TotalBytes = status.TotalPhys,
            AvailableBytes = status.AvailPhys,
            CachedBytes = cached,
            StandbyBytes = standby,
            ModifiedBytes = modified,
            CommitBytes = commit,
            CommitLimitBytes = limit
        };
    }

    private static bool ReadMemoryLists(ulong pageSize, out ulong standby, out ulong modified)
    {
        standby = 0;
        modified = 0;
        if (!NativeMethods.HasMemoryListApi())
        {
            return false;
        }

        var buffer = Marshal.AllocHGlobal(256);

        try
        {
            for (var index = 0; index < 32; index++)
            {
                Marshal.WriteInt64(buffer, index * 8, 0);
            }

            var status = NativeMethods.NtQuerySystemInformation(
                NativeMethods.SystemMemoryListInformation,
                buffer,
                256,
                out var returnedLength);

            var requiredLength = IntPtr.Size * 13;
            if (status < 0 || returnedLength < requiredLength)
            {
                return false;
            }

            var pointerSize = IntPtr.Size;
            var modifiedPages = ReadPointerValue(buffer, pointerSize * 2);
            var modifiedNoWritePages = ReadPointerValue(buffer, pointerSize * 3);
            var standbyPages = 0UL;

            for (var index = 0; index < 8; index++)
            {
                standbyPages = SaturatingAdd(standbyPages, ReadPointerValue(buffer, pointerSize * (5 + index)));
            }

            standby = Multiply(standbyPages, pageSize);
            modified = Multiply(SaturatingAdd(modifiedPages, modifiedNoWritePages), pageSize);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static ulong ReadPointerValue(IntPtr buffer, int offset)
        => IntPtr.Size == 8 ? unchecked((ulong)Marshal.ReadInt64(buffer, offset)) : unchecked((uint)Marshal.ReadInt32(buffer, offset));

    private static ulong SaturatingAdd(ulong left, ulong right)
        => ulong.MaxValue - left < right ? ulong.MaxValue : left + right;

    private static ulong ResolvePageSize(UIntPtr raw, bool hasInfo)
    {
        if (!hasInfo || raw == UIntPtr.Zero)
        {
            return DefaultPageSize;
        }

        var value = raw.ToUInt64();
        return value < DefaultPageSize || value > 1024 * 1024 || (value & (value - 1)) != 0
            ? DefaultPageSize
            : value;
    }

    private static ulong Multiply(ulong pages, ulong pageSize)
        => pageSize == 0 || pages > ulong.MaxValue / pageSize ? 0 : pages * pageSize;

    private static void WarnRateLimited(string message)
    {
        var now = Environment.TickCount64;
        var previous = Interlocked.Read(ref _lastPerformanceWarning);
        if (now - previous > 30000 && Interlocked.CompareExchange(ref _lastPerformanceWarning, now, previous) == previous)
        {
            LogService.Warn(message);
        }
    }
}
