// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Keeps non-activating hover feedback inside the relevant monitor work area.
/// </summary>
internal static class GraphHoverPlacement
{
    /// <summary>
    ///  Prefers below/right of the pointer, moving above or inward when necessary.
    /// </summary>
    /// <param name="anchor">The pointer position in screen pixels.</param>
    /// <param name="desired">The positive requested popup size in pixels.</param>
    /// <param name="workArea">The positive monitor work area in pixels.</param>
    /// <param name="gap">The nonnegative pointer clearance in pixels.</param>
    /// <returns>Bounds wholly within the work area.</returns>
    internal static Rectangle Place(Point anchor, Size desired, Rectangle workArea, int gap)
    {
        long right = (long)workArea.X + workArea.Width;
        long bottom = (long)workArea.Y + workArea.Height;
        if (desired.Width <= 0 || desired.Height <= 0 || workArea.Width <= 0 || workArea.Height <= 0
            || right > int.MaxValue || bottom > int.MaxValue || gap < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workArea));
        }

        int width = Math.Min(desired.Width, workArea.Width);
        int height = Math.Min(desired.Height, workArea.Height);
        long x = Math.Clamp((long)anchor.X + gap, workArea.Left, right - width);
        long below = (long)anchor.Y + gap;
        long y = below + height <= bottom ? below : (long)anchor.Y - gap - height;
        y = Math.Clamp(y, workArea.Top, bottom - height);
        return new(checked((int)x), checked((int)y), width, height);
    }
}
