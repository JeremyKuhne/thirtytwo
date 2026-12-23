// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Resolves graph colors without losing explicit overrides across theme changes.
/// </summary>
internal static class GraphColors
{
    /// <summary>
    ///  Resolves the background with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective background color.</returns>
    internal static Color Background(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.BackgroundColor, state.Palette.WindowBackground);

    /// <summary>
    ///  Resolves the grid with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective grid color.</returns>
    internal static Color Grid(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.GridColor,
            state.IsHighContrast ? state.Palette.WindowForeground : Color.FromArgb(24, state.Palette.WindowForeground));

    /// <summary>
    ///  Resolves the border with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective border color.</returns>
    internal static Color Border(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.BorderColor, state.Palette.Border);

    /// <summary>
    ///  Resolves annotation text with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective annotation foreground.</returns>
    internal static Color Text(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.TextColor, state.Palette.WindowForeground);

    /// <summary>
    ///  Resolves the crosshair with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective crosshair color.</returns>
    internal static Color Crosshair(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.CrosshairColor, state.Palette.WindowForeground);

    /// <summary>
    ///  Resolves the popup surface with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective popup background.</returns>
    internal static Color TooltipBackground(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.TooltipBackgroundColor, state.Palette.ControlBackground);

    /// <summary>
    ///  Resolves popup text with High Contrast precedence.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="options">The graph overrides.</param>
    /// <returns>The effective popup foreground.</returns>
    internal static Color TooltipText(ApplicationColorState state, GraphOptions options)
        => Resolve(state, options.TooltipTextColor, state.Palette.ControlForeground);

    /// <summary>
    ///  Resolves a series color from a paired light/dark palette or explicit override.
    /// </summary>
    /// <param name="state">The current application color snapshot.</param>
    /// <param name="series">The series override.</param>
    /// <param name="index">The series order.</param>
    /// <returns>The effective series stroke color.</returns>
    internal static Color Series(ApplicationColorState state, GraphSeriesOptions series, int index)
    {
        if (state.IsHighContrast)
        {
            return state.Palette.WindowForeground;
        }

        if (!series.Color.IsEmpty)
        {
            return series.Color;
        }

        ReadOnlySpan<int> colors = state.IsDark
            ? [0x41B9D7, 0x64A0FF, 0x73C84B, 0xE17DCD, 0xE6A53C, 0xB491EB, 0xF08282, 0x50C8AF]
            : [0x006E8C, 0x005ABE, 0x1E7828, 0xA5327D, 0xA05500, 0x6E41B4, 0xB43737, 0x007869];
        return Color.FromArgb(unchecked((int)0xFF000000) | colors[index % colors.Length]);
    }

    private static Color Resolve(ApplicationColorState state, Color value, Color fallback)
        => state.IsHighContrast || value.IsEmpty ? fallback : value;
}
