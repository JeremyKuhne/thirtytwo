// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;

namespace Windows.Controls;

[TestClass]
public class GraphLayoutTests
{
    [TestMethod]
    public void HiddenAnnotations_ConsumeNoPlotSpace()
    {
        GraphHistory history = new(new());
        history.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        RectangleF bounds = new(0.5f, 0.5f, 299, 199);
        GraphLayout layout = Build(history, [new() { Key = "value" }], bounds);
        layout.Plot.Should().Be(bounds);
        layout.Annotations.Should().BeEmpty();
    }

    [TestMethod]
    public void AllAnnotations_StayInsideClientAndLeaveAPlot()
    {
        GraphHistory history = new(new()
        {
            Title = "CPU",
            AxisTitle = "Utilization",
            ShowRangeLabels = true,
            ShowTickLabels = true,
            ShowHorizontalLabels = true,
            ShowLegend = true,
            ShowCurrentValues = true
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [12.5]);
        RectangleF bounds = new(0.5f, 0.5f, 799, 599);
        GraphLayout layout = Build(history, [new() { Key = "cpu", Name = "Processor", Unit = "%" }], bounds);
        layout.Plot.Left.Should().BeGreaterThan(bounds.Left);
        layout.Plot.Top.Should().BeGreaterThan(bounds.Top);
        layout.Plot.Bottom.Should().BeLessThan(bounds.Bottom);
        layout.Annotations.Select(annotation => annotation.Text).Should().Contain("CPU").And.Contain("Processor: 12.5 %");
        foreach (GraphAnnotation annotation in layout.Annotations)
        {
            annotation.Bounds.Left.Should().BeGreaterThanOrEqualTo(bounds.Left);
            annotation.Bounds.Right.Should().BeLessThanOrEqualTo(bounds.Right);
            annotation.Bounds.Top.Should().BeGreaterThanOrEqualTo(bounds.Top);
            annotation.Bounds.Bottom.Should().BeLessThanOrEqualTo(bounds.Bottom);
        }
    }

    [TestMethod]
    public void TinyControl_SuppressesLabelsBeforeSacrificingThePlot()
    {
        GraphHistory history = new(new()
        {
            Title = "A long title",
            ShowRangeLabels = true,
            ShowTickLabels = true,
            ShowHorizontalLabels = true,
            ShowLegend = true,
            ShowCurrentValues = true
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        RectangleF bounds = new(0.5f, 0.5f, 4, 4);
        GraphLayout layout = Build(history, [new() { Key = "cpu" }], bounds);
        layout.Plot.Should().Be(bounds);
        layout.Annotations.Should().BeEmpty();
    }

    [TestMethod]
    public void CurrentValues_ShowNewestMissingMarkerInsteadOfOlderValue()
    {
        GraphHistory history = new(new() { ShowCurrentValues = true });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(1), [null]);
        GraphLayout layout = Build(history, [new() { Key = "cpu" }], new(0.5f, 0.5f, 299, 199));
        layout.Annotations.Select(annotation => annotation.Text).Should().Contain("cpu: Unavailable");
    }

    [TestMethod]
    public void TruncatedLegend_ReportsOmittedRowsWithoutChangingSeries()
    {
        GraphHistory history = new(new() { ShowLegend = true }, 20);
        GraphSeriesOptions[] series = Enumerable.Range(0, 20).Select(i => new GraphSeriesOptions { Key = $"s{i}" }).ToArray();
        history.AppendFrame(DateTimeOffset.UnixEpoch, Enumerable.Repeat<double?>(1, 20).ToArray());
        GraphLayout layout = Build(history, series, new(0.5f, 0.5f, 299, 79));
        layout.Annotations.Last().Text.Should().StartWith("... (");
        history.SeriesCount.Should().Be(20);
        layout.Plot.Height.Should().BeGreaterThanOrEqualTo(24);
    }

    [TestMethod]
    public void TickLabels_DoNotOverlap()
    {
        // The ticks at 10 and 10.5 are too close together for both to have labels.
        GraphHistory history = new(new()
        {
            ShowTickLabels = true,
            Scale = GraphScale.Logarithmic,
            Range = new(1, 10.5)
        });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [5]);
        GraphLayout layout = Build(history, [new() { Key = "cpu" }], new(0.5f, 0.5f, 299, 159));
        GraphAnnotation[] labels = layout.Annotations.OrderBy(annotation => annotation.Bounds.Top).ToArray();
        layout.Ticks.Length.Should().Be(3);
        labels.Length.Should().Be(2);
        for (int i = 1; i < labels.Length; i++)
        {
            labels[i].Bounds.Top.Should().BeGreaterThanOrEqualTo(labels[i - 1].Bounds.Bottom);
        }
    }

    [TestMethod]
    [DataRow(1.25f)]
    [DataRow(1.5f)]
    [DataRow(1.75f)]
    [DataRow(2.25f)]
    public void TickLabels_FitWhenThePlotIsBarelyOneLineHigh(float scale)
    {
        GraphHistory history = new(new() { ShowTickLabels = true });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        for (int pixels = 2; pixels < 100; pixels++)
        {
            RectangleF bounds = new(0.5f / scale, 0.5f / scale, 299 / scale, (pixels - 1) / scale);
            GraphLayout layout = Build(history, [new() { Key = "cpu" }], bounds, scale);
            foreach (GraphAnnotation label in layout.Annotations)
            {
                label.Bounds.Top.Should().BeGreaterThanOrEqualTo(layout.Plot.Top);
            }
        }
    }

    [TestMethod]
    public void Elision_RespectsUnicodeTextElements()
    {
        string text = "A\u0301B\U0001F600CDXYZ";
        string elided = GraphLayoutBuilder.Elide(text, 42, Measure);
        elided.Should().Be("A\u0301B\U0001F600...");
        GraphLayoutBuilder.Elide(text, 7, Measure).Should().BeEmpty();
        GraphLayoutBuilder.Elide(text, 1000, Measure).Should().Be(text);
    }

    [TestMethod]
    [DataRow(1f)]
    [DataRow(1.5f)]
    [DataRow(2f)]
    public void PlotBorder_IsAlignedToPhysicalPixelCenters(float scale)
    {
        GraphHistory history = new(new() { Title = "CPU" });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        RectangleF bounds = new(0.7f / scale, 0.8f / scale, 299.4f / scale, 199.3f / scale);
        GraphLayout layout = Build(history, [new() { Key = "cpu" }], bounds, scale);
        foreach (float coordinate in new[] { layout.Plot.Left, layout.Plot.Right, layout.Plot.Top, layout.Plot.Bottom })
        {
            float value = (coordinate * scale) - 0.5f;
            value.Should().BeApproximately(MathF.Round(value), 0.0001f);
        }
    }

    [TestMethod]
    public void EmptyLogDomain_HasVisibleStatusText()
    {
        GraphHistory history = new(new() { Scale = GraphScale.Logarithmic, Range = GraphRange.Automatic });
        history.AppendFrame(DateTimeOffset.UnixEpoch, [0]);
        GraphLayout layout = Build(history, [new() { Key = "cpu" }], new(0.5f, 0.5f, 299, 199));
        layout.Annotations.Select(annotation => annotation.Text).Should().Contain("No plottable data");
    }

    private static GraphLayout Build(GraphHistory history, GraphSeriesOptions[] series, RectangleF bounds, float scale = 1)
    {
        GraphRange range = GraphMapping.ResolveRange(history, out bool hasData);
        return GraphLayoutBuilder.Build(history, series, bounds, range, hasData, 12, scale, CultureInfo.InvariantCulture, Measure);
    }

    private static SizeF Measure(string text) => new(StringInfo.ParseCombiningCharacters(text).Length * 7, 12);
}
