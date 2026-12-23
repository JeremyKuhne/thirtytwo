// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Windows;

namespace thirtytwo.perf;

/// <summary>
///  Describes one graph workload from the graph control specification.
/// </summary>
/// <param name="Name">The name shown in results and matched by the filter option.</param>
/// <param name="Controls">The number of graphs refreshed in each round.</param>
/// <param name="Series">The number of series in each graph.</param>
/// <param name="FramesPerSecond">The rate at which each graph receives frames.</param>
/// <param name="Visible">The visible duration.</param>
/// <param name="History">The retained duration.</param>
/// <param name="Budget">The specification's 95th percentile CPU budget in milliseconds.</param>
/// <param name="Mode">The plot mode.</param>
/// <param name="Scale">The vertical scale.</param>
/// <param name="Missing">Whether some values are missing.</param>
/// <param name="Noise">Whether values are independent random samples instead of smooth curves.</param>
internal sealed record GraphRefreshScenario(
    string Name,
    int Controls,
    int Series,
    int FramesPerSecond,
    TimeSpan Visible,
    TimeSpan History,
    double Budget,
    GraphPlotMode Mode = GraphPlotMode.Overlapping,
    GraphScale Scale = GraphScale.Linear,
    bool Missing = false,
    bool Noise = false);
