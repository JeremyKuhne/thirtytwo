// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

internal static partial class GraphGeometry
{
    /// <summary>
    ///  Keeps raw linear values, or transformed logarithmic values, in double precision until clipping.
    /// </summary>
    private readonly record struct Vertex(double X, double Y);
}
