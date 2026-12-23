// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;

namespace Windows;

/// <summary>
///  Contains immutable graph history, axis, and plot appearance settings.
/// </summary>
public sealed record GraphOptions
{
    /// <summary>
    ///  Gets the horizontal positioning mode. Defaults to timestamps.
    /// </summary>
    public GraphHorizontalMode HorizontalMode { get; init; }

    /// <summary>
    ///  Gets the positive visible duration in time mode. Defaults to 60 seconds.
    /// </summary>
    public TimeSpan VisibleDuration { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    ///  Gets the number of visible sample slots, at least two. Defaults to 60.
    /// </summary>
    public int VisibleSampleCount { get; init; } = 60;

    /// <summary>
    ///  Gets the positive maximum number of retained frames. Defaults to 600.
    /// </summary>
    public int Capacity { get; init; } = 600;

    /// <summary>
    ///  Gets how series are combined. Defaults to overlapping.
    /// </summary>
    public GraphPlotMode PlotMode { get; init; }

    /// <summary>
    ///  Gets the vertical axis transformation. Defaults to linear.
    /// </summary>
    public GraphScale Scale { get; init; }

    /// <summary>
    ///  Gets the vertical bounds. Defaults to a fixed range from zero to 100.
    /// </summary>
    public GraphRange Range { get; init; } = new(0, 100);

    /// <summary>
    ///  Gets the decoration preset. Defaults to a full graph.
    /// </summary>
    public GraphPresentation Presentation { get; init; }

    /// <summary>
    ///  Gets an explicit grid visibility override, or null to follow the presentation preset.
    /// </summary>
    public bool? ShowGrid { get; init; }

    /// <summary>
    ///  Gets whether the plot border is visible.
    /// </summary>
    public bool ShowBorder { get; init; } = true;

    /// <summary>
    ///  Gets the whole control's background override, or an empty color to follow the application palette.
    /// </summary>
    public Color BackgroundColor { get; init; }

    /// <summary>
    ///  Gets the grid color override, or an empty color for a subdued theme-aware grid.
    /// </summary>
    public Color GridColor { get; init; }

    /// <summary>
    ///  Gets the border color override, or an empty color to follow the application palette.
    /// </summary>
    public Color BorderColor { get; init; }

    /// <summary>
    ///  Gets the optional title. Empty text consumes no layout space.
    /// </summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    ///  Gets the optional vertical-axis caption.
    /// </summary>
    public string AxisTitle { get; init; } = string.Empty;

    /// <summary>
    ///  Gets whether the vertical range is displayed above the plot.
    /// </summary>
    public bool ShowRangeLabels { get; init; }

    /// <summary>
    ///  Gets whether vertical tick labels are displayed beside the plot.
    /// </summary>
    public bool ShowTickLabels { get; init; }

    /// <summary>
    ///  Gets whether horizontal endpoint labels are displayed below the plot.
    /// </summary>
    public bool ShowHorizontalLabels { get; init; }

    /// <summary>
    ///  Gets whether series names and stroke samples are displayed below the plot.
    /// </summary>
    public bool ShowLegend { get; init; }

    /// <summary>
    ///  Gets whether the newest raw values are displayed below the plot.
    /// </summary>
    public bool ShowCurrentValues { get; init; }

    /// <summary>
    ///  Gets whether pointer movement enables raw-frame inspection without acquiring focus.
    /// </summary>
    public bool EnableHover { get; init; }

    /// <summary>
    ///  Gets the formatting culture. Null captures the UI thread's current culture when configured.
    /// </summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    ///  Gets the timestamp display time zone. Null uses the local zone.
    /// </summary>
    public TimeZoneInfo? TimeZone { get; init; }

    /// <summary>
    ///  Gets the default numeric axis format.
    /// </summary>
    public string AxisValueFormat { get; init; } = "G3";

    /// <summary>
    ///  Gets the unit appended by the default axis formatter, not by custom formatters.
    /// </summary>
    public string AxisUnit { get; init; } = string.Empty;

    /// <summary>
    ///  Gets a complete axis-label formatter. It must return non-null text and must not reenter the control.
    /// </summary>
    public Func<double, CultureInfo, string>? AxisValueFormatter { get; init; }

    /// <summary>
    ///  Gets the default timestamp format used for hover feedback.
    /// </summary>
    public string TimestampFormat { get; init; } = "G";

    /// <summary>
    ///  Gets a timestamp formatter receiving an instant converted to the configured display zone.
    /// </summary>
    public Func<DateTimeOffset, CultureInfo, string>? TimestampFormatter { get; init; }

    /// <summary>
    ///  Gets a sample-index formatter used for hover and sample-axis endpoints.
    /// </summary>
    public Func<long, CultureInfo, string>? SampleIndexFormatter { get; init; }

    /// <summary>
    ///  Gets an elapsed-time formatter for time-axis endpoints. The default displays seconds followed by "s".
    /// </summary>
    public Func<TimeSpan, CultureInfo, string>? ElapsedTimeFormatter { get; init; }

    /// <summary>
    ///  Gets a caller-localizable missing-value marker.
    /// </summary>
    public string UnavailableText { get; init; } = "Unavailable";

    /// <summary>
    ///  Gets caller-localizable text identifying a nonpositive logarithmic value.
    /// </summary>
    public string LogDomainText { get; init; } = "outside logarithmic domain";

    /// <summary>
    ///  Gets the caller-localizable stacked-total caption.
    /// </summary>
    public string TotalText { get; init; } = "Total";

    /// <summary>
    ///  Gets the caller-localizable empty-domain message. Empty text suppresses it.
    /// </summary>
    public string NoDataText { get; init; } = "No plottable data";

    /// <summary>
    ///  Gets the annotation foreground override, or an empty color to follow the application palette.
    /// </summary>
    public Color TextColor { get; init; }

    /// <summary>
    ///  Gets the crosshair override, or an empty color for the theme-aware foreground.
    /// </summary>
    public Color CrosshairColor { get; init; }

    /// <summary>
    ///  Gets the hover popup background override, or an empty color to follow the application palette.
    /// </summary>
    public Color TooltipBackgroundColor { get; init; }

    /// <summary>
    ///  Gets the hover popup foreground override, or an empty color to follow the application palette.
    /// </summary>
    public Color TooltipTextColor { get; init; }

    /// <summary>
    ///  Freezes explicit mutable culture settings without changing default-culture semantics.
    /// </summary>
    /// <returns>An immutable settings snapshot.</returns>
    internal GraphOptions Snapshot()
        => Culture is null || Culture.IsReadOnly
            ? this
            : this with { Culture = CultureInfo.ReadOnly((CultureInfo)Culture.Clone()) };

    /// <summary>
    ///  Rejects invalid settings and unsupported combinations before they are applied.
    /// </summary>
    internal void Validate()
    {
        if (!Enum.IsDefined(HorizontalMode) || !Enum.IsDefined(PlotMode) || !Enum.IsDefined(Scale)
            || !Enum.IsDefined(Presentation))
        {
            throw new ArgumentOutOfRangeException(nameof(GraphOptions), "A graph mode is not defined.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Capacity);
        ArgumentOutOfRangeException.ThrowIfLessThan(VisibleSampleCount, 2);
        if (VisibleDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(VisibleDuration));
        }

        if (PlotMode == GraphPlotMode.Stacked && Scale == GraphScale.Logarithmic)
        {
            throw new ArgumentException("Stacked graphs require a linear scale.");
        }

        Range.Validate(Scale);
        ArgumentNullException.ThrowIfNull(Title);
        ArgumentNullException.ThrowIfNull(AxisTitle);
        ArgumentNullException.ThrowIfNull(AxisValueFormat);
        ArgumentNullException.ThrowIfNull(AxisUnit);
        ArgumentNullException.ThrowIfNull(TimestampFormat);
        ArgumentException.ThrowIfNullOrWhiteSpace(UnavailableText);
        ArgumentException.ThrowIfNullOrWhiteSpace(LogDomainText);
        ArgumentException.ThrowIfNullOrWhiteSpace(TotalText);
        ArgumentNullException.ThrowIfNull(NoDataText);
        _ = 0d.ToString(AxisValueFormat, CultureInfo.InvariantCulture);
        _ = DateTimeOffset.UnixEpoch.ToString(TimestampFormat, CultureInfo.InvariantCulture);
    }
}
