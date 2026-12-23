// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using CpuMonitorSample;

namespace Windows.Controls;

[TestClass]
public class CpuMonitorSampleTests
{
    [TestMethod]
    public void CpuUtilization_AccountsForIdleInsideKernelTime()
    {
        TelemetryReading result = CpuUtilization.Calculate(new(200, 300, 100), new(250, 400, 200));
        result.Status.Should().Be(ReadingStatus.Available);
        result.Value.Should().Be(75);
        CpuUtilization.Calculate(new(0, 0, 0), new(100, 100, 0)).Value.Should().Be(0);
        CpuUtilization.Calculate(new(0, 0, 0), new(0, 100, 0)).Value.Should().Be(100);
    }

    [TestMethod]
    public void InvalidCounterIntervals_AreExplicitErrorsNotZeroUtilization()
    {
        CpuUtilization.Calculate(new(100, 100, 100), new(99, 200, 200)).Status.Should().Be(ReadingStatus.Error);
        CpuUtilization.Calculate(new(100, 100, 100), new(100, 100, 100)).Value.Should().BeNull();
        CpuUtilization.Calculate(new(0, 0, 0), new(100, 50, 0)).Status.Should().Be(ReadingStatus.Error);
    }

    [TestMethod]
    public void PackageTemperature_UsesTjMaxMinusDigitalReadout()
    {
        TelemetryReading reading = IntelPackageTemperature.Decode(110UL << 16, (1UL << 31) | (30UL << 16));
        reading.Status.Should().Be(ReadingStatus.Available);
        reading.Value.Should().Be(80);
        reading.Detail.Should().Contain("CPU package").And.Contain("TjMax 110");
    }

    [TestMethod]
    public void TemperatureDecoder_DoesNotInventValuesForInvalidStatusOrMissingTjMax()
    {
        IntelPackageTemperature.Decode(100UL << 16, 20UL << 16).Value.Should().BeNull();
        IntelPackageTemperature.Decode(0, 1UL << 31).Status.Should().Be(ReadingStatus.Unsupported);
        IntelPackageTemperature.Decode(100UL << 16, (1UL << 31) | (100UL << 16)).Value.Should().Be(0);
        IntelPackageTemperature.Decode(100UL << 16, (1UL << 31) | (127UL << 16)).Value.Should().Be(-27);
    }

    [TestMethod]
    public void MsrRequest_HasTerminatedFixedNameAndExactlyOneInputCell()
    {
        byte[] buffer = Enumerable.Repeat((byte)0xFF, 40).ToArray();
        IntelPackageTemperature.EncodeRead(IntelPackageTemperature.PackageThermalStatus, buffer);
        buffer.AsSpan(0, 15).SequenceEqual("ioctl_read_msr\0"u8).Should().BeTrue();
        buffer.AsSpan(15, 17).ToArray().Should().OnlyContain(value => value == 0);
        BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(32)).Should().Be(0x1B1);
        Action unknown = () => IntelPackageTemperature.EncodeRead(0x150, buffer);
        unknown.Should().Throw<ArgumentOutOfRangeException>();
        Action shortBuffer = () => IntelPackageTemperature.EncodeRead(0x1B1, new byte[39]);
        shortBuffer.Should().Throw<ArgumentException>();
        Action longBuffer = () => IntelPackageTemperature.EncodeRead(0x1B1, new byte[41]);
        longBuffer.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void SensorModule_WithImpossibleSize_ThrowsTheHandledExceptionType()
    {
        string path = Path.GetTempFileName();
        try
        {
            Action read = () => IntelPackageTemperature.ReadModule(path);
            read.Should().Throw<IOException>().WithMessage("*nonempty*");
            File.WriteAllBytes(path, new byte[(1024 * 1024) + 1]);
            read.Should().Throw<IOException>().WithMessage("*nonempty*");
            File.WriteAllBytes(path, [1, 2, 3]);
            IntelPackageTemperature.ReadModule(path).Should().Equal(1, 2, 3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void RelaunchArguments_PreserveDisplaySettingsWithoutDiagnosticOutputPaths()
    {
        string pipe = "ThirtyTwo.CpuMonitor." + new string('A', 64);
        SampleOptions settings = new(SampleMode.Stacked, ApplicationColorMode.Dark, "fr-FR",
            CustomColors: true, Paused: true, Report: @"C:\never-forward-this.json");
        SampleOptions parsed = SampleOptions.Parse(settings.RelaunchArguments(pipe));
        parsed.Mode.Should().Be(settings.Mode);
        parsed.Theme.Should().Be(settings.Theme);
        parsed.Culture.Should().Be(settings.Culture);
        parsed.CustomColors.Should().BeTrue();
        parsed.Paused.Should().BeTrue();
        parsed.ReadyPipe.Should().Be(pipe);
        parsed.Report.Should().BeNull();
    }

    [TestMethod]
    public void InvalidCommandLines_AreRejected()
    {
        string[][] invalid =
        [
            ["--mode", "999"],
            ["--unknown"],
            ["--culture"],
            ["--culture", "xx-not-a-culture"],
            ["--probe"],
            ["--probe", "--smoke-test", "--report", "sample.json"],
            ["--ready-pipe", @"\\remote\pipe\other"],
            ["--run-seconds", "1", "--report", "sample.json"],
            ["--run-seconds", "61", "--report", "sample.json"]
        ];
        foreach (string[] arguments in invalid)
        {
            Action parse = () => SampleOptions.Parse(arguments);
            parse.Should().Throw<ArgumentException>();
        }
    }

    [TestMethod]
    public void ValidationDatasets_HaveExpectedShapesAndExplicitSyntheticStatus()
    {
        foreach (SampleMode mode in Enum.GetValues<SampleMode>().Where(mode => mode != SampleMode.Live))
        {
            var frames = ValidationData.Create(mode, comparison: false);
            frames.Length.Should().Be(120);
            frames.All(frame => (frame.Timestamp is null) == (mode == SampleMode.StaticSamples)).Should().BeTrue();
            int expected = mode is SampleMode.MultiSeries or SampleMode.Stacked ? 3
                : mode is SampleMode.Logarithmic or SampleMode.Missing ? 2 : 1;
            frames.All(frame => frame.Values.Length == expected).Should().BeTrue();
        }

        TelemetrySnapshot synthetic = ValidationData.Synthetic(0, ValidationData.Origin);
        synthetic.Temperature.Status.Should().Be(ReadingStatus.Synthetic);
        synthetic.Temperature.Detail.Should().Contain("not a sensor");
    }

    [TestMethod]
    public void UacCancellationAndLaunchFailure_DoNotReportReplacementReady()
    {
        ProcessStartInfo start = new("not-launched.exe");
        RelaunchResult? canceled = ElevationRelay.TryStart(start, _ => throw new Win32Exception(1223), out Process? child);
        canceled!.Ready.Should().BeFalse();
        canceled.Message.Should().Contain("canceled");
        child.Should().BeNull();
        RelaunchResult? failed = ElevationRelay.TryStart(start, _ => throw new Win32Exception(2), out child);
        failed!.Ready.Should().BeFalse();
        failed.Message.Should().Contain("failed");
        child.Should().BeNull();
        ElevationRelay.TryStart(start, _ => null, out child)!.Ready.Should().BeFalse();
    }
}
