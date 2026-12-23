// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Windows;

namespace thirtytwo.perf;

/// <summary>
///  Creates repeatable frames for a scenario.
/// </summary>
/// <param name="scenario">The workload that the frames are for.</param>
/// <param name="seed">The seed for scenarios with random values.</param>
internal sealed class GraphFrameSource(GraphRefreshScenario scenario, int seed)
{
    private readonly Random _random = new(seed);
    private readonly long _frameTicks = TimeSpan.TicksPerSecond / scenario.FramesPerSecond;
    private long _next;

    /// <summary>
    ///  Creates enough frames to fill the scenario's history.
    /// </summary>
    internal GraphFrame[] CreateHistory() => CreateFrames((int)(scenario.History.Ticks / _frameTicks));

    /// <summary>
    ///  Creates the next <paramref name="count"/> frames.
    /// </summary>
    internal GraphFrame[] CreateFrames(int count)
    {
        GraphFrame[] frames = new GraphFrame[count];
        for (int i = 0; i < count; i++, _next++)
        {
            double?[] values = new double?[scenario.Series];
            for (int series = 0; series < values.Length; series++)
            {
                // One period spans about a quarter of the viewport.
                double phase = _next * _frameTicks * 8 * Math.PI / scenario.Visible.Ticks;
                values[series] = scenario.Missing && (_next + (series * 7)) % 50 == 0
                    ? null
                    : series + (scenario.Noise ? _random.NextDouble() * 10 : 6 + (5 * Math.Sin(phase + series)));
            }

            frames[i] = new(DateTimeOffset.UnixEpoch.AddTicks(_next * _frameTicks), values);
        }

        return frames;
    }
}
