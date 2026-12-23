// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;

namespace Windows;

/// <summary>
///  Contains immutable identity and drawing settings for one aligned graph series.
/// </summary>
public sealed record GraphSeriesOptions
{
    /// <summary>
    ///  Gets a nonempty stable identity, unique within a control. Names and styles may change independently.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    ///  Gets the display name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    ///  Gets the unit appended by the default value formatter.
    /// </summary>
    public string Unit { get; init; } = string.Empty;

    /// <summary>
    ///  Gets the default numeric format for current values and hover feedback.
    /// </summary>
    public string ValueFormat { get; init; } = "0.##";

    /// <summary>
    ///  Gets a complete value formatter. Units are not appended to custom output.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   Called on the UI thread for nonmissing raw values. Must return non-null text and must not reenter the control.
    ///  </para>
    /// </remarks>
    public Func<double, CultureInfo, string>? ValueFormatter { get; init; }

    /// <summary>
    ///  Gets the series color, or an empty color for a theme-aware default.
    /// </summary>
    public Color Color { get; init; }

    /// <summary>
    ///  Gets whether the series' line is drawn. Does not remove its data from stacking or auto-ranging.
    /// </summary>
    public bool ShowLine { get; init; } = true;

    /// <summary>
    ///  Gets whether the series' area is filled. High Contrast always suppresses fills.
    /// </summary>
    public bool ShowFill { get; init; } = true;

    /// <summary>
    ///  Gets the fill opacity between zero and one. Defaults to 0.2.
    /// </summary>
    public float FillOpacity { get; init; } = 0.2f;

    /// <summary>
    ///  Gets the positive finite stroke width in DIPs. Defaults to one.
    /// </summary>
    public float StrokeWidth { get; init; } = 1;

    /// <summary>
    ///  Gets the stroke pattern. High Contrast assigns patterns by series order instead.
    /// </summary>
    public GraphDashStyle DashStyle { get; init; }

    /// <summary>
    ///  Rejects invalid identity or drawing parameters.
    /// </summary>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Key);
        ArgumentNullException.ThrowIfNull(Name);
        ArgumentNullException.ThrowIfNull(Unit);
        ArgumentNullException.ThrowIfNull(ValueFormat);
        _ = 0d.ToString(ValueFormat, CultureInfo.InvariantCulture);
        if (!float.IsFinite(FillOpacity) || FillOpacity < 0 || FillOpacity > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(FillOpacity));
        }

        if (!float.IsFinite(StrokeWidth) || StrokeWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(StrokeWidth));
        }

        if (!Enum.IsDefined(DashStyle))
        {
            throw new ArgumentOutOfRangeException(nameof(DashStyle));
        }
    }
}
