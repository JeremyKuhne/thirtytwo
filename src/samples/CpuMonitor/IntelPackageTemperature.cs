// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.SystemInformation;

namespace CpuMonitorSample;

internal sealed class IntelPackageTemperature : Touki.DisposableBase
{
    internal const uint TemperatureTarget = 0x1A2;
    internal const uint PackageThermalStatus = 0x1B1;
    private const uint LoadModule = (41394u << 16) | (0x821u << 2);
    private const uint ExecuteModule = (41394u << 16) | (0x841u << 2);
    private SafeFileHandle? _device;
    private readonly TelemetryReading? _unavailable;

    internal IntelPackageTemperature()
    {
        string? unsupported = UnsupportedReason();
        if (unsupported is not null)
        {
            _unavailable = new(null, ReadingStatus.Unsupported, unsupported);
            return;
        }

        try
        {
            Open();
        }
        catch (Win32Exception error)
        {
            _device?.Dispose();
            _device = null;
            _unavailable = error.NativeErrorCode switch
            {
                2 or 3 => new(null, ReadingStatus.DriverMissing, "PawnIO is not installed/running. Install the signed driver from https://pawnio.eu, then retry."),
                5 => new(null, ReadingStatus.ElevationRequired, "PawnIO denied access. Relaunch this sample as administrator to read CPU package temperature."),
                _ => new(null, ReadingStatus.Error, $"Temperature initialization failed ({error.NativeErrorCode}): {error.Message}")
            };
        }
        catch (FileNotFoundException error)
        {
            _device?.Dispose();
            _device = null;
            _unavailable = new(null, ReadingStatus.ModuleMissing,
                $"The signed IntelMSR.bin module is missing. Run eng\\Get-CpuMonitorSensorModule.ps1 and republish. {error.Message}");
        }
        catch (IOException error)
        {
            _device?.Dispose();
            _device = null;
            _unavailable = new(null, ReadingStatus.Error, $"Temperature module initialization failed: {error.Message}");
        }
        catch (UnauthorizedAccessException error)
        {
            _device?.Dispose();
            _device = null;
            _unavailable = new(null, ReadingStatus.Error, $"Temperature module access failed: {error.Message}");
        }
    }

    internal TelemetryReading Read()
    {
        ObjectDisposedException.ThrowIf(Disposed, this);
        if (_unavailable is { } unavailable)
        {
            return unavailable;
        }

        try
        {
            return ReadPackage();
        }
        catch (Win32Exception error)
        {
            return new(null, ReadingStatus.Error, $"Package temperature read failed ({error.NativeErrorCode}): {error.Message}");
        }
        catch (InvalidDataException error)
        {
            return new(null, ReadingStatus.Error, error.Message);
        }
    }

    internal static TelemetryReading Decode(ulong target, ulong status)
    {
        int junctionMaximum = (int)((target >> 16) & 0xFF);
        if (junctionMaximum == 0)
        {
            return new(null, ReadingStatus.Unsupported, "IA32_TEMPERATURE_TARGET did not report TjMax; no assumed temperature is substituted.");
        }

        if ((status & (1UL << 31)) == 0)
        {
            return new(null, ReadingStatus.Error, "IA32_PACKAGE_THERM_STATUS marked its digital temperature reading invalid.");
        }

        int distance = (int)((status >> 16) & 0x7F);
        return new(junctionMaximum - distance, ReadingStatus.Available,
            $"Intel CPU package on logical processor 0: TjMax {junctionMaximum} C minus digital readout {distance} C; signed PawnIO IntelMSR module.");
    }

    internal static string? UnsupportedReason()
    {
        if (!X86Base.IsSupported)
        {
            return "This package-temperature provider requires an x86/x64 Intel processor.";
        }

        var vendor = X86Base.CpuId(0, 0);
        if (vendor.Ebx != 0x756E6547 || vendor.Edx != 0x49656E69 || vendor.Ecx != 0x6C65746E)
        {
            return "The native package-temperature provider currently supports Intel CPUs only; utilization remains available.";
        }

        if (vendor.Eax < 6 || (X86Base.CpuId(6, 0).Eax & (1 << 6)) == 0)
        {
            return "This Intel processor does not advertise package thermal management in CPUID leaf 6.";
        }

        return null;
    }

