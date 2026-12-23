// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using Windows;
using Windows.Threading;
using Windows.Win32;

namespace CpuMonitorSample;

internal sealed class CpuMonitorWindow : MainWindow
{
    private readonly ComboBoxControl _mode;
    private readonly ComboBoxControl _theme;
    private readonly ComboBoxControl _culture;
    private readonly ButtonControl _colors;
    private readonly ButtonControl _pause;
    private readonly ButtonControl _retry;
    private readonly ButtonControl _elevate;
    private readonly EditControl _status;
    private readonly GraphControl _utilization;
    private readonly GraphControl _temperature;
    private readonly GraphControl _miniUtilization;
    private readonly GraphControl _miniTemperature;
    private readonly Window[] _ownedControls;
    private readonly CancellationTokenSource _lifetime = new();
    private SampleOptions _settings;
    private CancellationTokenSource? _collectionCancellation;
    private Task? _collection;
    private long _generation;
    private DateTimeOffset? _lastTimestamp;
    private TelemetrySnapshot? _latest;
    private string _actionStatus = string.Empty;
    private bool _started;
    private bool _relaunching;
    private Exception? _failure;

    internal CpuMonitorWindow(SampleOptions settings)
        : base(bounds: new Rectangle(40, 30, 1100, 850), title: "CPU Monitor - Native AOT / Direct2D")
    {
        _settings = settings;
        List<Window> owned = [];
        try
        {
            _mode = Track(new ComboBoxControl(
                comboBoxStyle: ComboBoxControl.Styles.DropDownList,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop | WindowStyles.VerticalScroll,
                parentWindow: this));
            _mode.AddItems(["LIVE: CPU + package temperature", "SYNTHETIC live (not sensor data)",
                "REPLAY: static time", "REPLAY: static samples", "REPLAY: overlapping series",
                "REPLAY: stacked areas", "REPLAY: logarithmic", "REPLAY: missing samples"]);
            _mode.SelectedIndex = (int)settings.Mode;
            _theme = Track(new ComboBoxControl(comboBoxStyle: ComboBoxControl.Styles.DropDownList, parentWindow: this,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _theme.AddItems(["Theme: System", "Theme: Dark", "Theme: Light"]);
            _theme.SelectedIndex = (int)settings.Theme;
            _culture = Track(new ComboBoxControl(comboBoxStyle: ComboBoxControl.Styles.DropDownList, parentWindow: this,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _culture.AddItems(["Culture: en-US", "Culture: fr-FR", "Culture: de-DE"]);
            _culture.SelectedIndex = settings.Culture == "fr-FR" ? 1 : settings.Culture == "de-DE" ? 2 : 0;
            _colors = Track(new ButtonControl(text: "Custom series colors", parentWindow: this,
                buttonStyle: ButtonControl.Styles.AutoCheckBox | ButtonControl.Styles.PushLike,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _colors.CheckState = settings.CustomColors ? ButtonCheckState.Checked : ButtonCheckState.Unchecked;
            _pause = Track(new ButtonControl(text: "Stop sampling", parentWindow: this,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _retry = Track(new ButtonControl(text: "Retry live sensors", parentWindow: this,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _elevate = Track(new ButtonControl(text: "Relaunch as administrator", parentWindow: this,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.TabStop));
            _status = Track(new EditControl(parentWindow: this,
                editStyle: EditControl.Styles.Multiline | EditControl.Styles.ReadOnly | EditControl.Styles.AutoVerticalScroll,
                style: WindowStyles.Child | WindowStyles.Visible | WindowStyles.Border | WindowStyles.VerticalScroll));
            _status.SetFont("Consolas", 10);
            _utilization = Track(new GraphControl(parentWindow: this));
            _temperature = Track(new GraphControl(parentWindow: this));
            _miniUtilization = Track(new GraphControl(parentWindow: this));
            _miniTemperature = Track(new GraphControl(parentWindow: this));
            foreach (GraphControl graph in Graphs)
            {
                graph.SetFont("Segoe UI", 10);
            }

            _ownedControls = owned.ToArray();
            this.AddLayoutHandler(CreateLayout());
            _mode.SelectionChanged += SettingsChanged;
            _theme.SelectionChanged += SettingsChanged;
            _culture.SelectionChanged += SettingsChanged;
            _colors.Click += SettingsChanged;
            _pause.Click += PauseClicked;
            _retry.Click += RetryClicked;
            _elevate.Click += ElevateClicked;
            ApplyMode();
        }
        catch
        {
            foreach (Window control in owned.AsEnumerable().Reverse())
            {
                control.Dispose();
            }

            _lifetime.Dispose();
            base.Dispose(disposing: true);
            throw;
        }

        T Track<T>(T control) where T : Window
        {
            owned.Add(control);
            return control;
        }
    }

    private GraphControl[] Graphs => [_utilization, _temperature, _miniUtilization, _miniTemperature];

    internal GraphControl ValidationGraph => _utilization;

    internal Exception? Failure => Volatile.Read(ref _failure);

    internal void ScheduleStart()
    {
        Observe(StartAsync(Dispatcher), "Startup");
    }

    private async Task StartAsync(Dispatcher dispatcher)
    {
        // Don't resume through the UI thread's synchronization context. If the window closes during a wait, the
        // dispatcher has stopped, and resuming there would end the process with an unhandled exception.
        using CancellationTokenSource stopping
            = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, dispatcher.ShutdownToken);
        CancellationToken token = stopping.Token;
        SampleOptions settings = _settings;
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                _started = true;
                StartCollector();
                PaintGraphs();
            }, token).ConfigureAwait(false);
            if (settings.ReadyPipe is { } pipe)
            {
                await ElevationRelay.ConfirmReadyAsync(pipe, token).ConfigureAwait(false);
            }

            if (settings.RunSeconds is { } seconds)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false);
                    await dispatcher.InvokeAsync(WriteRunReport, token).ConfigureAwait(false);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    // The exit code depends on this, and closing the window can end the process before Observe runs.
                    Volatile.Write(ref _failure, error);
                    throw;
                }
                finally
                {
                    dispatcher.TryPost(() =>
                    {
                        if (!Handle.IsNull)
                        {
                            this.PostMessage(MessageType.Close);
                        }
                    });
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (token.IsCancellationRequested)
        {
        }
    }

    private void WriteRunReport()
    {
        StopCollector();
        PaintGraphs();
        Program.WriteReport(_settings.Report!, new(IntelPackageTemperature.CpuName(), Environment.OSVersion.VersionString,
            ElevationRelay.IsElevated(), _latest is { } sample ? [sample.Utilization] : [],
            _latest?.Temperature ?? new(null, ReadingStatus.Baseline, "No live sample completed."),
            [_settings.Mode.ToString()], false, _utilization.FrameCount));
    }

    internal string[] SmokeValidation()
    {
        List<string> completed = [];
        foreach (SampleMode mode in Enum.GetValues<SampleMode>().Where(mode => mode != SampleMode.Live))
        {
            _settings = _settings with { Mode = mode, ReadyPipe = null };
            ApplyMode();
            if (mode == SampleMode.Synthetic)
            {
                ApplySnapshot(ValidationData.Synthetic(0, ValidationData.Origin), _generation);
                ApplySnapshot(ValidationData.Synthetic(1, ValidationData.Origin.AddSeconds(1)), _generation);
            }

            PaintGraphs();
            int retained = _utilization.FrameCount;
            foreach (ApplicationColorMode theme in Enum.GetValues<ApplicationColorMode>())
            {
                _settings = _settings with { Theme = theme, Culture = "fr-FR", CustomColors = true };
                ApplyAppearance();
                PaintGraphs();
                if (_utilization.FrameCount != retained)
                {
                    throw new InvalidOperationException("Appearance changes discarded retained graph data.");
                }
            }

            completed.Add(mode.ToString());
        }

        return completed.ToArray();
    }

    private ILayoutHandler CreateLayout()
    {
        ILayoutHandler selectors = Layout.Columns(
            (.50f, Inset(Layout.Fill(_mode))),
            (.25f, Inset(Layout.Fill(_theme))),
            (.25f, Inset(Layout.Fill(_culture))));
        ILayoutHandler actions = Layout.Columns(
            (.25f, Inset(Layout.Fill(_colors))),
            (.20f, Inset(Layout.Fill(_pause))),
            (.20f, Inset(Layout.Fill(_retry))),
            (.35f, Inset(Layout.Fill(_elevate))));
        ILayoutHandler sidebar = Layout.Rows(
            (.15f, Layout.Empty),
            (.25f, Inset(Layout.Fill(_miniUtilization))),
            (.20f, Layout.Empty),
            (.25f, Inset(Layout.Fill(_miniTemperature))),
            (.15f, Layout.Empty));
        ILayoutHandler plots = Layout.Rows(
            (.5f, Inset(Layout.Fill(_utilization))),
            (.5f, Inset(Layout.Fill(_temperature))));
        return Layout.Rows(
            (.07f, selectors), (.07f, actions),
            (.67f, Layout.Columns((.16f, sidebar), (.84f, plots))),
            (.19f, Inset(Layout.Fill(_status))));

        static ILayoutHandler Inset(ILayoutHandler handler) => Layout.Margin((8, 6, 8, 6), handler);
    }

    private void SettingsChanged(object? sender, EventArgs args)
    {
        bool modeChanged = _mode.SelectedIndex != (int)_settings.Mode;
        _settings = _settings with
        {
            Mode = (SampleMode)_mode.SelectedIndex,
            Theme = (ApplicationColorMode)_theme.SelectedIndex,
            Culture = _culture.SelectedIndex switch { 1 => "fr-FR", 2 => "de-DE", _ => "en-US" },
            CustomColors = _colors.CheckState == ButtonCheckState.Checked
        };
        if (modeChanged)
        {
            ApplyMode();
        }
        else
        {
            ApplyAppearance();
            RefreshStatus();
        }
    }

    private void ApplyAppearance()
    {
        Application.ColorMode = _settings.Theme;
        foreach (GraphControl graph in Graphs)
        {
            GraphSeriesOptions[] series = graph.Series.ToArray();
            for (int i = 0; i < series.Length; i++)
            {
                series[i] = series[i] with { Color = CustomColor(i) };
            }

            graph.Configure(graph.Options with { Culture = CultureInfo.GetCultureInfo(_settings.Culture) }, series);
        }
    }

    private void ApplyMode()
    {
        StopCollector();
        _generation++;
        _lastTimestamp = null;
        _latest = null;
        Application.ColorMode = _settings.Theme;
        Configure(_utilization, comparison: false, compact: false);
        Configure(_temperature, comparison: true, compact: false);
        Configure(_miniUtilization, comparison: false, compact: true);
        Configure(_miniTemperature, comparison: true, compact: true);
        if (_settings.Mode is not (SampleMode.Live or SampleMode.Synthetic))
        {
            ReplaceValidation(_utilization, comparison: false, compact: false);
            ReplaceValidation(_temperature, comparison: true, compact: false);
            ReplaceValidation(_miniUtilization, comparison: false, compact: true);
            ReplaceValidation(_miniTemperature, comparison: true, compact: true);
        }

        UpdateButtons();
        RefreshStatus();
        if (_started)
        {
            StartCollector();
        }
    }

    private void Configure(GraphControl graph, bool comparison, bool compact)
    {
        graph.Clear();
        bool live = _settings.Mode == SampleMode.Live;
        bool multiple = !compact && _settings.Mode is SampleMode.MultiSeries or SampleMode.Stacked or SampleMode.Logarithmic or SampleMode.Missing;
        int count = multiple ? (_settings.Mode is SampleMode.MultiSeries or SampleMode.Stacked ? 3 : 2) : 1;
        string title = live ? (comparison ? "CPU package temperature" : "CPU utilization")
            : $"{(_settings.Mode == SampleMode.Synthetic ? "SYNTHETIC" : "REPLAY")} - {_settings.Mode}{(comparison ? " comparison" : "")}";
        string unit = live || _settings.Mode == SampleMode.Synthetic ? (comparison ? "\u00B0C" : "%") : "units";
        GraphOptions options = new()
        {
            HorizontalMode = _settings.Mode == SampleMode.StaticSamples ? GraphHorizontalMode.Samples : GraphHorizontalMode.Time,
            VisibleDuration = TimeSpan.FromSeconds(60),
            VisibleSampleCount = 60,
            Range = _settings.Mode == SampleMode.Logarithmic ? GraphRange.Automatic : new(0, comparison && live ? 125 : 100),
            PlotMode = _settings.Mode == SampleMode.Stacked ? GraphPlotMode.Stacked : GraphPlotMode.Overlapping,
            Scale = _settings.Mode == SampleMode.Logarithmic ? GraphScale.Logarithmic : GraphScale.Linear,
            Presentation = compact ? GraphPresentation.Compact : GraphPresentation.Full,
            Title = compact ? string.Empty : title,
            ShowCurrentValues = !compact,
            ShowLegend = !compact,
            ShowHorizontalLabels = !compact,
            ShowRangeLabels = !compact,
            ShowTickLabels = !compact,
            EnableHover = true,
            Culture = CultureInfo.GetCultureInfo(_settings.Culture),
            AxisUnit = compact ? string.Empty : unit,
            NoDataText = compact ? string.Empty : "No plottable data"
        };
        GraphSeriesOptions[] series = Enumerable.Range(0, count).Select(i => new GraphSeriesOptions
        {
            Key = $"series-{i}",
            Name = count == 1 ? (comparison ? "Temperature" : "Utilization") : $"Series {i + 1}",
            Unit = unit,
            ValueFormat = "0.0",
            Color = CustomColor(i),
            DashStyle = (GraphDashStyle)(i % 5)
        }).ToArray();
        graph.Configure(options, series);
        graph.AccessibleName = compact ? $"Compact {title}" : title;
        graph.AccessibleDescription = live ? "Actual CPU telemetry. Unavailable readings are gaps, never synthetic values."
            : "Explicit deterministic validation data, not live CPU telemetry.";
    }

    private Color CustomColor(int index)
        => _settings.CustomColors ? ((index % 3) switch { 0 => Color.Coral, 1 => Color.MediumPurple, _ => Color.LimeGreen }) : default;

    private void ReplaceValidation(GraphControl graph, bool comparison, bool compact)
    {
        GraphFrame[] frames = ValidationData.Create(_settings.Mode, comparison);
        if (compact)
        {
            frames = frames.Select(frame => new GraphFrame(frame.Timestamp, new double?[] { frame.Values.Span[0] })).ToArray();
        }

        graph.ReplaceFrames(frames);
    }

    private void StartCollector()
    {
        if (_settings.Paused || _settings.Mode is not (SampleMode.Live or SampleMode.Synthetic))
        {
            return;
        }

        Dispatcher dispatcher = Dispatcher;
        _collectionCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, dispatcher.ShutdownToken);
        CancellationToken token = _collectionCancellation.Token;
        SampleMode mode = _settings.Mode;
        long generation = _generation;
        _collection = Task.Run(async () =>
        {
            using IntelPackageTemperature? temperature = mode == SampleMode.Live ? new() : null;
            CpuUtilization utilization = new();
            long index = 0;
            try
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    DateTimeOffset timestamp = DateTimeOffset.UtcNow;
                    TelemetrySnapshot sample = mode == SampleMode.Live
                        ? new(timestamp, utilization.Read(), temperature!.Read())
                        : ValidationData.Synthetic(index++, timestamp);
                    await dispatcher.InvokeAsync(() => ApplySnapshot(sample, generation), token).ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (token.IsCancellationRequested || dispatcher.ShutdownToken.IsCancellationRequested)
            {
            }
        });
        Observe(_collection, "Collection");
    }

    private void StopCollector()
    {
        if (_collectionCancellation is { } cancellation)
        {
            cancellation.Cancel();

            // Observe reports collection failures. Rethrowing one here would prevent a retry or an orderly close.
            if (_collection is { } collection && Task.WaitAny([collection], TimeSpan.FromSeconds(5)) < 0)
            {
                Volatile.Write(ref _failure, new TimeoutException("Sampling did not stop within five seconds."));
            }

            cancellation.Dispose();
            _collectionCancellation = null;
            _collection = null;
        }
    }

    private void ApplySnapshot(TelemetrySnapshot snapshot, long generation)
    {
        if (Disposed || generation != _generation)
        {
            return;
        }

        DateTimeOffset timestamp = _lastTimestamp is { } previous && snapshot.Timestamp <= previous
            ? previous.AddTicks(1) : snapshot.Timestamp;
        _lastTimestamp = timestamp;
        _latest = snapshot;
        _utilization.AppendFrame(timestamp, [snapshot.Utilization.Value]);
        _miniUtilization.AppendFrame(timestamp, [snapshot.Utilization.Value]);
        _temperature.AppendFrame(timestamp, [snapshot.Temperature.Value]);
        _miniTemperature.AppendFrame(timestamp, [snapshot.Temperature.Value]);
        RefreshStatus();
    }

    private void PauseClicked(object? sender, EventArgs args)
    {
        _settings = _settings with { Paused = !_settings.Paused };
        if (_settings.Paused)
        {
            StopCollector();
        }
        else
        {
            StartCollector();
        }

        UpdateButtons();
        RefreshStatus();
    }

    private void RetryClicked(object? sender, EventArgs args)
    {
        StopCollector();
        StartCollector();
        _actionStatus = "Sensor retry requested. No driver is downloaded or installed by this application.";
        RefreshStatus();
    }

    private async void ElevateClicked(object? sender, EventArgs args)
    {
        if (_relaunching)
        {
            return;
        }

        _relaunching = true;
        _actionStatus = "Administrator access is requested only to read package temperature through the installed PawnIO driver. Canceling UAC keeps this instance running.";
        UpdateButtons();
        RefreshStatus();
        Dispatcher dispatcher = Dispatcher;
        CancellationToken token = _lifetime.Token;
        RelaunchResult result;
        try
        {
            // As in StartAsync, the window can close during this wait.
            result = await ElevationRelay.RelaunchAsync(_settings, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            // Nothing awaits this handler, so an exception that escaped would end the process.
            result = new(false, $"Elevated relaunch failed: {error.Message}");
        }

        dispatcher.TryPost(() =>
        {
            _relaunching = false;
            if (Handle.IsNull)
            {
                return;
            }

            if (result.Ready)
            {
                this.PostMessage(MessageType.Close);
            }
            else
            {
                _actionStatus = result.Message;
            }

            UpdateButtons();
            RefreshStatus();
        });
    }

    private void UpdateButtons()
    {
        _pause.Text = _settings.Paused ? "Resume sampling" : "Stop sampling";
        PInvoke.EnableWindow(_pause.Handle, _settings.Mode is SampleMode.Live or SampleMode.Synthetic);
        PInvoke.EnableWindow(_retry.Handle, _settings.Mode == SampleMode.Live && !_settings.Paused);
        PInvoke.EnableWindow(_elevate.Handle, !ElevationRelay.IsElevated() && !_relaunching && _settings.Mode == SampleMode.Live);
    }

    private void RefreshStatus()
    {
        string telemetry = _latest is { } latest
            ? $"Utilization: {latest.Utilization.Status} - {latest.Utilization.Detail}\r\nTemperature: {latest.Temperature.Status} - {latest.Temperature.Detail}"
            : _settings.Mode == SampleMode.Live ? "Waiting for live telemetry. No temperature is fabricated."
                : "DETERMINISTIC VALIDATION DATA - not actual CPU/sensor measurements.";
        _status.Text = $"{IntelPackageTemperature.CpuName()}\r\nMode: {_settings.Mode}; {(_settings.Paused ? "sampling stopped" : "sampling enabled")}; {(ElevationRelay.IsElevated() ? "elevated" : "unelevated")}\r\n{telemetry}\r\n{_actionStatus}";
    }

    private void Observe(Task task, string context)
    {
        Dispatcher dispatcher = Dispatcher;
        _ = task.ContinueWith(faulted =>
        {
            Exception error = faulted.Exception!.GetBaseException();
            Volatile.Write(ref _failure, error);
            Debug.WriteLine($"{context}: {error}");
            dispatcher.TryPost(() =>
            {
                _actionStatus = $"{context} failed: {error.Message}";
                RefreshStatus();
            });
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void PaintGraphs()
    {
        foreach (GraphControl graph in Graphs)
        {
            graph.SendMessage(MessageType.Paint);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lifetime.Cancel();
            StopCollector();
            _mode.SelectionChanged -= SettingsChanged;
            _theme.SelectionChanged -= SettingsChanged;
            _culture.SelectionChanged -= SettingsChanged;
            _colors.Click -= SettingsChanged;
            _pause.Click -= PauseClicked;
            _retry.Click -= RetryClicked;
            _elevate.Click -= ElevateClicked;
            foreach (Window control in _ownedControls.Reverse())
            {
                control.Dispose();
            }

            _lifetime.Dispose();
        }

        base.Dispose(disposing);
    }
}
