// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

internal static partial class GraphGeometry
{
    /// <summary>
    ///  Clips one series' reduced vertices and converts them to line and area figures.
    /// </summary>
    private sealed class SeriesBuilder
    {
        private readonly RectangleF _bounds;
        private readonly float _pixel;
        private readonly GraphRange _range;
        private readonly bool _logarithmic;
        private readonly double _lower;
        private readonly double _upper;
        private readonly double _defaultBaseline;
        private readonly List<PointF[]> _lines = [];
        private readonly List<PointF[]> _areas = [];
        private readonly List<PointF> _line = [];
        private readonly List<PointF> _tops = [];
        private readonly List<PointF> _bases = [];
        private Vertex _previous;
        private double _previousBaseline;
        private bool _hasPrevious;

        internal SeriesBuilder(RectangleF bounds, int pixelWidth, GraphRange range, GraphOptions options)
        {
            // Stacked boundaries keep every shared position, so only overlapping series merge vertices.
            _pixel = pixelWidth > 0 && options.PlotMode == GraphPlotMode.Overlapping ? bounds.Width / pixelWidth : 0;
            _bounds = bounds;
            _range = range;
            _logarithmic = options.Scale == GraphScale.Logarithmic;
            _lower = _logarithmic ? 0 : range.Minimum;
            _upper = _logarithmic ? 1 : range.Maximum;
            _defaultBaseline = _logarithmic ? 0 : Math.Clamp(0, range.Minimum, range.Maximum);
        }

        /// <summary>
        ///  Adds a raw value that fills to the visible value nearest zero, or to the lower logarithmic bound.
        /// </summary>
        internal void Add(Vertex vertex) => Add(
            _logarithmic ? new(vertex.X, GraphMapping.TransformLogarithmicValue(vertex.Y, _range)) : vertex,
            _defaultBaseline);

        internal void Add(Vertex vertex, double baseline)
        {
            if (_hasPrevious)
            {
                AddLine(_previous, vertex);
                AddArea(_previous, _previousBaseline, vertex, baseline);
            }

            _previous = vertex;
            _previousBaseline = baseline;
            _hasPrevious = true;
        }

        internal void Break()
        {
            FlushLine();
            FlushArea();
            _hasPrevious = false;
        }

        internal GraphSeriesGeometry Complete()
        {
            Break();
            return new(_lines, _areas);
        }

        private void AddLine(Vertex start, Vertex end)
        {
            if (!ClipHorizontal(ref start, ref end) || !ClipVertical(ref start, ref end))
            {
                FlushLine();
                return;
            }

            PointF first = ToPoint(start.X, start.Y);
            if (_line.Count > 0 && _line[^1] != first)
            {
                FlushLine();
            }

            if (_line.Count == 0)
            {
                _line.Add(first);
            }

            PointF last = ToPoint(end.X, end.Y);
            if (_line.Count > 1 && IsRedundant(_line[^2], _line[^1], last))
            {
                _line[^1] = last;
            }
            else
            {
                _line.Add(last);
            }
        }

        /// <summary>
        ///  Determines whether a vertex is within a tenth of a pixel of the segment that would replace it.
        /// </summary>
        /// <remarks>
        ///  <para>
        ///   Segments never merge beyond one pixel horizontally, so repeated merging cannot accumulate visible error.
        ///  </para>
        /// </remarks>
        private bool IsRedundant(PointF start, PointF middle, PointF end)
        {
            float width = end.X - start.X;
            if (width <= 0 || width > _pixel)
            {
                return false;
            }

            float expected = start.Y + ((end.Y - start.Y) * ((middle.X - start.X) / width));
            return Math.Abs(middle.Y - expected) <= _pixel / 10;
        }

        private static bool ClipHorizontal(ref Vertex start, ref Vertex end)
        {
            // Positions increase and end at one, so only the left edge can clip a segment.
            if (start.X < 0)
            {
                if (end.X < 0)
                {
                    return false;
                }

                start = new(0, Interpolate(start.Y, end.Y, GetFraction(start.X, end.X, 0)));
            }

            return true;
        }

