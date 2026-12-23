// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Specifies the vertical transformation of graph values.
/// </summary>
public enum GraphScale
{
    /// <summary>
    ///  Uses a linear axis.
    /// </summary>
    Linear,

    /// <summary>
    ///  Uses a base-10 logarithmic axis; nonpositive values are gaps.
    /// </summary>
    Logarithmic
}
