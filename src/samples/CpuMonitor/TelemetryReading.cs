// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace CpuMonitorSample;

internal sealed record TelemetryReading(double? Value, ReadingStatus Status, string Detail);
