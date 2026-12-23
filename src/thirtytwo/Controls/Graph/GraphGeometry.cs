// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Reduces aligned frames and clips geometry before converting finite values to native coordinates.
/// </summary>
internal static partial class GraphGeometry
{
    /// <summary>
    ///  Creates pixel-density-bounded geometry while preserving raw extrema and gaps.
    /// </summary>
    /// <param name="history">Validated aligned data.</param>
    /// <param name="bounds">The plot rectangle in DIPs.</param>
    /// <param name="pixelWidth">The plot width in physical pixels.</param>
    /// <param name="range">The resolved vertical range for the retained data.</param>
    /// <returns>Geometry in series order.</returns>
    internal static GraphSeriesGeometry[] Build(GraphHistory history, RectangleF bounds, int pixelWidth, GraphRange range)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y)
            || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height)
            || !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom)
            || bounds.Width < 0 || bounds.Height < 0 || pixelWidth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds));
        }

        SeriesBuilder[] builders = new SeriesBuilder[history.SeriesCount];
        for (int i = 0; i < builders.Length; i++)
        {
            builders[i] = new(bounds, pixelWidth, range, history.Options);
        }

        if (bounds.Width > 0 && bounds.Height > 0 && history.Count > 0)
        {
            if (history.Options.PlotMode == GraphPlotMode.Stacked)
            {
                ReduceStack(history, Math.Max(1, pixelWidth), builders);
            }
            else
            {
                ReduceSeries(history, Math.Max(1, pixelWidth), builders);
            }
        }

        return Array.ConvertAll(builders, builder => builder.Complete());
    }

    /// <summary>
    ///  Reduces each series separately, so one series' extrema do not add vertices to every other series.
    /// </summary>
    private static void ReduceSeries(GraphHistory history, int pixelWidth, SeriesBuilder[] builders)
    {
        bool logarithmic = history.Options.Scale == GraphScale.Logarithmic;
        Bucket[] buckets = new Bucket[builders.Length];
        int first = Math.Max(0, GraphMapping.GetFirstVisibleFrame(history) - 1);
        long newest = GraphMapping.GetPosition(history, history.Count - 1);
        double span = GraphMapping.GetVisibleSpan(history.Options);
        int current = -1;

        for (int frame = first; frame < history.Count; frame++)
        {
            double x = 1 + ((GraphMapping.GetPosition(history, frame) - newest) / span);
            int column = GetColumn(x, pixelWidth);
            if (column != current)
            {
                FlushAll();
                current = column;
            }

            ReadOnlySpan<double?> values = history.GetValues(frame);
            for (int series = 0; series < buckets.Length; series++)
            {
                double value = values[series].GetValueOrDefault();
                if (!values[series].HasValue || (logarithmic && value <= 0))
                {
                    Flush(series);
                    builders[series].Break();
                    continue;
                }

                buckets[series].Add(new(x, value));
            }
        }

        FlushAll();

        void FlushAll()
        {
            for (int series = 0; series < buckets.Length; series++)
            {
                Flush(series);
            }
        }

        void Flush(int series)
        {
            ref Bucket bucket = ref buckets[series];
            if (bucket.Count == 0)
            {
                return;
            }

            SeriesBuilder builder = builders[series];
            bool minimumFirst = bucket.Minimum.X <= bucket.Maximum.X;
            Vertex early = minimumFirst ? bucket.Minimum : bucket.Maximum;
            Vertex late = minimumFirst ? bucket.Maximum : bucket.Minimum;
            builder.Add(bucket.First);
            if (early.X > bucket.First.X && early.X < bucket.Last.X)
            {
                builder.Add(early);
            }

            if (late.X > Math.Max(early.X, bucket.First.X) && late.X < bucket.Last.X)
            {
                builder.Add(late);
            }

            if (bucket.Count > 1)
            {
                builder.Add(bucket.Last);
            }

            bucket.Count = 0;
        }
    }

    /// <summary>
    ///  Reduces cumulative boundaries at shared horizontal positions, so reduced bands cannot cross.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   Cumulative boundaries are ordered in every frame, so their first, minimum, maximum, and last values are
    ///   ordered as well. When four frames cannot cover every extremum in a column, extrema move by less than one pixel.
    ///  </para>
    /// </remarks>
    private static void ReduceStack(GraphHistory history, int pixelWidth, SeriesBuilder[] builders)
    {
        Bucket[] buckets = new Bucket[builders.Length];
        int first = Math.Max(0, GraphMapping.GetFirstVisibleFrame(history) - 1);
        long newest = GraphMapping.GetPosition(history, history.Count - 1);
        double span = GraphMapping.GetVisibleSpan(history.Options);
        int current = -1;
        int bucketStart = first;
        int[] selected = new int[4];

        for (int frame = first; frame < history.Count; frame++)
        {
            double x = GetX(frame);
            int column = GetColumn(x, pixelWidth);
            if (column != current)
            {
                Flush();
                current = column;
            }

            ReadOnlySpan<double?> values = history.GetValues(frame);
            if (HasMissing(values))
            {
                Flush();
                foreach (SeriesBuilder builder in builders)
                {
                    builder.Break();
                }

                continue;
            }

            if (buckets[0].Count == 0)
            {
                bucketStart = frame;
            }

            double total = 0;
            for (int series = 0; series < buckets.Length; series++)
            {
                total += values[series].GetValueOrDefault();
                buckets[series].Add(new(x, total));
            }
        }

        Flush();

        void Flush()
        {
            int count = buckets[0].Count;
            if (count == 0)
            {
                return;
            }

            if (TrySelectOffsets(count, out ReadOnlySpan<int> offsets))
            {
                foreach (int offset in offsets)
                {
                    int frame = bucketStart + offset;
                    double x = GetX(frame);
                    double baseline = 0;
                    ReadOnlySpan<double?> values = history.GetValues(frame);
                    for (int series = 0; series < builders.Length; series++)
                    {
                        double boundary = baseline + values[series].GetValueOrDefault();
                        builders[series].Add(new(x, boundary), baseline);
                        baseline = boundary;
                    }
                }
            }
            else
            {
                double left = buckets[0].First.X;
                double right = buckets[0].Last.X;
                Bucket lower = default;
                for (int series = 0; series < builders.Length; series++)
                {
                    ref Bucket bucket = ref buckets[series];
                    builders[series].Add(bucket.First, lower.First.Y);
                    builders[series].Add(new(left + ((right - left) / 3), bucket.Minimum.Y), lower.Minimum.Y);
                    builders[series].Add(new(right - ((right - left) / 3), bucket.Maximum.Y), lower.Maximum.Y);
                    builders[series].Add(bucket.Last, lower.Last.Y);
                    lower = bucket;
                }
            }

            for (int series = 0; series < buckets.Length; series++)
            {
                buckets[series].Count = 0;
            }
        }

        // Finds up to four real frames containing every boundary's extrema. More require shared synthetic positions.
        bool TrySelectOffsets(int count, out ReadOnlySpan<int> result)
        {
            int used = 0;
            bool fits = Include(0) && Include(count - 1);
            for (int series = 0; fits && series < buckets.Length; series++)
            {
                fits = Include(buckets[series].MinimumOffset) && Include(buckets[series].MaximumOffset);
            }

            selected.AsSpan(0, used).Sort();
            result = selected.AsSpan(0, used);
            return fits;

            bool Include(int offset)
            {
                if (selected.AsSpan(0, used).Contains(offset))
                {
                    return true;
                }

                if (used == selected.Length)
                {
                    return false;
                }

                selected[used++] = offset;
                return true;
            }
        }

        double GetX(int frame) => 1 + ((GraphMapping.GetPosition(history, frame) - newest) / span);

        static bool HasMissing(ReadOnlySpan<double?> values)
        {
            foreach (ref readonly double? value in values)
            {
                if (!value.HasValue)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    ///  Gets the physical pixel column, or -2 for the retained neighbor before the viewport.
    /// </summary>
    private static int GetColumn(double x, int pixelWidth)
        => x < 0 ? -2 : (int)Math.Min(pixelWidth - 1, Math.Floor(x * pixelWidth));

    /// <summary>
    ///  Gets where a segment meets a value, without overflowing for extreme finite endpoints.
    /// </summary>
    private static double GetFraction(double start, double end, double boundary)
    {
        double difference = end - start;
        double fraction = double.IsFinite(difference)
            ? (boundary - start) / difference
            : ((boundary / 2) - (start / 2)) / ((end / 2) - (start / 2));
        return Math.Clamp(fraction, 0, 1);
    }

    private static double Interpolate(double first, double last, double fraction)
        => Math.Clamp(((1 - fraction) * first) + (fraction * last), Math.Min(first, last), Math.Max(first, last));
}
