// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using Windows;
using Windows.Win32.Graphics.Direct2D;

namespace thirtytwo.perf;

/// <summary>
///  Measures UI-thread CPU time for paced graph refreshes, including ingestion, geometry, layout, and painting.
/// </summary>
/// <remarks>
///  <para>
///   BenchmarkDotNet measures back-to-back throughput. The graph specification sets a budget for each refresh at a
///   realistic cadence, so this harness paces updates, pumps messages, and reports percentiles for every run.
///  </para>
/// </remarks>
internal static unsafe partial class GraphRefreshScenarios
{
    private const int RefreshesPerSecond = 30;
    private const uint RemoveMessage = 1;
    private const uint HighResolutionTimer = 2;
    private const uint TimerAllAccess = 0x1F0003;
    private const uint AllInput = 0x04FF;
    private const uint InputAvailable = 4;

    /// <summary>
    ///  Runs scenarios. Options are <c>--seconds</c>, <c>--warmup</c>, <c>--runs</c>, <c>--filter</c>,
    ///  <c>--renderer</c> (<c>default</c>, <c>hardware</c>, or <c>software</c>), and <c>--pacing</c>
    ///  (<c>harness</c> to paint every round, or <c>control</c> to use the graph's own refresh limit).
    /// </summary>
    /// <param name="arguments">Option names, each followed by its value.</param>
    internal static void Run(ReadOnlySpan<string> arguments)
    {
        double seconds = 60;
        double warmup = 10;
        int runs = 3;
        string filter = string.Empty;
        D2D1_RENDER_TARGET_TYPE renderer = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_DEFAULT;
        bool controlPacing = false;
        if (arguments.Length % 2 != 0)
        {
            throw new ArgumentException("Each option requires a value.", nameof(arguments));
        }

        for (int i = 0; i < arguments.Length; i += 2)
        {
            string value = arguments[i + 1];
            switch (arguments[i])
            {
                case "--seconds":
                    seconds = double.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "--warmup":
                    warmup = double.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "--runs":
                    runs = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "--filter":
                    filter = value;
                    break;
                case "--renderer":
                    renderer = value switch
                    {
                        "default" => D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_DEFAULT,
                        "hardware" => D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_HARDWARE,
                        "software" => D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE,
                        _ => throw new ArgumentException($"Unknown renderer '{value}'.", nameof(arguments))
                    };
                    break;
                case "--pacing":
                    controlPacing = value switch
                    {
                        "harness" => false,
                        "control" => true,
                        _ => throw new ArgumentException($"Unknown pacing '{value}'.", nameof(arguments))
                    };
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{arguments[i]}'.", nameof(arguments));
            }
        }

        using Window window = new(new Rectangle(20, 20, 1280, 720), text: "Graph refresh", style: WindowStyles.OverlappedWindow);
        window.ShowWindow(ShowWindowCommand.Show);
        Pump();
        double cyclesPerMillisecond = CalibrateCycles();
        Console.WriteLine($"{RuntimeInformation.FrameworkDescription}, {Environment.OSVersion.VersionString}, "
            + $"{Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")}, {window.GetDpi()} DPI, debugger {Debugger.IsAttached}");
        using (PaintCountingGraph probe = new(new Rectangle(0, 0, 100, 100), window, renderer))
        {
            probe.Configure(new GraphOptions(), [new() { Key = "probe" }]);
            probe.UpdateWindow();
            Console.WriteLine($"Renderer {probe.DescribeRenderer()}; paced by the {(controlPacing ? "control" : "harness")}; "
                + $"{warmup}s warm-up, {seconds}s measured, {runs} run(s)");
        }

        foreach (GraphRefreshScenario scenario in CreateScenarios())
        {
            if (!scenario.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            for (int run = 1; run <= runs; run++)
            {
                if (controlPacing)
                {
                    MeasureControlPacing(window, scenario, renderer, run, warmup, seconds, cyclesPerMillisecond);
                }
                else
                {
                    Measure(window, scenario, renderer, run, warmup, seconds, cyclesPerMillisecond);
                }
            }
        }
    }

