// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Specifies fixed vertical bounds or automatic bounds derived from visible data.
/// </summary>
/// <remarks>
///  <para>
///   The default struct value is not a valid fixed range.
///  </para>
/// </remarks>
public readonly record struct GraphRange
{
    /// <summary>
    ///  Gets an automatically calculated range.
    /// </summary>
    public static GraphRange Automatic { get; } = new() { IsAutomatic = true };

    /// <summary>
    ///  Gets whether bounds are calculated from visible data.
    /// </summary>
    public bool IsAutomatic { get; private init; }

    /// <summary>
    ///  Gets the fixed lower bound. Not meaningful for an automatic range.
    /// </summary>
    public double Minimum { get; }

    /// <summary>
    ///  Gets the fixed upper bound. Not meaningful for an automatic range.
    /// </summary>
    public double Maximum { get; }

    /// <summary>
    ///  Initializes finite fixed bounds with <paramref name="minimum"/> less than <paramref name="maximum"/>.
    /// </summary>
    /// <param name="minimum">The inclusive lower bound.</param>
    /// <param name="maximum">The inclusive upper bound.</param>
    /// <exception cref="ArgumentOutOfRangeException">The bounds are nonfinite or not increasing.</exception>
    public GraphRange(double minimum, double maximum)
    {
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum >= maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(minimum), "Bounds must be finite and increasing.");
        }

        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>
    ///  Rejects bounds that cannot be used with the selected scale.
    /// </summary>
    /// <param name="scale">The vertical transformation.</param>
    internal void Validate(GraphScale scale)
    {
        if (IsAutomatic)
        {
            return;
        }

        if (!double.IsFinite(Minimum) || !double.IsFinite(Maximum) || Minimum >= Maximum
            || (scale == GraphScale.Logarithmic && Minimum <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(GraphOptions.Range), "Invalid bounds for the graph scale.");
        }
    }
}
