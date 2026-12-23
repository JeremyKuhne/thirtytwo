// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows.Controls;

[TestClass]
public class GraphHistoryTests
{
    [TestMethod]
    public void Defaults_MatchSpecification()
    {
        GraphOptions options = new();
        options.Validate();
        options.HorizontalMode.Should().Be(GraphHorizontalMode.Time);
        options.Capacity.Should().Be(600);
        options.VisibleDuration.Should().Be(TimeSpan.FromSeconds(60));
        options.VisibleSampleCount.Should().Be(60);
        options.Scale.Should().Be(GraphScale.Linear);
        options.PlotMode.Should().Be(GraphPlotMode.Overlapping);
        options.Range.Should().Be(new GraphRange(0, 100));
    }

    [TestMethod]
    public void InvalidConfiguration_IsRejected()
    {
        GraphOptions[] invalid =
        [
            new() { Capacity = 0 },
            new() { Capacity = -1 },
            new() { VisibleSampleCount = 1 },
            new() { VisibleDuration = TimeSpan.Zero },
            new() { VisibleDuration = TimeSpan.FromTicks(-1) },
            new() { HorizontalMode = (GraphHorizontalMode)99 },
            new() { PlotMode = (GraphPlotMode)99 },
            new() { Scale = (GraphScale)99 },
            new() { Range = default },
            new() { Scale = GraphScale.Logarithmic },
            new() { Scale = GraphScale.Logarithmic, PlotMode = GraphPlotMode.Stacked, Range = GraphRange.Automatic }
        ];

        foreach (GraphOptions options in invalid)
        {
            Action create = () => _ = new GraphHistory(options);
            create.Should().Throw<ArgumentException>();
        }
    }

    [TestMethod]
    public void InvalidSeriesCountAndAllocationOverflow_AreRejected()
    {
        Action empty = () => _ = new GraphHistory(new(), 0);
        empty.Should().Throw<ArgumentOutOfRangeException>();
        Action overflow = () => _ = new GraphHistory(new() { Capacity = int.MaxValue }, 2);
        overflow.Should().Throw<OverflowException>();
    }

    [TestMethod]
    public void Append_CopiesValuesAndRollsOverWholeFrames()
    {
        GraphHistory history = Samples(capacity: 2, series: 2);
        double?[] values = [1, 10];
        history.AppendFrame(null, values);
        values[0] = 999;
        history.GetValues(0).ToArray().Should().Equal(1, 10);
        history.AppendFrame(null, [2, 20]);
        history.AppendFrame(null, [3, null]);
        history.Count.Should().Be(2);
        history.GetValues(0).ToArray().Should().Equal(2, 20);
        history.GetValues(1).ToArray().Should().Equal(3, null);
        history.GetSampleIndex(0).Should().Be(1);
        history.GetSampleIndex(1).Should().Be(2);
    }

    [TestMethod]
    public void OversizedBatch_RetainsNewestFramesAndLogicalIndices()
    {
        GraphHistory history = Samples(capacity: 2);
        history.AppendFrame(null, [0]);
        history.AppendFrames([Frame(1), Frame(2), Frame(3), Frame(4)]);
        history.Count.Should().Be(2);
        history.GetValues(0).ToArray().Should().Equal(3);
        history.GetValues(1).ToArray().Should().Equal(4);
        history.GetSampleIndex(0).Should().Be(3);
        history.GetSampleIndex(1).Should().Be(4);
    }

    [TestMethod]
    public void InvalidBatchFinalFrame_LeavesHistoryAndIndexUnchanged()
    {
        GraphHistory history = Samples(capacity: 2);
        history.AppendFrame(null, [7]);
        Action append = () => history.AppendFrames([Frame(8), Frame(double.NaN)]);
        append.Should().Throw<ArgumentOutOfRangeException>();
        history.Count.Should().Be(1);
        history.GetValues(0).ToArray().Should().Equal(7);
        history.AppendFrame(null, [9]);
        history.GetSampleIndex(1).Should().Be(1);
    }

    [TestMethod]
    public void OversizedBatch_ValidatesEvenDiscardedFrames()
    {
        GraphHistory history = Samples(capacity: 1);
        history.AppendFrame(null, [7]);
        Action append = () => history.AppendFrames([Frame(double.PositiveInfinity), Frame(2)]);
        append.Should().Throw<ArgumentOutOfRangeException>();
        Action replace = () => history.ReplaceFrames([Frame(double.NegativeInfinity), Frame(3)]);
        replace.Should().Throw<ArgumentOutOfRangeException>();
        history.GetValues(0).ToArray().Should().Equal(7);
    }