    private static IEnumerable<GraphRefreshScenario> CreateScenarios()
    {
        TimeSpan minute = TimeSpan.FromMinutes(1);
        TimeSpan history = TimeSpan.FromMinutes(10);
        yield return new("typical", 1, 8, 1, minute, history, 8);
        yield return new("dashboard", 16, 2, 10, minute, minute, 16);
        foreach (TimeSpan visible in (TimeSpan[])[TimeSpan.FromSeconds(10), minute, history])
        {
            string suffix = $"{visible.TotalSeconds}s";
            yield return new($"large-overlapping-{suffix}", 1, 8, 100, visible, history, 8);
            yield return new($"large-stacked-{suffix}", 1, 8, 100, visible, history, 8, GraphPlotMode.Stacked);
            yield return new($"large-logarithmic-{suffix}", 1, 8, 100, visible, history, 8, Scale: GraphScale.Logarithmic);
            yield return new($"large-missing-{suffix}", 1, 8, 100, visible, history, 8, Missing: true);
            yield return new($"large-noise-{suffix}", 1, 8, 100, visible, history, 8, Noise: true);
        }
    }

    private static void Measure(
        Window window,
        GraphRefreshScenario scenario,
        D2D1_RENDER_TARGET_TYPE renderer,
        int run,
        double warmup,
        double seconds,
        double cyclesPerMillisecond)
    {
        PaintCountingGraph[] graphs = CreateGraphs(window, scenario, renderer);
        try
        {
            GraphFrameSource source = new(scenario, run);
            GraphFrame[] initial = source.CreateHistory();
            foreach (PaintCountingGraph graph in graphs)
            {
                graph.AppendFrames(initial);
                graph.UpdateWindow();
            }

            List<double> samples = [];
            List<double> elapsedSamples = [];
            double interval = 1d / Math.Min(RefreshesPerSecond, scenario.FramesPerSecond);
            long begin = Stopwatch.GetTimestamp();
            long supplied = 0;
            int paints = 0;
            long allocated = 0;
            int collections = 0;
            ulong processCycles = 0;
            double measuredFrom = -1;
            double elapsed = 0;
            for (int round = 1; elapsed < warmup + seconds; round++)
            {
                while ((elapsed = Stopwatch.GetElapsedTime(begin).TotalSeconds) < round * interval)
                {
                    Pump();
                    Thread.Sleep(1);
                }

                long due = (long)(elapsed * scenario.FramesPerSecond);
                GraphFrame[] batch = source.CreateFrames((int)(due - supplied));
                supplied = due;
                if (batch.Length == 0)
                {
                    continue;
                }

                if (measuredFrom < 0 && elapsed >= warmup)
                {
                    measuredFrom = elapsed;
                    paints = graphs[0].Paints;
                    collections = GC.CollectionCount(0);
                    processCycles = GetProcessCycles();
                }

                long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                long started = Stopwatch.GetTimestamp();
                ulong cyclesBefore = GetThreadCycles();
                foreach (PaintCountingGraph graph in graphs)
                {
                    graph.AppendFrames(batch);
                    graph.Invalidate();
                    graph.UpdateWindow();
                }

                double cpu = (GetThreadCycles() - cyclesBefore) / cyclesPerMillisecond;
                double refreshTime = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (measuredFrom >= 0)
                {
                    samples.Add(cpu);
                    elapsedSamples.Add(refreshTime);
                    allocated += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
                }
            }

            if (samples.Count == 0)
            {
                Console.WriteLine($"{scenario.Name} #{run}: no refreshes were measured.");
                return;
            }

            // Software rendering and drivers can use other threads. This includes creating the data and pacing.
            double processCpu = (GetProcessCycles() - processCycles) / cyclesPerMillisecond / samples.Count;
            samples.Sort();

            // Painting can also block without using CPU time, such as while waiting for the graphics driver.
            elapsedSamples.Sort();
            double elapsedP95 = elapsedSamples[(int)Math.Ceiling(elapsedSamples.Count * 0.95) - 1];
            double p95 = samples[(int)Math.Ceiling(samples.Count * 0.95) - 1];
            double paintsPerSecond = (graphs[0].Paints - paints) / (elapsed - measuredFrom);
            Console.WriteLine(
                $"{scenario.Name,-24} #{run} {(p95 <= scenario.Budget ? "pass" : "OVER"),-4} "
                + $"p50 {samples[samples.Count / 2],6:F2} p95 {p95,6:F2} max {samples[^1],6:F2} ms (budget {scenario.Budget}) | "
                + $"elapsed p95 {elapsedP95,6:F2} max {elapsedSamples[^1],6:F2} ms, process CPU {processCpu,6:F2} ms | "
                + $"{samples.Count} refreshes, {paintsPerSecond:F1} paints/s, {allocated / samples.Count / 1024} KB/refresh, "
                + $"{GC.CollectionCount(0) - collections} GCs, {graphs[0].FrameCount} frames retained");
        }
        finally
        {
            foreach (PaintCountingGraph graph in graphs)
            {
                graph.Dispose();
            }
        }
    }

