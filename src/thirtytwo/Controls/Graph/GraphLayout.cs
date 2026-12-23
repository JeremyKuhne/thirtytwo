// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Contains measured annotation bands, the remaining plot, and shared major ticks.
/// </summary>
/// <param name="Plot">The device-pixel-aligned plot rectangle in DIPs.</param>
/// <param name="Annotations">Nonoverlapping visible annotation boxes.</param>
/// <param name="Ticks">Resolved vertical major ticks.</param>
internal sealed record GraphLayout(RectangleF Plot, IReadOnlyList<GraphAnnotation> Annotations, GraphTick[] Ticks);
