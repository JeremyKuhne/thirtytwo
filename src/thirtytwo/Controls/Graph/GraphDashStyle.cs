// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Specifies a graph series' stroke pattern.
/// </summary>
public enum GraphDashStyle
{
    /// <summary>
    ///  A continuous stroke.
    /// </summary>
    Solid,

    /// <summary>
    ///  A dashed stroke.
    /// </summary>
    Dash,

    /// <summary>
    ///  A dotted stroke.
    /// </summary>
    Dot,

    /// <summary>
    ///  Alternating dashes and dots.
    /// </summary>
    DashDot,

    /// <summary>
    ///  A dash followed by two dots.
    /// </summary>
    DashDotDot
}