    /// <summary>
    ///  Supplies frames as they become due and leaves painting to the graph's own refresh limit.
    /// </summary>
    private static void MeasureControlPacing(
        Window window,
        GraphRefreshScenario scenario,
        D2D1_RENDER_TARGET_TYPE renderer,
        int run,
        double warmup,
        double seconds,
        double cyclesPerMillisecond)
    {
        PaintCountingGraph[] graphs = CreateGraphs(window, scenario, renderer);
        nint timer = CreateWaitableTimerExW(0, 0, HighResolutionTimer, TimerAllAccess);
        if (timer == 0)
        {
            throw new InvalidOperationException("A high-resolution timer is unavailable.");
        }

        try
        {
            GraphFrameSource source = new(scenario, run);
            GraphFrame[] initial = source.CreateHistory();
            foreach (PaintCountingGraph graph in graphs)
            {
                graph.AppendFrames(initial);
                graph.UpdateWindow();
            }

            long begin = Stopwatch.GetTimestamp();
            long supplied = 0;
            int updates = 0;
            double measuredFrom = -1;
            double elapsed;
            ulong cycles = 0;
            while ((elapsed = Stopwatch.GetElapsedTime(begin).TotalSeconds) < warmup + seconds)
            {
                if (measuredFrom < 0 && elapsed >= warmup)
                {
                    measuredFrom = elapsed;
                    updates = 0;
                    cycles = 0;
                    foreach (PaintCountingGraph graph in graphs)
                    {
                        graph.ResetPaints();
                    }
                }

                long due = (long)(elapsed * scenario.FramesPerSecond);
                GraphFrame[] batch = source.CreateFrames((int)(due - supplied));
                supplied = due;
                ulong before = GetThreadCycles();
                if (batch.Length > 0)
                {
                    updates++;
                    foreach (PaintCountingGraph graph in graphs)
                    {
                        graph.AppendFrames(batch);
                    }
                }

                Pump();
                cycles += GetThreadCycles() - before;
                WaitForMessageOrTime(timer, begin, (supplied + 1d) / scenario.FramesPerSecond);
            }

            double duration = elapsed - measuredFrom;
            double slowest = graphs.Min(static graph => graph.Paints) / duration;
            double fastest = graphs.Max(static graph => graph.Paints) / duration;
            double shortest = graphs.Min(static graph => graph.ShortestInterval);
            double longest = graphs.Max(static graph => graph.LongestInterval);
            double busy = cycles / cyclesPerMillisecond / duration / 10;

            // Append while a refresh is pending, then confirm that the last data is painted without another append.
            GraphFrame[] final = source.CreateFrames(1);
            foreach (PaintCountingGraph graph in graphs)
            {
                graph.UpdateWindow();
                graph.AppendFrames(final);
                graph.ResetPaints();
            }

            long flush = Stopwatch.GetTimestamp();
            while (graphs.Any(static graph => graph.Paints == 0) && Stopwatch.GetElapsedTime(flush).TotalSeconds < 1)
            {
                Pump();
                Thread.Sleep(1);
            }

            Console.WriteLine(
                $"{scenario.Name,-24} #{run} {slowest,5:F1}-{fastest:F1} paints/s from {updates / duration:F1} updates/s | "
                + $"interval {shortest:F1}-{longest:F1} ms | UI thread {busy:F1}% busy | "
                + (graphs.All(static graph => graph.Paints > 0)
                    ? $"last data painted in {Stopwatch.GetElapsedTime(flush).TotalMilliseconds:F0} ms"
                    : "LAST DATA NOT PAINTED"));
        }
        finally
        {
            CloseHandle(timer);
            foreach (PaintCountingGraph graph in graphs)
            {
                graph.Dispose();
            }
        }
    }