    internal static string CpuName()
    {
        if (!X86Base.IsSupported || (uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax < 0x80000004)
        {
            return "CPU brand information unavailable";
        }

        Span<byte> name = stackalloc byte[48];
        for (int i = 0; i < 3; i++)
        {
            var data = X86Base.CpuId(unchecked((int)(0x80000002u + i)), 0);
            BinaryPrimitives.WriteInt32LittleEndian(name[(i * 16)..], data.Eax);
            BinaryPrimitives.WriteInt32LittleEndian(name[((i * 16) + 4)..], data.Ebx);
            BinaryPrimitives.WriteInt32LittleEndian(name[((i * 16) + 8)..], data.Ecx);
            BinaryPrimitives.WriteInt32LittleEndian(name[((i * 16) + 12)..], data.Edx);
        }

        return Encoding.ASCII.GetString(name).Trim('\0', ' ');
    }

    internal static void EncodeRead(uint register, Span<byte> request)
    {
        if (register is not (TemperatureTarget or PackageThermalStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(register), "Only the two read-only temperature registers are permitted.");
        }

        if (request.Length != 40)
        {
            throw new ArgumentException("PawnIO reads require 32 name bytes and one 64-bit input cell.", nameof(request));
        }

        request.Clear();
        "ioctl_read_msr"u8.CopyTo(request);
        BinaryPrimitives.WriteUInt64LittleEndian(request[32..], register);
    }

    /// <summary>
    ///  Reads the signed module, throwing <see cref="IOException"/> if its size can't be right.
    /// </summary>
    internal static byte[] ReadModule(string path)
    {
        using FileStream stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 1024 * 1024)
        {
            throw new IOException("The signed temperature module must be nonempty and at most 1 MiB.");
        }

        byte[] binary = new byte[checked((int)stream.Length)];
        stream.ReadExactly(binary);
        return binary;
    }

    private unsafe void Open()
    {
        HANDLE device = PInvoke.CreateFile(@"\\?\GLOBALROOT\Device\PawnIO", 3,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE, null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);
        if (device == HANDLE.INVALID_HANDLE_VALUE)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        _device = new SafeFileHandle((nint)device.Value, ownsHandle: true);
        byte[] binary = ReadModule(Path.Join(AppContext.BaseDirectory, "IntelMSR.bin"));
        uint returned;
        fixed (byte* bytes = binary)
        {
            if (!PInvoke.DeviceIoControl(device, LoadModule, bytes, checked((uint)binary.Length), null, 0, &returned, null))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    private unsafe TelemetryReading ReadPackage()
    {
        ObjectDisposedException.ThrowIf(_device is null || _device.IsClosed, this);
        GROUP_AFFINITY affinity = new() { Group = 0, Mask = 1 };
        GROUP_AFFINITY previous;
        if (!PInvoke.SetThreadGroupAffinity(PInvoke.GetCurrentThread(), &affinity, &previous))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        try
        {
            return Decode(ReadRegister(TemperatureTarget), ReadRegister(PackageThermalStatus));
        }
        finally
        {
            if (!PInvoke.SetThreadGroupAffinity(PInvoke.GetCurrentThread(), &previous, null))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    private unsafe ulong ReadRegister(uint register)
    {
        Span<byte> request = stackalloc byte[40];
        EncodeRead(register, request);
        ulong value = 0;
        uint returned;
        fixed (byte* bytes = request)
        {
            HANDLE device = new((void*)_device!.DangerousGetHandle());
            if (!PInvoke.DeviceIoControl(device, ExecuteModule, bytes, 40, &value, sizeof(ulong), &returned, null))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }

        GC.KeepAlive(_device);
        if (returned != sizeof(ulong))
        {
            throw new InvalidDataException($"PawnIO returned {returned} bytes instead of one 64-bit temperature cell.");
        }

        return value;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _device?.Dispose();
        }
    }
}
