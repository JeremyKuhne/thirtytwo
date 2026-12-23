// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace CpuMonitorSample;

internal sealed record DiagnosticReport(
    string Cpu,
    string OperatingSystem,
    bool Elevated,
    TelemetryReading[] Utilization,
    TelemetryReading Temperature,
    string[] ValidationModes,
    bool AccessibilityVerified,
    int CollectedFrames = 0);