    private static PaintCountingGraph[] CreateGraphs(
        Window window,
        GraphRefreshScenario scenario,
        D2D1_RENDER_TARGET_TYPE renderer)
    {
        float dpiScale = window.GetDpi() / 96f;
        PaintCountingGraph[] graphs = new PaintCountingGraph[scenario.Controls];
        GraphSeriesOptions[] series = new GraphSeriesOptions[scenario.Series];
        for (int i = 0; i < series.Length; i++)
        {
            series[i] = new() { Key = $"series{i}" };
        }

        GraphOptions options = new()
        {
            Capacity = checked((int)(scenario.History.TotalSeconds * scenario.FramesPerSecond)),
            VisibleDuration = scenario.Visible,
            PlotMode = scenario.Mode,
            Scale = scenario.Scale,
            Range = GraphRange.Automatic,
            Presentation = scenario.Controls > 1 ? GraphPresentation.Compact : GraphPresentation.Full
        };
        for (int i = 0; i < graphs.Length; i++)
        {
            Rectangle bounds = scenario.Controls > 1
                ? new(10 + (i % 8 * 130), 10 + (i / 8 * 58), 120, 48)
                : new(10, 10, 1200, 600);
            graphs[i] = new(
                new(
                    (int)(bounds.X * dpiScale),
                    (int)(bounds.Y * dpiScale),
                    (int)(bounds.Width * dpiScale),
                    (int)(bounds.Height * dpiScale)),
                window,
                renderer);
            graphs[i].Configure(options, series);
        }

        return graphs;
    }

    private static double CalibrateCycles()
    {
        ulong cycles = GetThreadCycles();
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 500)
        {
        }

        return (GetThreadCycles() - cycles) / Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static ulong GetThreadCycles()
    {
        ulong cycles;
        return QueryThreadCycleTime(GetCurrentThread(), &cycles) != 0
            ? cycles
            : throw new InvalidOperationException("Thread cycle counts are unavailable.");
    }

    private static ulong GetProcessCycles()
    {
        ulong cycles;
        return QueryProcessCycleTime(GetCurrentProcess(), &cycles) != 0
            ? cycles
            : throw new InvalidOperationException("Process cycle counts are unavailable.");
    }

    /// <summary>
    ///  Waits like an application's message loop: until a message arrives or the next data is due.
    /// </summary>
    private static void WaitForMessageOrTime(nint timer, long begin, double seconds)
    {
        double remaining = seconds - Stopwatch.GetElapsedTime(begin).TotalSeconds;
        if (remaining <= 0)
        {
            return;
        }

        // Negative times are relative.
        long due = -Math.Max(1, (long)(remaining * TimeSpan.TicksPerSecond));
        if (SetWaitableTimer(timer, &due, 0, 0, 0, 0) == 0)
        {
            throw new InvalidOperationException("The timer could not be set.");
        }

        MsgWaitForMultipleObjectsEx(1, &timer, uint.MaxValue, AllInput, InputAvailable);
    }

    private static void Pump()
    {
        // MSG is 48 bytes in a 64-bit process.
        byte* message = stackalloc byte[48];
        while (PeekMessageW(message, 0, 0, 0, RemoveMessage) != 0)
        {
            DispatchMessageW(message);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll")]
    private static partial int QueryThreadCycleTime(nint thread, ulong* cycles);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    private static partial int QueryProcessCycleTime(nint process, ulong* cycles);

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32.dll")]
    private static partial int SetWaitableTimer(
        nint timer,
        long* dueTime,
        int period,
        nint completion,
        nint argument,
        int resume);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("user32.dll")]
    private static partial uint MsgWaitForMultipleObjectsEx(
        uint count,
        nint* handles,
        uint milliseconds,
        uint wakeMask,
        uint flags);

    [LibraryImport("user32.dll")]
    private static partial int PeekMessageW(byte* message, nint window, uint minimum, uint maximum, uint remove);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(byte* message);
}