        private bool ClipVertical(ref Vertex start, ref Vertex end)
            => ClipVertical(ref start, ref end, _lower, below: true) && ClipVertical(ref start, ref end, _upper, below: false);

        private static bool ClipVertical(ref Vertex start, ref Vertex end, double boundary, bool below)
        {
            bool startOutside = below ? start.Y < boundary : start.Y > boundary;
            bool endOutside = below ? end.Y < boundary : end.Y > boundary;
            if (!startOutside && !endOutside)
            {
                return true;
            }

            if (startOutside && endOutside)
            {
                return false;
            }

            Vertex intersection = new(
                Interpolate(start.X, end.X, GetFraction(start.Y, end.Y, boundary)),
                boundary);
            if (startOutside)
            {
                start = intersection;
            }
            else
            {
                end = intersection;
            }

            return true;
        }

        private void AddArea(Vertex start, double startBaseline, Vertex end, double endBaseline)
        {
            if (end.X < 0)
            {
                return;
            }

            if (start.X < 0)
            {
                double fraction = GetFraction(start.X, end.X, 0);
                start = new(0, Interpolate(start.Y, end.Y, fraction));
                startBaseline = Interpolate(startBaseline, endBaseline, fraction);
            }

            if (_tops.Count == 0)
            {
                AddColumn(start.X, start.Y, startBaseline);
            }

            // Add a column wherever clamping to the range, or crossing a constant baseline, would bend an edge.
            Span<double> fractions = stackalloc double[5];
            int count = 0;
            AddCrossing(start.Y, end.Y, _lower, fractions, ref count);
            AddCrossing(start.Y, end.Y, _upper, fractions, ref count);
            if (startBaseline == endBaseline)
            {
                AddCrossing(start.Y, end.Y, startBaseline, fractions, ref count);
            }
            else
            {
                AddCrossing(startBaseline, endBaseline, _lower, fractions, ref count);
                AddCrossing(startBaseline, endBaseline, _upper, fractions, ref count);
            }

            if (count > 1)
            {
                fractions[..count].Sort();
            }

            foreach (double fraction in fractions[..count])
            {
                AddColumn(
                    Interpolate(start.X, end.X, fraction),
                    Interpolate(start.Y, end.Y, fraction),
                    Interpolate(startBaseline, endBaseline, fraction));
            }

            AddColumn(end.X, end.Y, endBaseline);

            static void AddCrossing(double first, double last, double boundary, Span<double> fractions, ref int count)
            {
                if ((first < boundary && last > boundary) || (first > boundary && last < boundary))
                {
                    fractions[count++] = GetFraction(first, last, boundary);
                }
            }
        }

        private void AddColumn(double x, double top, double baseline)
        {
            PointF topPoint = ToPoint(x, Math.Clamp(top, _lower, _upper));
            PointF basePoint = ToPoint(x, Math.Clamp(baseline, _lower, _upper));
            if (_tops.Count > 1
                && IsRedundant(_tops[^2], _tops[^1], topPoint)
                && IsRedundant(_bases[^2], _bases[^1], basePoint))
            {
                _tops[^1] = topPoint;
                _bases[^1] = basePoint;
                return;
            }

            _tops.Add(topPoint);
            _bases.Add(basePoint);
        }

        private void FlushLine()
        {
            if (_line.Count > 1)
            {
                _lines.Add(_line.ToArray());
            }

            _line.Clear();
        }

        private void FlushArea()
        {
            int count = _tops.Count;
            if (count > 1)
            {
                PointF[] area = new PointF[checked(count * 2)];
                _tops.CopyTo(area);
                _bases.CopyTo(area, count);
                area.AsSpan(count).Reverse();
                _areas.Add(area);
            }

            _tops.Clear();
            _bases.Clear();
        }

        private PointF ToPoint(double x, double value)
        {
            double y = _logarithmic ? value : GraphMapping.NormalizeValue(value, _range, GraphScale.Linear);
            return new(
                (float)(_bounds.Left + (Math.Clamp(x, 0, 1) * _bounds.Width)),
                (float)(_bounds.Top + ((1 - Math.Clamp(y, 0, 1)) * _bounds.Height)));
        }
    }
}
