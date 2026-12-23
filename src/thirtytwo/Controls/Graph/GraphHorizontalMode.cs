// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Specifies how graph frames are positioned horizontally.
/// </summary>
public enum GraphHorizontalMode
{
    /// <summary>
    ///  Positions frames by their timestamps.
    /// </summary>
    Time,

    /// <summary>
    ///  Positions frames in equally spaced sample slots.
    /// </summary>
    Samples
}
