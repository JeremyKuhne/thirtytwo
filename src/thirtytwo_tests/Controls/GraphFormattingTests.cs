// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;

namespace Windows.Controls;

[TestClass]
public class GraphFormattingTests
{
    [TestMethod]
    public void DefaultValues_RespectCultureUnitsAndNumericFormat()
    {
        GraphSeriesOptions series = new() { Key = "cpu", Unit = "%", ValueFormat = "0.00" };
        GraphFormatting.Value(new(), series, 12.5, CultureInfo.GetCultureInfo("fr-FR")).Should().Be("12,50 %");
        GraphFormatting.Value(new(), series, 12.5, CultureInfo.GetCultureInfo("en-US")).Should().Be("12.50 %");
    }

    [TestMethod]
    public void CustomFormatter_ReceivesRawValueAndCultureWithoutDuplicatingUnits()
    {
        CultureInfo culture = CultureInfo.GetCultureInfo("de-DE");
        GraphSeriesOptions series = new()
        {
            Key = "cpu",
            Unit = "%",
            ValueFormatter = (value, received) =>
            {
                value.Should().Be(123.5);
                received.Should().BeSameAs(culture);
                return "custom unit";
            }
        };
        GraphFormatting.Value(new(), series, 123.5, culture).Should().Be("custom unit");
    }

    [TestMethod]
    public void MissingValues_UseLocalizableTextWithoutInvokingCustomFormatter()
    {
        GraphOptions options = new() { UnavailableText = "indisponible" };
        GraphSeriesOptions series = new() { Key = "cpu", ValueFormatter = (_, _) => throw new InvalidOperationException() };
        GraphFormatting.Value(options, series, null, CultureInfo.InvariantCulture).Should().Be("indisponible");
    }

    [TestMethod]
    public void NonpositiveLogarithmicValues_AreReportedRatherThanClamped()
    {
        GraphOptions options = new() { Scale = GraphScale.Logarithmic, LogDomainText = "not positive" };
        GraphSeriesOptions series = new() { Key = "cpu", Unit = "W" };
        GraphFormatting.Value(options, series, -12, CultureInfo.InvariantCulture).Should().Be("-12 W (not positive)");
        GraphFormatting.Value(options, series, 0, CultureInfo.InvariantCulture).Should().Be("0 W (not positive)");
    }

    [TestMethod]
    public void AxisFormatting_IsIndependentAndDoesNotAppendCustomUnits()
    {
        GraphOptions options = new() { AxisValueFormat = "0.0", AxisUnit = "W" };
        GraphFormatting.Axis(options, 2.5, CultureInfo.GetCultureInfo("fr-FR")).Should().Be("2,5 W");
        options = options with { AxisValueFormatter = (_, _) => "axis result" };
        GraphFormatting.Axis(options, 2.5, CultureInfo.InvariantCulture).Should().Be("axis result");
    }

    [TestMethod]
    public void Timestamps_UseSelectedZoneAndCulture()
    {
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("GraphTest", TimeSpan.FromHours(2), "GraphTest", "GraphTest");
        GraphHistory history = new(new()
        {
            TimeZone = zone,
            TimestampFormat = "yyyy-MM-dd HH:mm zzz"
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [1]);
        GraphFormatting.Position(history, 0, CultureInfo.InvariantCulture).Should().Be("1970-01-01 02:00 +02:00");
    }

    [TestMethod]
    public void TimestampCallback_ReceivesConvertedInstant()
    {
        GraphHistory history = new(new()
        {
            TimeZone = TimeZoneInfo.Utc,
            TimestampFormatter = (instant, _) =>
            {
                instant.Offset.Should().Be(TimeSpan.Zero);
                instant.Should().Be(DateTimeOffset.UnixEpoch);
                return "instant";
            }
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(-3)), [1]);
        GraphFormatting.Position(history, 0, CultureInfo.InvariantCulture).Should().Be("instant");
    }

    [TestMethod]
    public void ElapsedAndIndexFormatting_UseTheirOwnHooks()
    {
        CultureInfo culture = CultureInfo.GetCultureInfo("fr-FR");
        GraphFormatting.Elapsed(new(), TimeSpan.FromSeconds(1.5), culture).Should().Be("1,5 s");
        GraphOptions options = new()
        {
            ElapsedTimeFormatter = (elapsed, _) => $"{elapsed.Ticks} ticks",
            SampleIndexFormatter = (index, _) => $"sample {index}"
        };
        GraphFormatting.Elapsed(options, TimeSpan.FromTicks(5), culture).Should().Be("5 ticks");
        GraphFormatting.Index(options, -5, culture).Should().Be("sample -5");
    }

    [TestMethod]
    public void StackedHover_ShowsIndividualValuesAndTotal()
    {
        GraphHistory history = new(new()
        {
            PlotMode = GraphPlotMode.Stacked,
            HorizontalMode = GraphHorizontalMode.Samples,
            AxisUnit = "W"
        }, 2);
        GraphSeriesOptions[] series = [new() { Key = "a", Unit = "W" }, new() { Key = "b", Name = "Second", Unit = "W" }];
        history.AppendFrame(null, [10, 20]);
        GraphFormatting.Hover(history, series, 0, CultureInfo.InvariantCulture)
            .Should().Equal("0", "a: 10 W", "Second: 20 W", "Total: 30 W");
        history.AppendFrame(null, [10, null]);
        GraphFormatting.Hover(history, series, 1, CultureInfo.InvariantCulture)[^1].Should().Be("Total: Unavailable");
    }

    [TestMethod]
    public void CultureSnapshot_IsIndependentOfLaterCallerMutation()
    {
        CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        GraphOptions snapshot = new GraphOptions { Culture = culture }.Snapshot();
        culture.NumberFormat.NumberDecimalSeparator = ".";
        snapshot.Culture!.IsReadOnly.Should().BeTrue();
        snapshot.Culture.NumberFormat.NumberDecimalSeparator.Should().Be(",");
        GraphFormatting.Axis(snapshot with { AxisValueFormat = "0.0" }, 1.5, snapshot.Culture).Should().Be("1,5");
    }

    [TestMethod]
    public void NullFormatterOutput_IsAnExplicitFailure()
    {
        GraphSeriesOptions series = new() { Key = "cpu", ValueFormatter = (_, _) => null! };
        Action format = () => GraphFormatting.Value(new(), series, 1, CultureInfo.InvariantCulture);
        format.Should().Throw<InvalidOperationException>();
        Action axis = () => GraphFormatting.Axis(new() { AxisValueFormatter = (_, _) => null! }, 1, CultureInfo.InvariantCulture);
        axis.Should().Throw<InvalidOperationException>();
    }
}
