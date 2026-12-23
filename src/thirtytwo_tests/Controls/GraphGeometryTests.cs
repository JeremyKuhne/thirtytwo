// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows.Controls;

[TestClass]
public class GraphGeometryTests
{
    [TestMethod]
    public void LinearGeometry_MapsValuesToPlotBounds()
    {
        GraphHistory history = Samples(3);
        history.AppendFrames([Frame(0), Frame(50), Frame(100)]);
        GraphSeriesGeometry geometry = Build(history, new(10, 20, 100, 200), 100)[0];
        geometry.Lines.Should().ContainSingle();
        geometry.Lines[0].Should().Equal(new PointF(10, 220), new PointF(60, 120), new PointF(110, 20));
        geometry.Areas.Should().ContainSingle();
        AssertWithin(geometry, new(10, 20, 100, 200));
    }

    [TestMethod]
    public void FixedRange_ClipsSegmentsWithoutClampingTheirOriginalEndpoints()
    {
        GraphHistory history = Samples(2);
        history.AppendFrames([Frame(-100), Frame(100)]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 100), 100)[0];
        geometry.Lines.Should().ContainSingle();
        geometry.Lines[0].Should().Equal(new PointF(50, 100), new PointF(100, 0));
        AssertWithin(geometry, new(0, 0, 100, 100));
    }

    [TestMethod]
    public void ViewportBoundary_IsInterpolatedBeforeDrawing()
    {
        GraphHistory history = new(new() { VisibleDuration = TimeSpan.FromSeconds(5) });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [0]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [100]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 100), 100)[0];
        geometry.Lines[0].Should().Equal(new PointF(0, 50), new PointF(100, 0));
    }

    [TestMethod]
    public void MissingValues_SplitLinesAndAreasEvenWithinOnePixel()
    {
        GraphHistory history = Samples(5);
        history.AppendFrames([Frame(10), Frame(20), Frame((double?)null), Frame(30), Frame(40)]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 1, 100), 1)[0];
        geometry.Lines.Should().HaveCount(2);
        geometry.Areas.Should().HaveCount(2);
        geometry.Lines[0].Should().HaveCount(2);
        geometry.Lines[1].Should().HaveCount(2);
        geometry.Lines[0][^1].X.Should().BeLessThan(geometry.Lines[1][0].X);
    }

    [TestMethod]
    public void LogarithmicNonpositiveValues_SplitLinesAndAreas()
    {
        GraphHistory history = Samples(5, scale: GraphScale.Logarithmic, range: new(1, 1000));
        history.AppendFrames([Frame(1), Frame(10), Frame(0), Frame(100), Frame(1000)]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 300), 100)[0];
        geometry.Lines.Should().HaveCount(2);
        geometry.Areas.Should().HaveCount(2);
        geometry.Lines[0][0].Y.Should().Be(300);
        geometry.Lines[0][1].Y.Should().BeApproximately(200, 0.001f);
        geometry.Lines[1][0].Y.Should().BeApproximately(100, 0.001f);
        geometry.Lines[1][1].Y.Should().Be(0);
    }

    [TestMethod]
    public void StackMissingMember_BreaksEverySeries()
    {
        GraphHistory history = Samples(5, series: 2, mode: GraphPlotMode.Stacked);
        history.AppendFrames([Frame(10, 20), Frame(20, 30), Frame(10, null), Frame(15, 25), Frame(25, 35)]);
        GraphSeriesGeometry[] geometry = Build(history, new(0, 0, 100, 100), 100);
        foreach (GraphSeriesGeometry item in geometry)
        {
            item.Lines.Should().HaveCount(2);
            item.Areas.Should().HaveCount(2);
        }

        geometry[0].Lines[0][0].Y.Should().Be(90);
        geometry[1].Lines[0][0].Y.Should().Be(70);
        geometry[1].Areas[0].Should().Contain(new PointF(0, 90));
    }

    [TestMethod]
    public void PixelReduction_PreservesFirstLastMinimumMaximumInOriginalOrder()
    {
        GraphHistory history = Samples(1000, capacity: 1000, range: new(-10, 100));
        for (int i = 0; i < 1000; i++)
        {
            history.AppendFrame(null, [i == 100 ? -5 : i == 500 ? 100 : 0]);
        }

        GraphSeriesGeometry geometry = Build(history, new(0, 0, 1, 110), 1)[0];
        geometry.Lines.Should().ContainSingle();
        geometry.Lines[0].Should().HaveCount(4);
        geometry.Lines[0][0].X.Should().Be(0);
        geometry.Lines[0][1].Y.Should().Be(105);
        geometry.Lines[0][2].Y.Should().Be(0);
        geometry.Lines[0][3].X.Should().Be(1);
    }

    [TestMethod]
    public void ReducedStacks_UseSharedFramesAndNeverCross()
    {
        GraphHistory history = Samples(100, series: 2, capacity: 100, mode: GraphPlotMode.Stacked);
        for (int i = 0; i < 100; i++)
        {
            history.AppendFrame(null, [i % 7, 10 - (i % 7)]);
        }

        GraphSeriesGeometry[] geometry = Build(history, new(0, 0, 2, 100), 2);
        PointF[] lower = geometry[0].Lines[0];
        PointF[] upper = geometry[1].Lines[0];
        lower.Length.Should().Be(upper.Length);
        lower.Length.Should().BeLessThanOrEqualTo(12);
        for (int i = 0; i < lower.Length; i++)
        {
            upper[i].X.Should().Be(lower[i].X);
            upper[i].Y.Should().BeLessThanOrEqualTo(lower[i].Y);
        }
    }

    [TestMethod]
    public void MissingMember_DoesNotBreakAnotherUnstackedSeries()
    {
        GraphHistory history = Samples(3, series: 2);
        history.AppendFrames([Frame(10, 10), Frame(20, null), Frame(30, 30)]);
        GraphSeriesGeometry[] geometry = Build(history, new(0, 0, 100, 100), 100);
        geometry[0].Lines.Should().ContainSingle();
        geometry[0].Lines[0].Should().HaveCount(3);
        geometry[1].Lines.Should().BeEmpty();
    }

    [TestMethod]
    public void ExtremeFiniteLinearValues_AreClippedBeforeFloatConversion()
    {
        GraphHistory history = Samples(2, range: new(-1, 1));
        history.AppendFrames([Frame(-double.MaxValue), Frame(double.MaxValue)]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 100), 100)[0];
        geometry.Lines.Should().ContainSingle();
        geometry.Lines[0].Should().Equal(new PointF(50, 100), new PointF(50, 0));
        AssertWithin(geometry, new(0, 0, 100, 100));
    }

    [TestMethod]
    public void ExtremeLogarithmicValues_WithNarrowRangeStayFinite()
    {
        double minimum = 1e300;
        double maximum = Math.BitIncrement(Math.BitIncrement(minimum));
        GraphHistory history = Samples(2, scale: GraphScale.Logarithmic, range: new(minimum, maximum));
        history.AppendFrames([Frame(double.Epsilon), Frame(double.MaxValue)]);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 100), 100)[0];
        geometry.Lines.Should().ContainSingle();
        AssertWithin(geometry, new(0, 0, 100, 100));
    }

    [TestMethod]
    public void EmptyAndZeroSizedPlots_HaveNoFigures()
    {
        GraphHistory history = Samples(2);
        GraphSeriesGeometry geometry = Build(history, new(0, 0, 100, 100), 100)[0];
        geometry.Lines.Should().BeEmpty();
        history.AppendFrames([Frame(10), Frame(20)]);
        geometry = Build(history, RectangleF.Empty, 0)[0];
        geometry.Lines.Should().BeEmpty();
        geometry.Areas.Should().BeEmpty();
    }

    [TestMethod]
    public void InvalidPlotBounds_AreRejected()
    {
        GraphHistory history = Samples(2);
        Action nonfinite = () => Build(history, new(float.NaN, 0, 1, 1), 1);
        nonfinite.Should().Throw<ArgumentOutOfRangeException>();
        Action negative = () => Build(history, new(0, 0, -1, 1), 1);
        negative.Should().Throw<ArgumentOutOfRangeException>();
        Action overflow = () => Build(history, new(float.MaxValue, 0, float.MaxValue, 1), 1);
        overflow.Should().Throw<ArgumentOutOfRangeException>();
    }

    [TestMethod]
    public void OverlappingReduction_LimitsEachSeriesIndependently()
    {
        GraphHistory history = Samples(1000, series: 2, capacity: 1000);
        GraphHistory alone = Samples(1000, capacity: 1000);
        for (int i = 0; i < 1000; i++)
        {
            history.AppendFrame(null, [i % 13, i % 17]);
            alone.AppendFrame(null, [i % 17]);
        }

        GraphSeriesGeometry[] geometry = Build(history, new(0, 0, 10, 100), 10);
        geometry[0].Lines[0].Length.Should().BeInRange(20, 40);

        // The first series has its extremes in other frames, which must not add points to the second.
        geometry[1].Lines[0].Should().Equal(Build(alone, new(0, 0, 10, 100), 10)[0].Lines[0]);
    }

    [TestMethod]
    public void ReducedStacks_WithManyDistinctExtrema_KeepOrderAndExtent()
    {
        const int SeriesCount = 5;
        GraphHistory history = Samples(200, series: SeriesCount, capacity: 200, mode: GraphPlotMode.Stacked);
        Random random = new(7);
        for (int i = 0; i < 200; i++)
        {
            double?[] values = new double?[SeriesCount];
            for (int series = 0; series < SeriesCount; series++)
            {
                values[series] = random.NextDouble() * 20;
            }

            history.AppendFrame(null, values);
        }

        GraphSeriesGeometry[] geometry = Build(history, new(0, 0, 4, 100), 4);
        for (int series = 0; series < SeriesCount; series++)
        {
            PointF[] area = geometry[series].Areas[0];
            int columns = area.Length / 2;
            columns.Should().Be(geometry[0].Areas[0].Length / 2);
            for (int i = 0; i < columns; i++)
            {
                area[i].Y.Should().BeLessThanOrEqualTo(area[^(i + 1)].Y);
                if (series > 0)
                {
                    area[^(i + 1)].Should().Be(geometry[series - 1].Areas[0][i]);
                }
            }

            double maximum = 0;
            for (int frame = 0; frame < history.Count; frame++)
            {
                double total = 0;
                for (int i = 0; i <= series; i++)
                {
                    total += history.GetValues(frame)[i]!.Value;
                }

                maximum = Math.Max(maximum, total);
            }

            area.Take(columns).Min(point => point.Y).Should().BeApproximately((float)(100 - maximum), 0.001f);
        }
    }

    [TestMethod]
    public void Areas_AddColumnsWhereValuesCrossRangeAndBaseline()
    {
        GraphHistory history = Samples(2, range: new(-50, 50));
        history.AppendFrames([Frame(-100), Frame(100)]);
        PointF[] area = Build(history, new(0, 0, 100, 100), 100)[0].Areas[0];
        area.Take(area.Length / 2).Should().Equal(
            new PointF(0, 100), new PointF(25, 100), new PointF(50, 50), new PointF(75, 0), new PointF(100, 0));
        area.Skip(area.Length / 2).Should().OnlyContain(point => point.Y == 50);
    }

    private static GraphSeriesGeometry[] Build(GraphHistory history, RectangleF bounds, int pixelWidth)
        => GraphGeometry.Build(history, bounds, pixelWidth, GraphMapping.ResolveRange(history, out _));

    private static void AssertWithin(GraphSeriesGeometry geometry, RectangleF bounds)
    {
        foreach (PointF point in geometry.Lines.Concat(geometry.Areas).SelectMany(points => points))
        {
            float.IsFinite(point.X).Should().BeTrue();
            float.IsFinite(point.Y).Should().BeTrue();
            point.X.Should().BeInRange(bounds.Left, bounds.Right);
            point.Y.Should().BeInRange(bounds.Top, bounds.Bottom);
        }
    }

    private static GraphHistory Samples(
        int visible,
        int series = 1,
        int capacity = 600,
        GraphPlotMode mode = GraphPlotMode.Overlapping,
        GraphScale scale = GraphScale.Linear,
        GraphRange? range = null) => new(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = visible,
            Capacity = capacity,
            PlotMode = mode,
            Scale = scale,
            Range = range ?? new GraphRange(0, 100)
        }, series);

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
