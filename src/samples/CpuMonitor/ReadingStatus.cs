// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace CpuMonitorSample;

internal enum ReadingStatus
{
    Available,
    Baseline,
    Unsupported,
    DriverMissing,
    ModuleMissing,
    ElevationRequired,
    Error,
    Synthetic
}
