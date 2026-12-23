// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.System.WinRT;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CpuMonitorSample;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        SampleOptions? options = null;
        try
        {
            options = SampleOptions.Parse(arguments);
            if (options.Probe)
            {
                Probe(options);
            }
            else if (options.SmokeTest)
            {
                SmokeTest(options);
            }
            else
            {
                Application.ColorMode = options.Theme;
                CpuMonitorWindow? main = null;
                Application.Run(() =>
                {
                    main = new(options);
                    main.ScheduleStart();
                    return main;
                });
                return main?.Failure is null ? 0 : 1;
            }

            return 0;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or COMException or TimeoutException)
        {
            if (options is { Probe: true } or { SmokeTest: true } or { RunSeconds: not null })
            {
                Console.Error.WriteLine(error);
            }
            else
            {
                Application.ShowTaskDialog(mainInstruction: "CPU Monitor startup failed", content: error.Message, title: "CPU Monitor");
            }

            return 1;
        }
    }

    private static void Probe(SampleOptions options)
    {
        CpuUtilization utilization = new();
        TelemetryReading baseline = utilization.Read();
        Thread.Sleep(1000);
        TelemetryReading measured = utilization.Read();
        using IntelPackageTemperature temperature = new();
        WriteReport(options.Report!, new(IntelPackageTemperature.CpuName(), Environment.OSVersion.VersionString,
            ElevationRelay.IsElevated(), [baseline, measured], temperature.Read(), [], false));
    }

    private static unsafe void SmokeTest(SampleOptions options)
    {
        PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_SINGLETHREADED).ThrowOnFailure();
        try
        {
            Application.ColorMode = options.Theme;
            using CpuMonitorWindow window = new(options with { Mode = SampleMode.StaticTime, ReadyPipe = null });
            string[] modes = window.SmokeValidation();
            using ComScope<IAccessible> accessible = new();
            Guid iid = IAccessible.IID_Guid;
            PInvoke.AccessibleObjectFromWindow(window.ValidationGraph.Handle, unchecked((uint)OBJECT_IDENTIFIER.OBJID_CLIENT),
                &iid, accessible).ThrowOnFailure();
            using BSTR name = default;
            accessible.Pointer->get_accName((VARIANT)(int)PInvoke.CHILDID_SELF, &name).ThrowOnFailure();
            string actualName = name.ToStringAndFree();
            if (string.IsNullOrEmpty(actualName))
            {
                throw new InvalidOperationException("The published graph did not expose its accessible name.");
            }

            WriteReport(options.Report!, new(IntelPackageTemperature.CpuName(), Environment.OSVersion.VersionString,
                ElevationRelay.IsElevated(), [], new(null, ReadingStatus.Synthetic,
                    "Smoke-test validation only; no live sensor source was opened."), modes, true));
        }
        finally
        {
            PInvoke.RoUninitialize();
        }
    }

    internal static void WriteReport(string path, DiagnosticReport report)
    {
        using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(output, report, DiagnosticJsonContext.Default.DiagnosticReport);
    }
}
