// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows.Controls;

[TestClass]
public class GraphMappingTests
{
    [TestMethod]
    public void PartialSampleHistory_IsRightAlignedWithoutStretching()
    {
        GraphHistory history = new(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 5
        });
        history.AppendFrames([Frame(1), Frame(2)]);
        GraphMapping.GetHorizontalPosition(history, 0).Should().Be(0.75);
        GraphMapping.GetHorizontalPosition(history, 1).Should().Be(1);
    }

    [TestMethod]
    public void TimeMapping_UsesElapsedUtcTimeAndExactEndpoints()
    {
        GraphHistory history = new(new() { VisibleDuration = TimeSpan.FromSeconds(10) });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [1]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(5).ToOffset(TimeSpan.FromHours(2)), [2]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [3]);
        GraphMapping.GetHorizontalPosition(history, 0).Should().Be(0);
        GraphMapping.GetHorizontalPosition(history, 1).Should().Be(0.5);
        GraphMapping.GetHorizontalPosition(history, 2).Should().Be(1);
    }

    [TestMethod]
    public void TimeMapping_DoesNotSubtractDurationFromMinimumTimestamp()
    {
        GraphHistory history = new(new() { VisibleDuration = TimeSpan.MaxValue });
        history.AppendFrame(DateTimeOffset.MinValue, [1]);
        GraphMapping.GetHorizontalPosition(history, 0).Should().Be(1);
    }

    [TestMethod]
    public void FirstVisibleFrame_ExcludesOlderHistoryAndIncludesExactBoundary()
    {
        GraphHistory history = Samples(visible: 3);
        GraphMapping.GetFirstVisibleFrame(history).Should().Be(0);
        history.AppendFrames([Frame(1), Frame(2), Frame(3), Frame(4), Frame(5)]);
        GraphMapping.GetFirstVisibleFrame(history).Should().Be(2);
        GraphMapping.GetHorizontalPosition(history, 2).Should().Be(0);
    }

    [TestMethod]
    public void LinearAutoRange_IncludesZeroAndRoundsOutward()
    {
        GraphHistory history = Samples();
        history.AppendFrames([Frame(-3), Frame(17)]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(-5, 20));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void LinearEmptyAndZeroRanges_UseZeroToOne()
    {
        GraphHistory history = Samples();
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(0, 1));
        hasData.Should().BeFalse();
        history.AppendFrame(null, [0]);
        GraphMapping.ResolveRange(history, out hasData).Should().Be(new GraphRange(0, 1));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void AutoRange_ContractsWhenExtremaLeaveTheViewport()
    {
        GraphHistory history = Samples(visible: 2);
        history.AppendFrames([Frame(1000), Frame(2)]);
        GraphMapping.ResolveRange(history, out _).Should().Be(new GraphRange(0, 1000));
        history.AppendFrame(null, [3]);
        GraphMapping.ResolveRange(history, out _).Should().Be(new GraphRange(0, 5));
    }

    [TestMethod]
    public void AutoRange_IncludesInterpolatedViewportBoundary_NotOffscreenExtremum()
    {
        GraphHistory history = new(new()
        {
            Range = GraphRange.Automatic,
            VisibleDuration = TimeSpan.FromSeconds(5)
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [100]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [0]);
        GraphMapping.ResolveRange(history, out _).Should().Be(new GraphRange(0, 50));
    }

    [TestMethod]
    public void BoundaryInterpolation_DoesNotBridgeMissingValues()
    {
        GraphHistory history = new(new()
        {
            Range = GraphRange.Automatic,
            VisibleDuration = TimeSpan.FromSeconds(5)
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [100]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [null]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(0, 1));
        hasData.Should().BeFalse();
    }

    [TestMethod]
    public void StackedRange_UsesTotalsAndBreaksEntireMissingFrames()
    {
        GraphHistory history = new(new()
        {
            PlotMode = GraphPlotMode.Stacked,
            Range = GraphRange.Automatic,
            HorizontalMode = GraphHorizontalMode.Samples
        }, 2);
        history.AppendFrames([Frame(6, 6), Frame(1000, null)]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(0, 20));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void LogarithmicRange_ExcludesNonpositiveValuesAndMissingValues()
    {
        GraphHistory history = Logarithmic();
        history.AppendFrames([Frame(-1), Frame(0), Frame((double?)null), Frame(2), Frame(45)]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(1, 100));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void LogarithmicEmptyDomain_HasExplicitNoDataState()
    {
        GraphHistory history = Logarithmic();
        history.AppendFrames([Frame(-1), Frame(0), Frame((double?)null)]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(1, 10));
        hasData.Should().BeFalse();
    }

    [TestMethod]
    public void LogarithmicSingleDecade_AddsADecadeOnEitherSide()
    {
        GraphHistory history = Logarithmic();
        history.AppendFrame(null, [100]);
        GraphMapping.ResolveRange(history, out _).Should().Be(new GraphRange(10, 1000));
    }

    [TestMethod]
    public void LogarithmicBoundary_InterpolatesInLogSpace()
    {
        GraphHistory history = new(new()
        {
            Range = GraphRange.Automatic,
            Scale = GraphScale.Logarithmic,
            VisibleDuration = TimeSpan.FromSeconds(5)
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [10000]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [1]);
        GraphMapping.ResolveRange(history, out _).Should().Be(new GraphRange(1, 100));
    }

    [TestMethod]
    public void FixedRange_PreservesBoundsAndRawValues()
    {
        GraphHistory history = new(new() { HorizontalMode = GraphHorizontalMode.Samples });
        history.AppendFrame(null, [200]);
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(0, 100));
        hasData.Should().BeTrue();
        history.GetValues(0)[0].Should().Be(200);
        GraphMapping.NormalizeValue(200, new(0, 100), GraphScale.Linear).Should().Be(1);
        GraphMapping.NormalizeValue(-200, new(0, 100), GraphScale.Linear).Should().Be(0);
    }

    [TestMethod]
    public void ExtremeFiniteRanges_StayFiniteAndContainTheData()
    {
        GraphHistory linear = Samples();
        linear.AppendFrames([Frame(-double.MaxValue), Frame(double.MaxValue)]);
        GraphRange range = GraphMapping.ResolveRange(linear, out _);
        range.Should().Be(new GraphRange(-double.MaxValue, double.MaxValue));
        GraphMapping.NormalizeValue(0, range, GraphScale.Linear).Should().Be(0.5);

        GraphHistory logarithmic = Logarithmic();
        logarithmic.AppendFrames([Frame(double.Epsilon), Frame(double.MaxValue)]);
        range = GraphMapping.ResolveRange(logarithmic, out _);
        range.Minimum.Should().Be(double.Epsilon);
        range.Maximum.Should().Be(double.MaxValue);
        double position = GraphMapping.NormalizeValue(1, range, GraphScale.Logarithmic);
        position.Should().BeGreaterThan(0).And.BeLessThan(1);
        double.IsFinite(position).Should().BeTrue();
    }

    [TestMethod]
    public void SubnormalLinearAndLogarithmicValues_HaveUsableBounds()
    {
        GraphHistory linear = Samples();
        linear.AppendFrame(null, [double.Epsilon]);
        GraphRange range = GraphMapping.ResolveRange(linear, out _);
        range.Minimum.Should().Be(0);
        range.Maximum.Should().BeGreaterThanOrEqualTo(double.Epsilon);
        GraphMapping.NormalizeValue(double.Epsilon, range, GraphScale.Linear).Should().Be(1);

        GraphHistory logarithmic = Logarithmic();
        logarithmic.AppendFrame(null, [double.Epsilon]);
        range = GraphMapping.ResolveRange(logarithmic, out _);
        range.Minimum.Should().Be(double.Epsilon);
        range.Maximum.Should().BeGreaterThan(range.Minimum);
    }

    [TestMethod]
    [DataRow(1e-323)]
    [DataRow(1e-322)]
    [DataRow(1e-320)]
    [DataRow(1e-308)]
    [DataRow(1e308)]
    [DataRow(double.MaxValue)]
    public void ConstantLogarithmicValues_AlwaysProduceDistinctFiniteBounds(double value)
    {
        GraphHistory history = Logarithmic();
        history.AppendFrame(null, [value]);
        GraphRange range = GraphMapping.ResolveRange(history, out bool hasData);
        hasData.Should().BeTrue();
        range.Minimum.Should().BePositive().And.BeLessThanOrEqualTo(value);
        range.Maximum.Should().BeGreaterThan(range.Minimum).And.BeGreaterThanOrEqualTo(value);
        double.IsFinite(range.Maximum).Should().BeTrue();
    }

    [TestMethod]
    public void Normalization_UsesLinearAndLogarithmicTransforms()
    {
        GraphMapping.NormalizeValue(5, new(0, 10), GraphScale.Linear).Should().Be(0.5);
        GraphMapping.NormalizeValue(10, new(1, 100), GraphScale.Logarithmic).Should().BeApproximately(0.5, 1e-14);
        double minimum = 1e300;
        double maximum = Math.BitIncrement(Math.BitIncrement(minimum));
        double value = Math.BitIncrement(minimum);
        double position = GraphMapping.NormalizeValue(value, new(minimum, maximum), GraphScale.Logarithmic);
        double.IsFinite(position).Should().BeTrue();
        position.Should().BeApproximately(0.5, 1e-14);
    }

    [TestMethod]
    [DataRow(1e-300)]
    [DataRow(1e-10)]
    [DataRow(1e100)]
    [DataRow(1e300)]
    public void LogarithmicBounds_EncloseValuesAdjacentToPowersOfTen(double power)
    {
        double minimum = Math.BitDecrement(power);
        double maximum = Math.BitIncrement(power);
        GraphHistory history = Logarithmic();
        history.AppendFrames([Frame(minimum), Frame(maximum)]);
        GraphRange range = GraphMapping.ResolveRange(history, out _);
        range.Minimum.Should().BeLessThan(minimum);
        range.Maximum.Should().BeGreaterThan(maximum);
    }

    [TestMethod]
    public void BoundaryInterpolation_AcrossExtremeSignedValuesStaysFinite()
    {
        GraphHistory history = new(new()
        {
            Range = GraphRange.Automatic,
            VisibleDuration = TimeSpan.FromSeconds(5)
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [-double.MaxValue]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [double.MaxValue]);
        GraphRange range = GraphMapping.ResolveRange(history, out bool hasData);
        range.Should().Be(new GraphRange(0, double.MaxValue));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void CurrentRawValues_DoNotReuseLastNonmissingFrame()
    {
        GraphHistory history = Samples();
        history.AppendFrames([Frame(25), Frame((double?)null)]);
        history.GetValues(history.Count - 1)[0].Should().BeNull();
        GraphMapping.ResolveRange(history, out bool hasData).Should().Be(new GraphRange(0, 50));
        hasData.Should().BeTrue();
    }

    [TestMethod]
    public void Normalization_RejectsInvalidInputs()
    {
        Action automatic = () => GraphMapping.NormalizeValue(1, GraphRange.Automatic, GraphScale.Linear);
        automatic.Should().Throw<ArgumentOutOfRangeException>();
        Action nonfinite = () => GraphMapping.NormalizeValue(double.NaN, new(0, 1), GraphScale.Linear);
        nonfinite.Should().Throw<ArgumentOutOfRangeException>();
        Action logZero = () => GraphMapping.NormalizeValue(0, new(1, 10), GraphScale.Logarithmic);
        logZero.Should().Throw<ArgumentOutOfRangeException>();
        Action invalidRange = () => GraphMapping.NormalizeValue(1, default, GraphScale.Linear);
        invalidRange.Should().Throw<ArgumentOutOfRangeException>();
        Action invalidScale = () => GraphMapping.NormalizeValue(1, new(0, 10), (GraphScale)99);
        invalidScale.Should().Throw<ArgumentOutOfRangeException>();
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(double.NaN, 1)]
    [DataRow(0, double.PositiveInfinity)]
    public void FixedRange_RejectsInvalidBounds(double minimum, double maximum)
    {
        Action create = () => _ = new GraphRange(minimum, maximum);
        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static GraphHistory Samples(int visible = 60) => new(new()
    {
        HorizontalMode = GraphHorizontalMode.Samples,
        VisibleSampleCount = visible,
        Range = GraphRange.Automatic
    });

    private static GraphHistory Logarithmic() => new(new()
    {
        HorizontalMode = GraphHorizontalMode.Samples,
        Scale = GraphScale.Logarithmic,
        Range = GraphRange.Automatic
    });

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
