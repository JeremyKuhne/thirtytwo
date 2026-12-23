// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Maps retained raw data to viewports and finite vertical ranges.
/// </summary>
internal static class GraphMapping
{
    /// <summary>
    ///  Positions a frame relative to the newest frame without stretching partial history.
    /// </summary>
    /// <param name="history">The retained data and viewport settings.</param>
    /// <param name="frame">The retained frame index.</param>
    /// <returns>Zero at the left edge, one at the right edge, or a negative offscreen position.</returns>
    internal static double GetHorizontalPosition(GraphHistory history, int frame)
    {
        long delta = GetPosition(history, frame) - GetPosition(history, history.Count - 1);
        return 1 + (delta / GetVisibleSpan(history.Options));
    }

    /// <summary>
    ///  Gets a frame's exact horizontal position in UTC ticks or sample slots.
    /// </summary>
    /// <param name="history">The retained frames.</param>
    /// <param name="frame">The oldest-first retained index.</param>
    /// <returns>A value comparable only with other positions from the same history.</returns>
    internal static long GetPosition(GraphHistory history, int frame)
        => history.Options.HorizontalMode == GraphHorizontalMode.Samples
            ? history.GetSampleIndex(frame)
            : history.GetTimestamp(frame)!.Value.UtcTicks;

    /// <summary>
    ///  Gets the viewport width in the units returned by <see cref="GetPosition"/>.
    /// </summary>
    /// <param name="options">The validated graph settings.</param>
    /// <returns>A positive number of UTC ticks or sample slots.</returns>
    internal static double GetVisibleSpan(GraphOptions options)
        => options.HorizontalMode == GraphHorizontalMode.Samples
            ? options.VisibleSampleCount - 1
            : options.VisibleDuration.Ticks;

