// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;

namespace Windows;

/// <summary>
///  Shares raw-value formatting between annotations and pointer inspection.
/// </summary>
internal static class GraphFormatting
{
    /// <summary>
    ///  Formats a series value without replacing missing or logarithmic-domain-invalid values.
    /// </summary>
    /// <param name="options">The status text and scale settings.</param>
    /// <param name="series">The unit and value formatting settings.</param>
    /// <param name="value">The raw newest or hovered value.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>Display text with explicit missing/domain status.</returns>
    internal static string Value(GraphOptions options, GraphSeriesOptions series, double? value, CultureInfo culture)
    {
        if (value is not { } number)
        {
            return options.UnavailableText;
        }

        string text = series.ValueFormatter is { } formatter
            ? RequireText(formatter(number, culture))
            : WithUnit(number.ToString(series.ValueFormat, culture), series.Unit);
        return options.Scale == GraphScale.Logarithmic && number <= 0
            ? $"{text} ({options.LogDomainText})"
            : text;
    }

    /// <summary>
    ///  Formats a shared-axis value independently of per-series formatting.
    /// </summary>
    /// <param name="options">Axis formatting settings.</param>
    /// <param name="value">The raw tick or range bound.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>The complete axis label.</returns>
    internal static string Axis(GraphOptions options, double value, CultureInfo culture)
        => options.AxisValueFormatter is { } formatter
            ? RequireText(formatter(value, culture))
            : WithUnit(value.ToString(options.AxisValueFormat, culture), options.AxisUnit);

    /// <summary>
    ///  Formats elapsed time for a time-axis endpoint.
    /// </summary>
    /// <param name="options">The optional elapsed-time formatter.</param>
    /// <param name="elapsed">The distance from the newest instant.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>The complete endpoint label.</returns>
    internal static string Elapsed(GraphOptions options, TimeSpan elapsed, CultureInfo culture)
        => options.ElapsedTimeFormatter is { } formatter
            ? RequireText(formatter(elapsed, culture))
            : $"{elapsed.TotalSeconds.ToString("0.##", culture)} s";

    /// <summary>
    ///  Formats a logical sample index, including virtual negative indices at a partial viewport's left edge.
    /// </summary>
    /// <param name="options">The optional index formatter.</param>
    /// <param name="index">The logical sample index.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>The complete index label.</returns>
    internal static string Index(GraphOptions options, long index, CultureInfo culture)
        => options.SampleIndexFormatter is { } formatter
            ? RequireText(formatter(index, culture))
            : index.ToString(culture);

    /// <summary>
    ///  Formats an actual raw frame's position using the selected time zone or sample index.
    /// </summary>
    /// <param name="history">The retained data and display settings.</param>
    /// <param name="frame">The actual retained frame index.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>The hover position label.</returns>
    internal static string Position(GraphHistory history, int frame, CultureInfo culture)
    {
        GraphOptions options = history.Options;
        if (options.HorizontalMode == GraphHorizontalMode.Samples)
        {
            return Index(options, history.GetSampleIndex(frame), culture);
        }

        DateTimeOffset instant = TimeZoneInfo.ConvertTime(
            history.GetTimestamp(frame)!.Value, options.TimeZone ?? TimeZoneInfo.Local);
        return options.TimestampFormatter is { } formatter
            ? RequireText(formatter(instant, culture))
            : instant.ToString(options.TimestampFormat, culture);
    }

    /// <summary>
    ///  Builds hover lines from real retained values, including individual values and a stack total in the axis format.
    /// </summary>
    /// <param name="history">The retained history.</param>
    /// <param name="series">Series settings in data order.</param>
    /// <param name="frame">The actual retained frame index.</param>
    /// <param name="culture">The captured formatting culture.</param>
    /// <returns>The position, series values, and optional total.</returns>
    internal static string[] Hover(GraphHistory history, ReadOnlySpan<GraphSeriesOptions> series, int frame, CultureInfo culture)
    {
        List<string> lines = [Position(history, frame, culture)];
        ReadOnlySpan<double?> values = history.GetValues(frame);
        double total = 0;
        bool missing = false;
        for (int i = 0; i < series.Length; i++)
        {
            lines.Add($"{Name(series[i])}: {Value(history.Options, series[i], values[i], culture)}");
            missing |= values[i] is null;
            if (history.Options.PlotMode == GraphPlotMode.Stacked)
            {
                total += values[i].GetValueOrDefault();
            }
        }

        if (history.Options.PlotMode == GraphPlotMode.Stacked)
        {
            lines.Add($"{history.Options.TotalText}: {(missing ? history.Options.UnavailableText : Axis(history.Options, total, culture))}");
        }

        return lines.ToArray();
    }

    /// <summary>
    ///  Resolves an unnamed series to its stable key rather than producing an empty legend entry.
    /// </summary>
    /// <param name="series">The display name and identity.</param>
    /// <returns>A nonempty display name.</returns>
    internal static string Name(GraphSeriesOptions series) => series.Name.Length == 0 ? series.Key : series.Name;

    private static string WithUnit(string text, string unit) => unit.Length == 0 ? text : $"{text} {unit}";

    private static string RequireText(string? text)
        => text ?? throw new InvalidOperationException("Graph formatters must return non-null text.");
}