    [TestMethod]
    public void Replacement_CopiesAndResetsLogicalIndices()
    {
        GraphHistory history = Samples(capacity: 2);
        history.AppendFrames([Frame(1), Frame(2), Frame(3)]);
        double?[] values = [8];
        history.ReplaceFrames([Frame(7), new(null, values), Frame(9)]);
        values[0] = 999;
        history.GetValues(0).ToArray().Should().Equal(8);
        history.GetValues(1).ToArray().Should().Equal(9);
        history.GetSampleIndex(0).Should().Be(1);
        history.GetSampleIndex(1).Should().Be(2);
        history.ReplaceFrames([Frame(10)]);
        history.GetSampleIndex(0).Should().Be(0);
    }

    [TestMethod]
    public void InvalidReplacement_IsAtomic()
    {
        GraphHistory history = Samples();
        history.AppendFrame(null, [7]);
        Action replace = () => history.ReplaceFrames([Frame(1), Frame(2, 3)]);
        replace.Should().Throw<ArgumentException>();
        history.Count.Should().Be(1);
        history.GetValues(0).ToArray().Should().Equal(7);
        history.AppendFrame(null, [8]);
        history.GetSampleIndex(1).Should().Be(1);
    }

    [TestMethod]
    public void EmptyAppendIsNoOp_EmptyReplacementAndClearReset()
    {
        GraphHistory history = Samples();
        history.AppendFrame(null, [7]);
        history.AppendFrames([]);
        history.Count.Should().Be(1);
        history.ReplaceFrames([]);
        history.Count.Should().Be(0);
        history.AppendFrame(null, [8]);
        history.GetSampleIndex(0).Should().Be(0);
        history.Clear();
        history.Count.Should().Be(0);
        history.AppendFrame(null, [9]);
        history.GetSampleIndex(0).Should().Be(0);
    }

    [TestMethod]
    public void TimeMode_RequiresStrictlyIncreasingInstants()
    {
        GraphHistory history = new(new());
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        history.AppendFrame(start, [1]);
        Action duplicate = () => history.AppendFrame(start.ToOffset(TimeSpan.FromHours(2)), [2]);
        duplicate.Should().Throw<ArgumentException>();
        Action earlier = () => history.AppendFrame(start.AddTicks(-1), [2]);
        earlier.Should().Throw<ArgumentException>();
        Action missing = () => history.AppendFrame(null, [2]);
        missing.Should().Throw<ArgumentException>();
        Action invalidBatch = () => history.AppendFrames([new(start.AddSeconds(1), new double?[] { 2 }), new(start, new double?[] { 3 })]);
        invalidBatch.Should().Throw<ArgumentException>();
        history.Count.Should().Be(1);
        history.AppendFrame(start.AddTicks(1).ToOffset(TimeSpan.FromHours(-3)), [2]);
        history.Count.Should().Be(2);
    }

