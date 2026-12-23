// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Gdi;

namespace Windows.Controls;

[TestClass]
public class GraphPresentationTests
{
    [STATestMethod]
    public void Annotations_RenderAndReuseDirectWriteLayoutsBetweenUnchangedPaints()
    {
        using Window window = new(new Rectangle(0, 0, 800, 600));
        using GraphControl graph = new(new Rectangle(0, 0, 640, 480), window);
        graph.Configure(new()
        {
            Title = "CPU",
            AxisTitle = "Utilization",
            ShowRangeLabels = true,
            ShowTickLabels = true,
            ShowHorizontalLabels = true,
            ShowLegend = true,
            ShowCurrentValues = true,
            Culture = CultureInfo.GetCultureInfo("fr-FR")
        }, [new() { Key = "cpu", Unit = "%" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [12.5]);
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = graph.TestAccessor.Dynamic;
        var layouts = (List<(GraphAnnotation Annotation, TextLayout Layout)>)accessor._annotationLayouts;
        layouts.Select(item => item.Annotation.Text).Should().Contain("CPU").And.Contain("cpu: 12,5 %");
        TextLayout retained = layouts[0].Layout;
        graph.SendMessage(MessageType.Paint);
        ((List<(GraphAnnotation Annotation, TextLayout Layout)>)accessor._annotationLayouts)[0].Layout.Should().BeSameAs(retained);
        graph.SetFont("Segoe UI", 14);
        graph.SendMessage(MessageType.Paint);
        ((List<(GraphAnnotation Annotation, TextLayout Layout)>)accessor._annotationLayouts)[0].Layout.Should().NotBeSameAs(retained);
    }

    [STATestMethod]
    public void CultureAndSeriesChanges_AreCopiedIntoPresentation()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        graph.Configure(new() { Culture = culture, ShowCurrentValues = true }, [new() { Key = "cpu", Unit = "%" }]);
        culture.NumberFormat.NumberDecimalSeparator = ".";
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [12.5]);
        graph.SendMessage(MessageType.Paint);
        graph.Options.Culture!.IsReadOnly.Should().BeTrue();
        dynamic accessor = graph.TestAccessor.Dynamic;
        var layouts = (List<(GraphAnnotation Annotation, TextLayout Layout)>)accessor._annotationLayouts;
        layouts.Select(item => item.Annotation.Text).Should().Contain("cpu: 12,5 %");
    }

    [STATestMethod]
    public void ThrowingFormatter_PropagatesAndDoesNotLeaveNativeDrawingOpen()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        GraphOptions options = new() { ShowCurrentValues = true };
        graph.Configure(options,
            [new() { Key = "cpu", ValueFormatter = (_, _) => throw new InvalidOperationException("Expected formatter failure.") }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        Action paint = () => graph.SendMessage(MessageType.Paint);
        paint.Should().Throw<InvalidOperationException>().WithMessage("Expected formatter failure.");
        graph.FrameCount.Should().Be(1);
        graph.Configure(options, [new() { Key = "cpu" }]);
        paint.Should().NotThrow();
    }

    [STATestMethod]
    public void ReentrantFormatter_CannotMutateHistory()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        graph.Configure(new() { ShowCurrentValues = true },
        [
            new()
            {
                Key = "cpu",
                ValueFormatter = (_, _) =>
                {
                    graph.Clear();
                    return "incorrect";
                }
            }
        ]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        Action paint = () => graph.SendMessage(MessageType.Paint);
        paint.Should().Throw<InvalidOperationException>().WithMessage("*reenter*");
        graph.FrameCount.Should().Be(1);
        graph.CurrentValues[0].Should().Be(25);
    }

    [STATestMethod]
    public void InvalidFormatConfiguration_DoesNotMutateSettingsOrData()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        GraphOptions original = graph.Options;
        Action configure = () => graph.Configure(original with { AxisValueFormat = "Q" }, graph.Series);
        configure.Should().Throw<FormatException>();
        Action series = () => graph.Configure(original, [new() { Key = "value", ValueFormat = "Q" }]);
        series.Should().Throw<FormatException>();
        graph.Options.Should().BeSameAs(original);
        graph.FrameCount.Should().Be(1);
    }

    [STATestMethod]
    public void DisposalFromFormatter_DoesNotReachDisposedNativeResources()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        graph.Configure(new() { ShowCurrentValues = true },
        [
            new()
            {
                Key = "cpu",
                ValueFormatter = (_, _) =>
                {
                    graph.Dispose();
                    return "disposed";
                }
            }
        ]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        Action paint = () => graph.SendMessage(MessageType.Paint);
        paint.Should().Throw<ObjectDisposedException>();
        graph.Handle.Should().Be(HWND.Null);
    }

