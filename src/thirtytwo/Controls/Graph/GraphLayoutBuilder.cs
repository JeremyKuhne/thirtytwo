// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;

namespace Windows;

/// <summary>
///  Allocates optional annotation bands without sacrificing the plot at small sizes.
/// </summary>
internal static class GraphLayoutBuilder
{
    /// <summary>
    ///  Measures and elides annotations using the same formatting contract as hover inspection.
    /// </summary>
    /// <param name="history">The retained data and settings.</param>
    /// <param name="series">The aligned series settings.</param>
    /// <param name="bounds">The drawable client rectangle in DIPs.</param>
    /// <param name="range">The resolved finite vertical range.</param>
    /// <param name="hasData">Whether the viewport contains plottable data.</param>
    /// <param name="lineHeight">The measured positive line height in DIPs.</param>
    /// <param name="pixelScale">The positive physical pixels per DIP.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <param name="measure">A finite single-line text measurer.</param>
    /// <returns>The remaining plot, visible annotation boxes, and ticks.</returns>
    internal static GraphLayout Build(
        GraphHistory history,
        ReadOnlySpan<GraphSeriesOptions> series,
        RectangleF bounds,
        GraphRange range,
        bool hasData,
        float lineHeight,
        float pixelScale,
        CultureInfo culture,
        Func<string, SizeF> measure)
    {
        if (!float.IsFinite(lineHeight) || lineHeight <= 0 || !float.IsFinite(pixelScale) || pixelScale <= 0
            || !float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y)
            || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height)
            || !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom)
            || bounds.Width < 0 || bounds.Height < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds));
        }

        GraphOptions options = history.Options;
        List<GraphAnnotation> annotations = [];
        float band = lineHeight + 4;
        float minimumPlot = Math.Max(16, 2 * lineHeight);
        float top = bounds.Top;
        float bottom = bounds.Bottom;
        if (options.Title.Length > 0 && bottom - top >= minimumPlot + band)
        {
            Add(options.Title, new(bounds.Left, top, bounds.Width, lineHeight));
            top += band;
        }

        if ((options.AxisTitle.Length > 0 || options.ShowRangeLabels) && bottom - top >= minimumPlot + band)
        {
            string rangeText = options.ShowRangeLabels
                ? $"{GraphFormatting.Axis(options, range.Minimum, culture)} - {GraphFormatting.Axis(options, range.Maximum, culture)}"
                : string.Empty;
            float rangeWidth = Math.Min(measure(rangeText).Width, options.AxisTitle.Length > 0 ? bounds.Width / 2 : bounds.Width);
            if (options.AxisTitle.Length > 0)
            {
                Add(options.AxisTitle, new(bounds.Left, top, Math.Max(0, bounds.Width - rangeWidth - 4), lineHeight));
            }

            Add(rangeText, new(bounds.Right - rangeWidth, top, rangeWidth, lineHeight));
            top += band;
        }

        bool horizontal = options.ShowHorizontalLabels && bottom - top >= minimumPlot + band;
        if (horizontal)
        {
            bottom -= band;
        }

        int rows = options.ShowLegend || options.ShowCurrentValues
            ? Math.Min(series.Length, (int)Math.Max(0, Math.Floor((bottom - top - minimumPlot) / band)))
            : 0;
        bottom -= rows * band;
        GraphTick[] ticks = GraphTicks.Create(range, options.Scale, Math.Max(1, (int)((bottom - top) / 40)));
        float gutter = 0;
        string[] tickText = [];
        if (options.ShowTickLabels)
        {
            tickText = ticks.Select(tick => GraphFormatting.Axis(options, tick.Value, culture)).ToArray();
            gutter = tickText.Max(text => measure(text).Width) + 6;
            if (bounds.Width - gutter < 32)
            {
                gutter = 0;
            }
        }

        float left = SnapMinimum(bounds.Left + gutter, pixelScale);
        float right = SnapMaximum(bounds.Right, pixelScale);
        top = SnapMinimum(top, pixelScale);
        bottom = SnapMaximum(bottom, pixelScale);
        RectangleF plot = new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        if (gutter > 0 && plot.Height >= lineHeight)
        {
            float previousTop = float.PositiveInfinity;

            // Rounding can put this slightly above the plot when a label only just fits.
            float lowest = Math.Max(plot.Top, plot.Bottom - lineHeight);
            for (int i = 0; i < ticks.Length; i++)
            {
                float y = Math.Clamp(plot.Bottom - ((float)ticks[i].Position * plot.Height) - (lineHeight / 2),
                    plot.Top, lowest);
                if (y + lineHeight + 2 <= previousTop)
                {
                    Add(tickText[i], new(bounds.Left, y, Math.Max(0, gutter - 6), lineHeight));
                    previousTop = y;
                }
            }
        }

        if (horizontal && plot.Width > 0)
        {
            string first;
            string last;
            if (options.HorizontalMode == GraphHorizontalMode.Time)
            {
                first = GraphFormatting.Elapsed(options, options.VisibleDuration, culture);
                last = GraphFormatting.Elapsed(options, TimeSpan.Zero, culture);
            }
            else
            {
                long newest = history.Count == 0 ? 0 : history.GetSampleIndex(history.Count - 1);
                first = GraphFormatting.Index(options, newest - (options.VisibleSampleCount - 1), culture);
                last = GraphFormatting.Index(options, newest, culture);
            }

            float width = Math.Max(0, (plot.Width - 4) / 2);
            Add(first, new(plot.Left, plot.Bottom + 4, width, lineHeight));
            float lastWidth = Math.Min(width, measure(last).Width);
            Add(last, new(plot.Right - lastWidth, plot.Bottom + 4, lastWidth, lineHeight));
        }

        float footer = plot.Bottom + (horizontal ? band : 0) + 4;
        for (int i = 0; i < rows; i++)
        {
            string text;
            bool omitted = i == rows - 1 && rows < series.Length;
            if (omitted)
            {
                text = $"... ({(series.Length - rows + 1).ToString(culture)})";
            }
            else
            {
                text = GraphFormatting.Name(series[i]);
                if (options.ShowCurrentValues)
                {
                    double? value = history.Count == 0 ? null : history.GetValues(history.Count - 1)[i];
                    text += $": {GraphFormatting.Value(options, series[i], value, culture)}";
                }
            }

            float marker = options.ShowLegend && !omitted ? 18 : 0;
            Add(text, new(bounds.Left + marker, footer + (i * band), Math.Max(0, bounds.Width - marker), lineHeight),
                marker > 0 ? i : -1);
        }

        if (!hasData && options.NoDataText.Length > 0 && plot.Width > 0 && plot.Height >= lineHeight)
        {
            string text = Elide(options.NoDataText, plot.Width, measure);
            float width = Math.Min(plot.Width, measure(text).Width);
            Add(text, new(plot.Left + ((plot.Width - width) / 2), plot.Top + ((plot.Height - lineHeight) / 2), width, lineHeight));
        }

        return new(plot, annotations, ticks);

        void Add(string text, RectangleF box, int seriesIndex = -1)
        {
            string visible = Elide(text, box.Width, measure);
            if (visible.Length > 0)
            {
                annotations.Add(new(visible, box, seriesIndex));
            }
        }
    }

    /// <summary>
    ///  Elides a line at Unicode text-element boundaries rather than splitting surrogate pairs or combining marks.
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <param name="width">The finite nonnegative available width.</param>
    /// <param name="measure">The text measurer.</param>
    /// <returns>The original, an elided version, or empty text when even the marker does not fit.</returns>
    internal static string Elide(string text, float width, Func<string, SizeF> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!float.IsFinite(width) || width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (text.Length == 0 || measure(text).Width <= width)
        {
            return text;
        }

        if (measure("...").Width > width)
        {
            return string.Empty;
        }

        int[] elements = StringInfo.ParseCombiningCharacters(text);
        int low = 0;
        int high = elements.Length;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            int end = middle == elements.Length ? text.Length : elements[middle];
            if (measure(text[..end] + "...").Width <= width)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return text[..(low == elements.Length ? text.Length : elements[low])] + "...";
    }

    private static float SnapMinimum(float value, float scale) => (MathF.Ceiling((value * scale) - 0.5f) + 0.5f) / scale;

    private static float SnapMaximum(float value, float scale) => (MathF.Floor((value * scale) - 0.5f) + 0.5f) / scale;
}