    [TestMethod]
    public void TimeReplacement_DoesNotCompareAgainstOldHistory()
    {
        GraphHistory history = new(new());
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddDays(1), [1]);
        history.ReplaceFrames([new(DateTimeOffset.UnixEpoch, new double?[] { 2 })]);
        history.GetTimestamp(0).Should().Be(DateTimeOffset.UnixEpoch);
    }

    [TestMethod]
    public void SampleMode_RejectsTimestampsAndMismatchedValues()
    {
        GraphHistory history = Samples();
        Action timestamp = () => history.AppendFrame(DateTimeOffset.UnixEpoch, [1]);
        timestamp.Should().Throw<ArgumentException>();
        Action missingSeries = () => history.AppendFrame(null, []);
        missingSeries.Should().Throw<ArgumentException>();
        history.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void NonfiniteValues_AreRejected(double value)
    {
        GraphHistory history = Samples();
        Action append = () => history.AppendFrame(null, [value]);
        append.Should().Throw<ArgumentOutOfRangeException>();
        history.Count.Should().Be(0);
    }

    [TestMethod]
    public void LogarithmicHistory_RetainsNonpositiveValuesAndMissingValues()
    {
        GraphHistory history = new(new() { Scale = GraphScale.Logarithmic, Range = GraphRange.Automatic });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [-1]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(1), [0]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(2), [null]);
        history.GetValues(0).ToArray().Should().Equal(-1);
        history.GetValues(1).ToArray().Should().Equal(0);
        history.GetValues(2).ToArray().Should().Equal(new double?[] { null });
    }

    [TestMethod]
    public void Stack_RejectsNegativeValuesAndOverflowEvenWithMissingMembers()
    {
        GraphHistory history = new(new() { PlotMode = GraphPlotMode.Stacked }, 3);
        Action negative = () => history.AppendFrame(DateTimeOffset.UnixEpoch, [1, -1, null]);
        negative.Should().Throw<ArgumentOutOfRangeException>();
        Action overflow = () => history.AppendFrame(DateTimeOffset.UnixEpoch, [double.MaxValue, null, double.MaxValue]);
        overflow.Should().Throw<ArgumentOutOfRangeException>();
        history.Count.Should().Be(0);
        history.AppendFrame(DateTimeOffset.UnixEpoch, [1, null, 2]);
        history.Count.Should().Be(1);
    }

    [TestMethod]
    public void Configure_ShrinksAndExpandsWithoutResettingIndices()
    {
        GraphHistory history = Samples(capacity: 3);
        history.AppendFrames([Frame(1), Frame(2), Frame(3), Frame(4)]);
        history.Configure(history.Options with { Capacity = 2 }, 1);
        history.Count.Should().Be(2);
        history.GetValues(0).ToArray().Should().Equal(3);
        history.GetSampleIndex(0).Should().Be(2);
        history.Configure(history.Options with { Capacity = 4 }, 1);
        history.AppendFrame(null, [5]);
        history.GetSampleIndex(2).Should().Be(4);
        history.GetValues(2).ToArray().Should().Equal(5);
    }

    [TestMethod]
    public void ConfigureStacked_IgnoresFramesDroppedByTheSmallerCapacity()
    {
        GraphHistory history = Samples();
        history.AppendFrame(null, [-1]);
        history.AppendFrame(null, [2]);
        GraphOptions original = history.Options;
        Action configure = () => history.Configure(original with { PlotMode = GraphPlotMode.Stacked, Capacity = 2 }, 1);
        configure.Should().Throw<ArgumentOutOfRangeException>();
        history.Configure(original with { PlotMode = GraphPlotMode.Stacked, Capacity = 1 }, 1);
        history.Count.Should().Be(1);
        history.GetValues(0).ToArray().Should().Equal(2);
    }

    [TestMethod]
    public void InvalidConfigure_LeavesOptionsAndDataUnchanged()
    {
        GraphHistory history = Samples();
        history.AppendFrame(null, [-1]);
        GraphOptions original = history.Options;
        Action stacked = () => history.Configure(original with { PlotMode = GraphPlotMode.Stacked, Capacity = 1 }, 1);
        stacked.Should().Throw<ArgumentOutOfRangeException>();
        Action mode = () => history.Configure(original with { HorizontalMode = GraphHorizontalMode.Time }, 1);
        mode.Should().Throw<InvalidOperationException>();
        Action series = () => history.Configure(original, 2);
        series.Should().Throw<InvalidOperationException>();
        Action capacity = () => history.Configure(original with { Capacity = 0 }, 1);
        capacity.Should().Throw<ArgumentOutOfRangeException>();
        history.Options.Should().BeSameAs(original);
        history.GetValues(0).ToArray().Should().Equal(-1);
    }

    [TestMethod]
    public void EmptyHistory_AllowsModeAndSeriesCountChanges()
    {
        GraphHistory history = Samples();
        history.Configure(new(), 2);
        history.AppendFrame(DateTimeOffset.UnixEpoch, [1, 2]);
        history.Clear();
        history.Configure(new() { HorizontalMode = GraphHorizontalMode.Samples }, 1);
        history.AppendFrame(null, [3]);
        history.GetValues(0).ToArray().Should().Equal(3);
    }

    [TestMethod]
    public void ConfigureAllocationOverflow_DoesNotMutateHistory()
    {
        GraphHistory history = Samples(series: 2);
        history.AppendFrame(null, [1, 2]);
        GraphOptions original = history.Options;
        Action configure = () => history.Configure(original with { Capacity = int.MaxValue }, 2);
        configure.Should().Throw<OverflowException>();
        history.Options.Should().BeSameAs(original);
        history.Count.Should().Be(1);
        history.GetValues(0).ToArray().Should().Equal(1, 2);
    }

    [TestMethod]
    public void HistoryAccess_RejectsInvalidIndices()
    {
        GraphHistory history = Samples();
        Action empty = () => _ = history.GetTimestamp(0);
        empty.Should().Throw<ArgumentOutOfRangeException>();
        history.AppendFrame(null, [1]);
        Action negative = () => _ = history.GetSampleIndex(-1);
        negative.Should().Throw<ArgumentOutOfRangeException>();
        Action beyond = () => _ = history.GetValues(1).Length;
        beyond.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static GraphHistory Samples(int capacity = 600, int series = 1)
        => new(new() { HorizontalMode = GraphHorizontalMode.Samples, Capacity = capacity }, series);

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
