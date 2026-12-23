// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Windows.Controls;

[TestClass]
public class GraphControlTests
{
    [TestMethod]
    [DoNotParallelize]
    public void ConcurrentControls_ShareOneDirect2dFactory()
    {
        dynamic accessor = typeof(Application).TestAccessor.Dynamic;
        Direct2dFactory? original = accessor.s_direct2dFactory;
        try
        {
            for (int round = 0; round < 20; round++)
            {
                accessor.s_direct2dFactory = null;
                Direct2dFactory[] factories = new Direct2dFactory[8];
                using Barrier barrier = new(factories.Length);
                Thread[] threads = Enumerable.Range(0, factories.Length).Select(i => new Thread(() =>
                {
                    barrier.SignalAndWait();
                    factories[i] = Application.Direct2dFactory;
                })).ToArray();
                Array.ForEach(threads, thread => thread.Start());
                Array.ForEach(threads, thread => thread.Join());
                factories.Distinct().Should().ContainSingle();
                factories[0].Dispose();
            }
        }
        finally
        {
            accessor.s_direct2dFactory = original;
        }
    }

    [STATestMethod]
    public void DefaultsAndConfiguration_WorkBeforeMessageLoopStarts()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.FrameCount.Should().Be(0);
        graph.Options.Should().Be(new GraphOptions());
        graph.Series[0].Key.Should().Be("value");
        graph.CurrentValues.IsEmpty.Should().BeTrue();
        graph.Configure(new() { HorizontalMode = GraphHorizontalMode.Samples }, [new() { Key = "cpu" }]);
        graph.AppendFrame([25]);
        graph.FrameCount.Should().Be(1);
        graph.CurrentValues[0].Should().Be(25);
        graph.Series[0].Key.Should().Be("cpu");
    }

    [STATestMethod]
    public void Configure_CopiesSeriesAndPreservesHistoryForStylingChanges()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        GraphSeriesOptions[] series = [new() { Key = "cpu", Name = "CPU" }];
        graph.Configure(new(), series);
        series[0] = new() { Key = "other" };
        graph.Series[0].Key.Should().Be("cpu");
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        graph.Configure(graph.Options with { Presentation = GraphPresentation.Compact },
            [graph.Series[0] with { Name = "Processor", Color = Color.Red }]);
        graph.FrameCount.Should().Be(1);
        graph.Series[0].Name.Should().Be("Processor");
        graph.CurrentValues[0].Should().Be(25);
    }

    [STATestMethod]
    public void InvalidConfigurationAndSeriesReordering_AreAtomic()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.Configure(new(), [new() { Key = "a" }, new() { Key = "b" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [1, 2]);
        GraphOptions options = graph.Options;
        Action reorder = () => graph.Configure(options, [new() { Key = "b" }, new() { Key = "a" }]);
        reorder.Should().Throw<InvalidOperationException>();
        Action style = () => graph.Configure(options with { Capacity = 1 },
            [new() { Key = "a" }, new() { Key = "b", StrokeWidth = float.NaN }]);
        style.Should().Throw<ArgumentOutOfRangeException>();
        graph.Options.Should().BeSameAs(options);
        graph.FrameCount.Should().Be(1);
        graph.Series[0].Key.Should().Be("a");
        graph.CurrentValues.ToArray().Should().Equal(1, 2);
    }

    [STATestMethod]
    public void EmptyAndDuplicateSeriesKeys_AreRejected()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        Action empty = () => graph.Configure(new(), []);
        empty.Should().Throw<ArgumentException>();
        Action duplicate = () => graph.Configure(new(), [new() { Key = "a" }, new() { Key = "a" }]);
        duplicate.Should().Throw<ArgumentException>();
        Action blank = () => graph.Configure(new(), [new() { Key = " " }]);
        blank.Should().Throw<ArgumentException>();
        graph.Series[0].Key.Should().Be("value");
    }

    [STATestMethod]
    public void InvalidBatchAndWrongOverload_DoNotChangeData()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [5]);
        Action wrong = () => graph.AppendFrame([6]);
        wrong.Should().Throw<InvalidOperationException>();
        Action invalid = () => graph.AppendFrames(
        [
            new(DateTimeOffset.UnixEpoch.AddSeconds(1), new double?[] { 6 }),
            new(DateTimeOffset.UnixEpoch.AddSeconds(2), new double?[] { double.NaN })
        ]);
        invalid.Should().Throw<ArgumentOutOfRangeException>();
        graph.FrameCount.Should().Be(1);
        graph.CurrentValues[0].Should().Be(5);
        graph.Clear();
        graph.Configure(new() { HorizontalMode = GraphHorizontalMode.Samples }, [new() { Key = "value" }]);
        Action timestamp = () => graph.AppendFrame(DateTimeOffset.UnixEpoch, [6]);
        timestamp.Should().Throw<InvalidOperationException>();
        graph.ReplaceFrames([new(null, new double?[] { 10 }), new(null, new double?[] { null })]);
        graph.CurrentValues[0].Should().BeNull();
    }

    [STATestMethod]
    public void GraphApi_RejectsWrongThreadAccessWithoutDispatcher()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        Task.Run(() =>
        {
            Action[] access =
            [
                () => _ = graph.Options,
                () => _ = graph.Series.Length,
                () => _ = graph.FrameCount,
                () => _ = graph.CurrentValues.Length,
                () => _ = graph.AccessibleName,
                () => _ = graph.AccessibleDescription,
                () => graph.AccessibleName = "CPU",
                () => graph.AccessibleDescription = "Utilization",
                () => graph.Configure(new(), [new() { Key = "value" }]),
                () => graph.AppendFrame(DateTimeOffset.UnixEpoch, [1]),
                () => graph.AppendFrame([1]),
                () => graph.AppendFrames([]),
                () => graph.ReplaceFrames([]),
                graph.Clear
            ];
            foreach (Action action in access)
            {
                action.Should().Throw<InvalidOperationException>();
            }
        }).GetAwaiter().GetResult();
        graph.FrameCount.Should().Be(0);
    }

    [STATestMethod]
    public unsafe void Dispose_FromAnotherThread_DestroysTheWindowAndReleasesResources()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.Configure(new() { EnableHover = true }, [new() { Key = "cpu" }]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        window.ShowWindow(ShowWindowCommand.NoActivate);
        graph.SendMessage(MessageType.MouseMove, default, (LPARAM)((60 << 16) | 120));
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = ((GraphControl)graph).TestAccessor.Dynamic;
        Window popup = (Window)accessor._hoverWindow;
        dynamic popupAccessor = popup.TestAccessor.Dynamic;
        popup.SendMessage(MessageType.Paint);
        ((object?)popupAccessor._foreground).Should().NotBeNull();
        bool releasedWhileAlive = false;
        Task dispose = Task.Run(graph.Dispose);
        Stopwatch timeout = Stopwatch.StartNew();
        while (!dispose.IsCompleted && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            // Peeking delivers messages sent from other threads.
            PInvoke.PeekMessage(out MSG _, window.Handle, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
            Thread.Sleep(1);

            // The popup could paint here, so its brush must last as long as its window.
            releasedWhileAlive |= (object?)popupAccessor._foreground is null && !popup.Handle.IsNull;
        }

        dispose.IsCompletedSuccessfully.Should().BeTrue();
        releasedWhileAlive.Should().BeFalse();
        graph.Handle.Should().Be(HWND.Null);
        popup.Handle.Should().Be(HWND.Null);
        ((object?)popupAccessor._foreground).Should().BeNull();
        ((Array)accessor._linePaths).Length.Should().Be(0);
        ((Array)accessor._lineBrushes).Length.Should().Be(0);
    }

    [STATestMethod]
    public void GraphApi_RejectsAccessAfterDisposal()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
        graph.Dispose();
        Action read = () => _ = graph.Options;
        read.Should().Throw<ObjectDisposedException>();
        Action write = () => graph.AppendFrames([]);
        write.Should().Throw<ObjectDisposedException>();
        graph.Handle.Should().Be(HWND.Null);
        graph.Dispose();
    }

    [STATestMethod]
    public void ParentDestruction_ReleasesGraphResourcesAndRejectsFurtherUpdates()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(1), [50]);
        graph.SendMessage(MessageType.Paint);
        dynamic accessor = ((GraphControl)graph).TestAccessor.Dynamic;
        accessor.RequestDataPaint(10000d);
        ((nuint)accessor._refreshTimer).Should().NotBe(0);
        ((bool)PInvoke.DestroyWindow(window.Handle)).Should().BeTrue();
        graph.Handle.Should().Be(HWND.Null);
        Action append = () => graph.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(2), [75]);
        append.Should().Throw<ObjectDisposedException>();
        ((Array)accessor._linePaths).Length.Should().Be(0);
        ((Array)accessor._areaPaths).Length.Should().Be(0);
        ((Array)accessor._areaMeshes).Length.Should().Be(0);
        ((Array)accessor._lineBrushes).Length.Should().Be(0);
        ((nuint)accessor._refreshTimer).Should().Be(0);
    }

    [STATestMethod]
    public void ZeroSizedPlot_DoesNotBuildInvalidNativeGeometry()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using GraphControl graph = new(new Rectangle(0, 0, 1, 1), window);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        graph.SendMessage(MessageType.Paint);
        graph.MoveWindow(new Rectangle(0, 0, 240, 120), repaint: false);
        graph.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(1), [50]);
        graph.SendMessage(MessageType.Paint);
        graph.FrameCount.Should().Be(2);
    }

    [STATestMethod]
    [DataRow(GraphPlotMode.Overlapping, GraphScale.Linear)]
    [DataRow(GraphPlotMode.Stacked, GraphScale.Linear)]
    [DataRow(GraphPlotMode.Overlapping, GraphScale.Logarithmic)]
    public void RealHwndPaint_DrawsLinesAreasAndDashStyles(GraphPlotMode mode, GraphScale scale)
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.Configure(new()
        {
            PlotMode = mode,
            Scale = scale,
            Range = GraphRange.Automatic,
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 100
        },
        [
            new() { Key = "a", DashStyle = GraphDashStyle.Dash },
            new() { Key = "b", DashStyle = GraphDashStyle.Dot }
        ]);
        for (int i = 0; i < 100; i++)
        {
            graph.AppendFrame([i % 10, i % 7 == 0 ? null : i % 5]);
        }

        graph.SendMessage(MessageType.Paint);
        graph.Paints.Should().BeGreaterThan(0);
        graph.TargetCreations.Should().BeGreaterThan(0);
        graph.FrameCount.Should().Be(100);
        graph.TargetSize.Width.Should().BeApproximately(240 / (graph.GetDpi() / 96f), 0.01f);
        graph.Configure(graph.Options with { Presentation = GraphPresentation.Compact }, graph.Series);
        graph.SendMessage(MessageType.Paint);
        graph.Clear();
        graph.SendMessage(MessageType.Paint);
    }

    [STATestMethod]
    public void TargetRecreation_PreservesHistoryAndRecreatesBrushes()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        graph.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(1), [50]);
        graph.SendMessage(MessageType.Paint);
        int creations = graph.TargetCreations;
        dynamic accessor = ((GraphControl)graph).TestAccessor.Dynamic;
        object brush = accessor._lineBrushes[0];
        graph.DiscardTarget();
        graph.SendMessage(MessageType.Paint);
        graph.TargetCreations.Should().Be(creations + 1);
        ((object)accessor._lineBrushes[0]).Should().NotBeSameAs(brush);
        graph.FrameCount.Should().Be(2);
        graph.CurrentValues[0].Should().Be(50);
    }

    [STATestMethod]
    public void TargetRecreation_RebuildsTargetDependentAreaMeshes()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.Configure(
            new() { HorizontalMode = GraphHorizontalMode.Samples, VisibleSampleCount = 200 },
            [new() { Key = "value" }]);
        for (int i = 0; i < 200; i++)
        {
            graph.AppendFrame([i % 2 == 0 ? 0 : 100]);
        }

        graph.SendMessage(MessageType.Paint);
        dynamic accessor = ((GraphControl)graph).TestAccessor.Dynamic;
        object original = ((Array)accessor._areaMeshes).GetValue(0)!;
        original.Should().NotBeNull();
        graph.DiscardTarget();
        graph.SendMessage(MessageType.Paint);
        object recreated = ((Array)accessor._areaMeshes).GetValue(0)!;
        recreated.Should().NotBeNull();
        recreated.Should().NotBeSameAs(original);
    }

    [TestMethod]
    [DataRow(0d, 1d)]
    [DataRow(0.4, 1d)]
    [DataRow(-0.4, 1d)]
    [DataRow(0.6, 1.6)]
    [DataRow(-0.6, 0.4)]
    [DataRow(100d, 101d)]
    public void GetNextRefresh_KeepsScheduleUnlessPaintIsFarFromIt(double lateness, double expected)
    {
        double interval = Stopwatch.Frequency / 30;
        const long Scheduled = 1_000_000_000;

        long next = GraphControl.GetNextRefresh(Scheduled + (long)(lateness * interval), Scheduled);

        ((next - Scheduled) / interval).Should().BeApproximately(expected, 0.001);
    }

    [TestMethod]
    public void GetNextRefresh_TimerLimitedToSystemClockTicks_AveragesTheLimit()
    {
        // Paint on the first 15.625 ms clock tick after each scheduled time, for ten seconds.
        double tick = Stopwatch.Frequency / 64d;
        long scheduled = 0;
        int paints = 0;
        while (true)
        {
            long now = (long)(Math.Ceiling(scheduled / tick) * tick);
            if (now >= Stopwatch.Frequency * 10)
            {
                break;
            }

            paints++;
            scheduled = GraphControl.GetNextRefresh(now, scheduled);
        }

        paints.Should().BeInRange(299, 301);
    }

    [STATestMethod]
    public unsafe void DeferredRefresh_FlushesFinalUpdateAndDisarmsItsTimer()
    {
        using Window window = new(new Rectangle(0, 0, 320, 240));
        using PaintTrackingGraph graph = new(window);
        graph.SendMessage(MessageType.Paint);
        graph.AppendFrame(DateTimeOffset.UnixEpoch, [25]);
        dynamic accessor = ((GraphControl)graph).TestAccessor.Dynamic;
        // Force the deferred branch without assuming native paint/JIT finishes within one refresh interval.
        accessor.StopRefreshTimer();
        accessor._dataInvalidated = false;
        accessor.RequestDataPaint(1d);
        ((nuint)accessor._refreshTimer).Should().NotBe(0);
        Stopwatch timeout = Stopwatch.StartNew();
        bool delivered = false;
        while (timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            if (PInvoke.PeekMessage(out MSG message, graph.Handle, Interop.WM_TIMER, Interop.WM_TIMER,
                PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                PInvoke.DispatchMessage(&message);
                delivered = true;
                break;
            }

            Thread.Sleep(1);
        }

        delivered.Should().BeTrue();
        ((nuint)accessor._refreshTimer).Should().Be(0);
        ((bool)accessor._dataInvalidated).Should().BeTrue();
        graph.SendMessage(MessageType.Paint);
        graph.CurrentValues[0].Should().Be(25);
        ((bool)accessor._dataInvalidated).Should().BeFalse();
    }

    private sealed class PaintTrackingGraph(Window parent)
        : GraphControl(new Rectangle(0, 0, 240, 120), parent)
    {
        internal int Paints { get; private set; }

        internal int TargetCreations { get; private set; }

        internal SizeF TargetSize => RenderTarget.Size();

        protected override void OnPaint()
        {
            base.OnPaint();
            Paints++;
        }

        protected override void RenderTargetCreated()
        {
            base.RenderTargetCreated();
            TargetCreations++;
        }

        internal void DiscardTarget()
        {
            RenderTarget.Dispose();
            ((Window)this).TestAccessor.Dynamic._renderTarget = null;
        }
    }
}