    /// <summary>
    ///  Locates the first frame on or to the right of the viewport's left edge.
    /// </summary>
    /// <param name="history">The ordered retained history.</param>
    /// <returns>A retained frame index, or the count when history is empty.</returns>
    internal static int GetFirstVisibleFrame(GraphHistory history)
    {
        int low = 0;
        int high = history.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (GetHorizontalPosition(history, middle) < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    ///  Resolves bounds from visible raw data and clipped boundary segments.
    /// </summary>
    /// <param name="history">The data, plot mode, and scale settings.</param>
    /// <param name="hasPlottableData">Whether the visible domain contains renderable values.</param>
    /// <returns>A finite fixed range, including the documented empty-domain bounds.</returns>
    internal static GraphRange ResolveRange(GraphHistory history, out bool hasPlottableData)
    {
        int first = GetFirstVisibleFrame(history);
        if (!history.Options.Range.IsAutomatic)
        {
            hasPlottableData = HasPlottableData(history, first);
            return history.Options.Range;
        }

        double minimum = double.PositiveInfinity;
        double maximum = double.NegativeInfinity;
        bool stacked = history.Options.PlotMode == GraphPlotMode.Stacked;
        bool logarithmic = history.Options.Scale == GraphScale.Logarithmic;
        int channels = stacked ? 1 : history.SeriesCount;
        for (int frame = first; frame < history.Count; frame++)
        {
            if (stacked)
            {
                if (TryGetValue(history, frame, 0, out double total))
                {
                    Include(total);
                }

                continue;
            }

            foreach (ref readonly double? item in history.GetValues(frame))
            {
                double value = item.GetValueOrDefault();
                if (item.HasValue && (!logarithmic || value > 0))
                {
                    Include(value);
                }
            }
        }

        if (first > 0 && first < history.Count && GetHorizontalPosition(history, first) > 0)
        {
            double left = GetHorizontalPosition(history, first - 1);
            double right = GetHorizontalPosition(history, first);
            double fraction = -left / (right - left);
            for (int channel = 0; channel < channels; channel++)
            {
                if (TryGetValue(history, first - 1, channel, out double before)
                    && TryGetValue(history, first, channel, out double after))
                {
                    double value = logarithmic
                        ? Math.Pow(10, ((1 - fraction) * Math.Log10(before)) + (fraction * Math.Log10(after)))
                        : ((1 - fraction) * before) + (fraction * after);
                    Include(Math.Clamp(value, Math.Min(before, after), Math.Max(before, after)));
                }
            }
        }

        hasPlottableData = minimum <= maximum;

        if (history.Options.Scale == GraphScale.Logarithmic)
        {
            return hasPlottableData ? GetLogarithmicRange(minimum, maximum) : new(1, 10);
        }

        if (!hasPlottableData || (minimum == 0 && maximum == 0))
        {
            return new(0, 1);
        }

        return new(
            minimum < 0 ? -RoundMagnitude(-minimum) : 0,
            maximum > 0 ? RoundMagnitude(maximum) : 0);

        void Include(double value)
        {
            // History rejects NaN, so plain comparisons avoid the cost of Math.Min and Math.Max on every retained value.
            if (value < minimum)
            {
                minimum = value;
            }

            if (value > maximum)
            {
                maximum = value;
            }
        }
    }

    private static bool HasPlottableData(GraphHistory history, int first)
    {
        int channels = history.Options.PlotMode == GraphPlotMode.Stacked ? 1 : history.SeriesCount;
        for (int frame = history.Count - 1; frame >= first; frame--)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                if (TryGetValue(history, frame, channel, out _))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///  Transforms a plottable value and clips it to resolved bounds without overflowing their difference.
    /// </summary>
    /// <param name="value">A finite value, positive for logarithmic scales.</param>
    /// <param name="range">Resolved finite fixed bounds.</param>
    /// <param name="scale">The vertical transformation.</param>
    /// <returns>A finite coordinate between zero and one.</returns>
    internal static double NormalizeValue(double value, GraphRange range, GraphScale scale)
    {
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        range.Validate(scale);
        if (range.IsAutomatic || !double.IsFinite(value) || (scale == GraphScale.Logarithmic && value <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Normalization requires a fixed range and a plottable value.");
        }

        if (value <= range.Minimum)
        {
            return 0;
        }

        if (value >= range.Maximum)
        {
            return 1;
        }

        if (scale == GraphScale.Logarithmic)
        {
            return LogRatio(value, range.Minimum) / LogRatio(range.Maximum, range.Minimum);
        }

        double difference = range.Maximum - range.Minimum;
        return double.IsFinite(difference)
            ? (value - range.Minimum) / difference
            : ((value / 2) - (range.Minimum / 2)) / ((range.Maximum / 2) - (range.Minimum / 2));
    }

    private static double LogRatio(double value, double minimum)
    {
        double relativeDifference = (value - minimum) / minimum;
        if (!double.IsFinite(relativeDifference))
        {
            return Math.Log(value) - Math.Log(minimum);
        }

        double sum = 1 + relativeDifference;
        // Recover the low bits lost when adding one to a very small relative difference.
        return Math.Log(sum) + ((relativeDifference - (sum - 1)) / sum);
    }

    /// <summary>
    ///  Transforms positive data to logarithmic coordinates without clipping it.
    /// </summary>
    /// <param name="value">A finite positive value.</param>
    /// <param name="range">Resolved positive fixed bounds.</param>
    /// <returns>A finite coordinate, possibly outside zero through one.</returns>
    internal static double TransformLogarithmicValue(double value, GraphRange range)
    {
        range.Validate(GraphScale.Logarithmic);
        if (range.IsAutomatic || !double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        double numerator = value >= range.Minimum
            ? LogRatio(value, range.Minimum)
            : -LogRatio(range.Minimum, value);
        return numerator / LogRatio(range.Maximum, range.Minimum);
    }

    private static bool TryGetValue(GraphHistory history, int frame, int channel, out double value)
    {
        ReadOnlySpan<double?> values = history.GetValues(frame);
        if (history.Options.PlotMode == GraphPlotMode.Stacked)
        {
            value = 0;
            foreach (double? item in values)
            {
                if (item is not { } number)
                {
                    return false;
                }

                value += number;
            }

            return true;
        }

        value = values[channel].GetValueOrDefault();
        return values[channel].HasValue && (history.Options.Scale != GraphScale.Logarithmic || value > 0);
    }

    /// <summary>
    ///  Rounds a positive finite magnitude outward to a representable 1/2/5 interval.
    /// </summary>
    /// <param name="value">The positive finite magnitude.</param>
    /// <returns>An enclosing magnitude, retaining the original at representability limits.</returns>
    internal static double RoundMagnitude(double value)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        if (power == 0)
        {
            return value;
        }

        double scaled = value / power;
        double multiplier = scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10;
        double rounded = multiplier * power;
        return double.IsFinite(rounded) ? Math.Max(value, rounded) : value;
    }

    /// <summary>
    ///  Finds the nearest actual visible frame without scanning dense raw history.
    /// </summary>
    /// <param name="history">The ordered retained history.</param>
    /// <param name="position">The normalized pointer position between zero and one.</param>
    /// <returns>
    ///  The nearest retained index, favoring the newer frame on a tie, or minus one for empty history.
    /// </returns>
    internal static int FindNearestVisibleFrame(GraphHistory history, double position)
    {
        if (!double.IsFinite(position) || position < 0 || position > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        int first = GetFirstVisibleFrame(history);
        if (first == history.Count)
        {
            return -1;
        }

        int low = first;
        int high = history.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (GetHorizontalPosition(history, middle) < position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low == first)
        {
            return first;
        }

        if (low == history.Count)
        {
            return low - 1;
        }

        return position - GetHorizontalPosition(history, low - 1) < GetHorizontalPosition(history, low) - position
            ? low - 1
            : low;
    }

    private static GraphRange GetLogarithmicRange(double minimum, double maximum)
    {
        double lower = Math.Pow(10, Math.Floor(Math.Log10(minimum)));
        double upper = Math.Pow(10, Math.Ceiling(Math.Log10(maximum)));
        if (lower > minimum)
        {
            lower /= 10;
        }

        if (upper < maximum)
        {
            upper *= 10;
        }

        lower = lower > 0 ? Math.Min(lower, minimum) : minimum;
        upper = double.IsFinite(upper) ? Math.Max(upper, maximum) : maximum;
        if (lower == upper)
        {
            double smaller = lower / 10;
            double larger = upper * 10;
            if (smaller > 0)
            {
                lower = smaller;
            }

            if (double.IsFinite(larger))
            {
                upper = larger;
            }
        }

        return new(lower, upper);
    }
}
