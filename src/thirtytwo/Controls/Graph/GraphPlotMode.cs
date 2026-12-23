// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Specifies how a graph combines series.
/// </summary>
public enum GraphPlotMode
{
    /// <summary>
    ///  Draws series independently on the same axis.
    /// </summary>
    Overlapping,

    /// <summary>
    ///  Draws nonnegative series cumulatively, in series order.
    /// </summary>
    Stacked
}
