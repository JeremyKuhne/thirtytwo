// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.SystemInformation;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace CpuMonitorSample;

internal sealed class CpuUtilization
{
    private CpuTimes? _previous;

    internal TelemetryReading Read()
    {
        try
        {
            CpuTimes current = Capture();
            CpuTimes? previous = _previous;
            _previous = current;
            return previous is { } baseline
                ? Calculate(baseline, current)
                : new(null, ReadingStatus.Baseline, "Waiting for a complete utilization interval.");
        }
        catch (Win32Exception error)
        {
            _previous = null;
            return new(null, ReadingStatus.Error, $"Utilization collection failed ({error.NativeErrorCode}): {error.Message}");
        }
    }

    internal static TelemetryReading Calculate(CpuTimes previous, CpuTimes current)
    {
        if (current.Idle < previous.Idle || current.Kernel < previous.Kernel || current.User < previous.User)
        {
            return new(null, ReadingStatus.Error, "CPU counters moved backwards; a new baseline is required.");
        }

        ulong idle = current.Idle - previous.Idle;
        double total = (double)(current.Kernel - previous.Kernel) + (current.User - previous.User);
        if (total <= 0 || idle > total)
        {
            return new(null, ReadingStatus.Error, "CPU counters did not provide a valid measurement interval.");
        }

        return new(100 * (1 - (idle / total)), ReadingStatus.Available, "Aggregate CPU utilization across processor groups.");
    }

    private static unsafe CpuTimes Capture()
    {
        ushort groups = PInvoke.GetActiveProcessorGroupCount();
        if (groups == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        ulong idle = 0;
        ulong kernel = 0;
        ulong user = 0;
        for (ushort group = 0; group < groups; group++)
        {
            GROUP_AFFINITY affinity = new() { Group = group, Mask = 1 };
            GROUP_AFFINITY previous;
            if (!PInvoke.SetThreadGroupAffinity(PInvoke.GetCurrentThread(), &affinity, &previous))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            try
            {
                FILETIME idleTime;
                FILETIME kernelTime;
                FILETIME userTime;
                if (!PInvoke.GetSystemTimes(out idleTime, out kernelTime, out userTime))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }

                idle = checked(idle + ToUInt64(idleTime));
                kernel = checked(kernel + ToUInt64(kernelTime));
                user = checked(user + ToUInt64(userTime));
            }
            finally
            {
                if (!PInvoke.SetThreadGroupAffinity(PInvoke.GetCurrentThread(), &previous, null))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }
            }
        }

        return new(idle, kernel, user);
    }

    private static ulong ToUInt64(FILETIME time)
        => ((ulong)unchecked((uint)time.dwHighDateTime) << 32) | unchecked((uint)time.dwLowDateTime);

    internal readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);
}
