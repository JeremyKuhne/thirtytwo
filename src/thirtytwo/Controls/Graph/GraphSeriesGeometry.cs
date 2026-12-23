// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Contains clipped line figures and closed area figures in DIPs for one series.
/// </summary>
/// <param name="Lines">Open figures, split at missing data and invisible segments.</param>
/// <param name="Areas">
///  Closed figures, split at missing data. The first half is the top edge from left to right; the second half is the
///  baseline from right to left, with one point at the same horizontal position for each top point.
/// </param>
internal sealed record GraphSeriesGeometry(IReadOnlyList<PointF[]> Lines, IReadOnlyList<PointF[]> Areas);
