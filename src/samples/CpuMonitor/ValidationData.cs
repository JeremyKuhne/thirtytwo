// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Windows;

namespace CpuMonitorSample;

internal static class ValidationData
{
    internal static DateTimeOffset Origin { get; } = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    internal static GraphFrame[] Create(SampleMode mode, bool comparison)
    {
        List<GraphFrame> frames = [];
        for (int i = 0; i < 120; i++)
        {
            double wave = Wave(i);
            double?[] values = mode switch
            {
                SampleMode.MultiSeries => [wave, 100 - wave, (i % 23) * 3],
                SampleMode.Stacked => [wave * 0.4, (100 - wave) * 0.3, (i % 11) * 2],
                SampleMode.Logarithmic => [Math.Pow(10, (i % 60) / 15d), comparison ? (i % 17 == 0 ? 0 : 20) : 1 + (i % 20)],
                SampleMode.Missing => [i % 13 is 0 or 1 ? null : wave, i % 19 == 0 ? null : 100 - wave],
                _ => [comparison ? 40 + (wave * 0.4) : wave]
            };
            DateTimeOffset? timestamp = mode == SampleMode.StaticSamples ? null : Origin.AddSeconds(i);
            frames.Add(new(timestamp, values));
        }

        return frames.ToArray();
    }

    internal static double Wave(long index)
        => 30 + (20 * Math.Sin(index * 0.17)) + (index % 31 == 0 ? 45 : 0);

    internal static TelemetrySnapshot Synthetic(long index, DateTimeOffset timestamp)
        => new(timestamp, new(Wave(index), ReadingStatus.Synthetic, "Deterministic synthetic utilization; not a CPU measurement."),
            new(45 + (Wave(index) * 0.3), ReadingStatus.Synthetic, "Deterministic synthetic temperature; not a sensor reading."));
}
