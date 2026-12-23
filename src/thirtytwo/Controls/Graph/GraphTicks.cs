// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Calculates bounded finite major ticks for linear and logarithmic axes.
/// </summary>
internal static class GraphTicks
{
    /// <summary>
    ///  Creates major ticks including endpoints without unbounded floating-point increment loops.
    /// </summary>
    /// <param name="range">Resolved finite fixed bounds.</param>
    /// <param name="scale">The vertical transformation.</param>
    /// <param name="desiredIntervals">The positive target interval count.</param>
    /// <returns>Sorted unique ticks in the resolved range.</returns>
    internal static GraphTick[] Create(GraphRange range, GraphScale scale, int desiredIntervals)
    {
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(desiredIntervals);
        range.Validate(scale);
        if (range.IsAutomatic)
        {
            throw new ArgumentException("Ticks require resolved bounds.", nameof(range));
        }

        List<GraphTick> ticks = [new(range.Minimum, 0)];
        if (scale == GraphScale.Logarithmic)
        {
            int first = (int)Math.Floor(Math.Log10(range.Minimum));
            int last = (int)Math.Ceiling(Math.Log10(range.Maximum));
            int stride = Math.Max(1, (int)Math.Ceiling((last - first) / (double)desiredIntervals));
            for (int exponent = first; exponent <= last; exponent += stride)
            {
                Add(Math.Pow(10, exponent));
            }
        }
        else
        {
            double target = (range.Maximum / desiredIntervals) - (range.Minimum / desiredIntervals);
            if (double.IsFinite(target) && target > 0)
            {
                double step = GraphMapping.RoundMagnitude(target);
                double first = Math.Ceiling(range.Minimum / step);
                for (int i = 0; i < desiredIntervals; i++)
                {
                    Add((first + i) * step);
                }
            }
            else if (range.Minimum < 0 && range.Maximum > 0)
            {
                Add(0);
            }
        }

        ticks.Add(new(range.Maximum, 1));
        return ticks.ToArray();

        void Add(double value)
        {
            if (double.IsFinite(value) && value > ticks[^1].Value && value < range.Maximum)
            {
                ticks.Add(new(value, GraphMapping.NormalizeValue(value, range, scale)));
            }
        }
    }
}