    [STATestMethod]
    public void DisposalFromPaintMessageHandler_DoesNotReachDisposedNativeResources()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
        graph.MessageHandler += (_, _, message, _, _) =>
        {
            if (message == MessageType.Paint)
            {
                graph.Dispose();
                return (LRESULT)0;
            }

            return null;
        };
        Action paint = () => graph.SendMessage(MessageType.Paint);
        paint.Should().NotThrow();
        graph.Handle.Should().Be(HWND.Null);
    }

    [STATestMethod]
    public void Hover_UsesRealFramesWithoutAcquiringFocusAndRecomputesAfterRollover()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.Configure(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 3,
            Capacity = 3,
            EnableHover = true
        }, [new() { Key = "cpu" }]);
        graph.AppendFrames([Frame(10), Frame(20), Frame(30)]);
        window.ShowWindow(ShowWindowCommand.NoActivate);
        graph.SendMessage(MessageType.Paint);
        HWND focus = PInvoke.GetFocus();
        graph.SendMessage(MessageType.MouseMove, default, (LPARAM)((60 << 16) | 120));
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = graph.TestAccessor.Dynamic;
        ((int)accessor._hoverFrame).Should().Be(1);
        ((string[])accessor._hoverLines).Should().Equal("1", "cpu: 20");
        PInvoke.GetFocus().Should().Be(focus);
        Window popup = (Window)accessor._hoverWindow;
        ((bool)PInvoke.IsWindowVisible(popup.Handle)).Should().BeTrue();
        popup.SendMessage(MessageType.Paint);
        popup.SendMessage(MessageType.NonClientHitTest).Value.Should().Be(PInvoke.HTTRANSPARENT);
        graph.AppendFrame([40]);
        graph.SendMessage(MessageType.Paint);
        ((string[])accessor._hoverLines).Should().Equal("2", "cpu: 30");
        graph.SendMessage(MessageType.MouseLeave);
        ((int)accessor._hoverFrame).Should().Be(-1);
        ((bool)PInvoke.IsWindowVisible(popup.Handle)).Should().BeFalse();
    }

    [STATestMethod]
    [DataRow(MessageType.Move, 0)]
    [DataRow(MessageType.Enable, 0)]
    public void HidingHover_RepaintsToEraseTheCrosshair(MessageType message, int wParam)
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        int paints = 0;
        graph.MessageHandler += (_, _, received, _, _) =>
        {
            paints += received == MessageType.Paint ? 1 : 0;
            return null;
        };
        window.ShowWindow(ShowWindowCommand.NoActivate);
        graph.Configure(new() { EnableHover = true }, [new() { Key = "cpu" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        graph.SendMessage(MessageType.MouseMove, default, (LPARAM)((60 << 16) | 120));
        graph.UpdateWindow();
        int before = paints;
        graph.SendMessage(message, (WPARAM)(nuint)wParam);
        graph.UpdateWindow();
        paints.Should().Be(before + 1);

        // There is nothing left to erase.
        graph.SendMessage(message, (WPARAM)(nuint)wParam);
        graph.UpdateWindow();
        paints.Should().Be(before + 1);
    }

    [STATestMethod]
    public void DisablingHover_HidesAndClearsExistingFeedback()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.Configure(new() { EnableHover = true }, [new() { Key = "cpu" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        window.ShowWindow(ShowWindowCommand.NoActivate);
        graph.SendMessage(MessageType.Paint);
        graph.SendMessage(MessageType.MouseMove, default, (LPARAM)((60 << 16) | 120));
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = graph.TestAccessor.Dynamic;
        ((int)accessor._hoverFrame).Should().Be(0);
        Window popup = (Window)accessor._hoverWindow;
        ((bool)PInvoke.IsWindowVisible(popup.Handle)).Should().BeTrue();
        graph.Configure(graph.Options with { EnableHover = false }, graph.Series);
        ((int)accessor._hoverFrame).Should().Be(-1);
        ((string[])accessor._hoverLines).Should().BeEmpty();
        ((bool)PInvoke.IsWindowVisible(popup.Handle)).Should().BeFalse();
    }

    [STATestMethod]
    public void Hover_RecreatesAPopupThatWindowsDestroyed()
    {
        using Window window = new(new Rectangle(0, 0, 400, 300));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.Configure(new() { EnableHover = true }, [new() { Key = "cpu" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        window.ShowWindow(ShowWindowCommand.NoActivate);
        graph.SendMessage(MessageType.MouseMove, default, (LPARAM)((60 << 16) | 120));
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = graph.TestAccessor.Dynamic;
        Window popup = (Window)accessor._hoverWindow;
        ((bool)PInvoke.DestroyWindow(popup.Handle)).Should().BeTrue();
        graph.SendMessage(MessageType.Paint);
        Window replacement = (Window)accessor._hoverWindow;
        replacement.Should().NotBeSameAs(popup);
        ((bool)PInvoke.IsWindowVisible(replacement.Handle)).Should().BeTrue();
    }

    [STATestMethod]
    public void GdiFontConversion_NormalizesPhysicalMetricsToDips()
    {
        using HFONT small = HFONT.CreateFont(typeface: "Segoe UI", height: HFONT.GetHeightForDpi(12, 96));
        using HFONT large = HFONT.CreateFont(typeface: "Segoe UI", height: HFONT.GetHeightForDpi(12, 144));
        using TextFormat format96 = new(small, DrawTextFormat.SingleLine, 96);
        using TextFormat format144 = new(large, DrawTextFormat.SingleLine, 144);
        using TextLayout first = new("CPU 12.5 %", format96, 1000, 1000);
        using TextLayout second = new("CPU 12.5 %", format144, 1000, 1000);
        second.Measure().Width.Should().BeApproximately(first.Measure().Width, 0.01f);
        second.Measure().Height.Should().BeApproximately(first.Measure().Height, 0.01f);
        Action invalid = () => _ = new TextFormat(small, DrawTextFormat.SingleLine, float.NaN);
        invalid.Should().Throw<ArgumentOutOfRangeException>();
        second.Dispose();
        Action disposed = () => second.Measure();
        disposed.Should().Throw<ObjectDisposedException>();
    }

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
