// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

internal static partial class GraphGeometry
{
    /// <summary>
    ///  Tracks the first, last, minimum, and maximum vertices within one physical pixel column.
    /// </summary>
    private struct Bucket
    {
        internal int Count { get; set; }
        internal Vertex First { get; set; }
        internal Vertex Last { get; set; }
        internal Vertex Minimum { get; set; }
        internal Vertex Maximum { get; set; }
        internal int MinimumOffset { get; set; }
        internal int MaximumOffset { get; set; }

        internal void Add(Vertex vertex)
        {
            if (Count++ == 0)
            {
                First = Last = Minimum = Maximum = vertex;
                MinimumOffset = MaximumOffset = 0;
                return;
            }

            Last = vertex;
            if (vertex.Y < Minimum.Y)
            {
                Minimum = vertex;
                MinimumOffset = Count - 1;
            }

            if (vertex.Y > Maximum.Y)
            {
                Maximum = vertex;
                MaximumOffset = Count - 1;
            }
        }
    }
}
