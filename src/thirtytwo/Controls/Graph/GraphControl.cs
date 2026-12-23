// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;

namespace Windows;

/// <summary>
///  Displays bounded aligned numeric history in a theme-aware Direct2D child window.
/// </summary>
/// <remarks>
///  <para>
///   Graph instance access belongs to the creating thread, including before a message loop starts.
///   Background collectors must dispatch updates to that thread. The control never collects data itself.
///  </para>
/// </remarks>
public partial class GraphControl : CustomControl
{
    private static readonly WindowClass s_graphClass = new(className: "ThirtyTwoGraphControl");
    private const nuint RefreshTimerId = 0x47525048;
    private static readonly long s_refreshInterval = Stopwatch.Frequency / 30;
    private readonly Thread _owningThread = Thread.CurrentThread;
    private readonly GraphHistory _history = new(new());
    private GraphSeriesOptions[] _series = [new() { Key = "value" }];
    private nuint _refreshTimer;
    private long _nextRefresh;
    private bool _dataInvalidated;
    private bool _closing;

    /// <summary>
    ///  Initializes a Direct2D graph with one default series, a 60-second view, and fixed 0 through 100 bounds.
    /// </summary>
    /// <param name="bounds">The initial child bounds in parent client pixels.</param>
    /// <param name="parentWindow">The parent window.</param>
    /// <param name="style">The window styles; no tab stop is included by default.</param>
    /// <param name="extendedStyle">The extended window styles.</param>
    /// <param name="menuHandle">The child control identifier.</param>
    public GraphControl(
        Rectangle bounds = default,
        Window? parentWindow = default,
        WindowStyles style = WindowStyles.Child | WindowStyles.Visible,
        ExtendedWindowStyles extendedStyle = ExtendedWindowStyles.Default,
        HMENU menuHandle = default)
        : base(
            bounds: bounds,
            parentWindow: parentWindow,
            style: style,
            extendedStyle: extendedStyle,
            windowClass: s_graphClass,
            menuHandle: menuHandle,
            features: Features.EnableDirect2d)
    {
    }

    /// <summary>
    ///  Gets the immutable applied configuration.
    /// </summary>
    public GraphOptions Options
    {
        get
        {
            VerifyUsable();
            return _history.Options;
        }
    }

    /// <summary>
    ///  Gets immutable series settings in data order. The span remains a snapshot after configuration changes.
    /// </summary>
    public ReadOnlySpan<GraphSeriesOptions> Series
    {
        get
        {
            VerifyUsable();
            return _series;
        }
    }

    /// <summary>
    ///  Gets the number of retained frames.
    /// </summary>
    public int FrameCount
    {
        get
        {
            VerifyUsable();
            return _history.Count;
        }
    }

    /// <summary>
    ///  Gets the newest frame's raw values, or an empty span before any data arrives.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This span borrows storage until the next mutation. Missing or log-domain-invalid values are not replaced.
    ///  </para>
    /// </remarks>
    public ReadOnlySpan<double?> CurrentValues
    {
        get
        {
            VerifyUsable();
            return _history.Count == 0 ? [] : _history.GetValues(_history.Count - 1);
        }
    }

    /// <summary>
    ///  Atomically validates and applies settings. Clear history before changing series identity/order or horizontal mode.
    /// </summary>
    /// <param name="options">The immutable graph settings.</param>
    /// <param name="series">At least one series with unique stable keys, copied before returning.</param>
    public void Configure(GraphOptions options, ReadOnlySpan<GraphSeriesOptions> series)
    {
        VerifyUsable();
        ArgumentNullException.ThrowIfNull(options);
        if (series.IsEmpty)
        {
            throw new ArgumentException("At least one graph series is required.", nameof(series));
        }

        GraphSeriesOptions[] copy = series.ToArray();
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (GraphSeriesOptions item in copy)
        {
            ArgumentNullException.ThrowIfNull(item);
            item.Validate();
            if (!keys.Add(item.Key))
            {
                throw new ArgumentException("Graph series keys must be unique.", nameof(series));
            }
        }

        if (_history.Count > 0)
        {
            if (copy.Length != _series.Length)
            {
                throw new InvalidOperationException("Clear history before changing graph series.");
            }

            for (int i = 0; i < copy.Length; i++)
            {
                if (!string.Equals(copy[i].Key, _series[i].Key, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Clear history before changing graph series identity or order.");
                }
            }
        }

        GraphOptions snapshot = options.Snapshot();
        CultureInfo culture = snapshot.Culture ?? CultureInfo.ReadOnly((CultureInfo)CultureInfo.CurrentCulture.Clone());
        bool accessibleTitleChanged = _accessibleName.Length == 0 && _history.Options.Title != snapshot.Title;
        _history.Configure(snapshot, copy.Length);
        _series = copy;
        _formatCulture = culture;
        _geometryDirty = true;
        _presentationDirty = true;
        _hoverDirty = true;
        _appearanceDirty = true;
        if (accessibleTitleChanged)
        {
            NotifyAccessibleMetadataChanged(PInvoke.EVENT_OBJECT_NAMECHANGE);
        }
        else
        {
            UpdateAccessibleMetadata();
        }
        if (!snapshot.EnableHover)
        {
            HideHover();
        }

        this.Invalidate();
    }

    /// <summary>
    ///  Copies one strictly increasing timestamped frame. Available only in time mode.
    /// </summary>
    /// <param name="timestamp">The frame's instant.</param>
    /// <param name="values">One nullable finite value per series.</param>
    public void AppendFrame(DateTimeOffset timestamp, ReadOnlySpan<double?> values)
    {
        VerifyUsable();
        if (_history.Options.HorizontalMode != GraphHorizontalMode.Time)
        {
            throw new InvalidOperationException("Use the sample overload in sample mode.");
        }

        _history.AppendFrame(timestamp, values);
        DataChanged();
    }

    /// <summary>
    ///  Copies one equally spaced frame. Available only in sample mode.
    /// </summary>
    /// <param name="values">One nullable finite value per series.</param>
    public void AppendFrame(ReadOnlySpan<double?> values)
    {
        VerifyUsable();
        if (_history.Options.HorizontalMode != GraphHorizontalMode.Samples)
        {
            throw new InvalidOperationException("Use the timestamp overload in time mode.");
        }

        _history.AppendFrame(null, values);
        DataChanged();
    }

    /// <summary>
    ///  Validates and copies a complete ordered batch before discarding oldest frames beyond capacity.
    /// </summary>
    /// <param name="frames">Aligned frames; do not mutate backing values during the call.</param>
    public void AppendFrames(ReadOnlySpan<GraphFrame> frames)
    {
        VerifyUsable();
        _history.AppendFrames(frames);
        if (!frames.IsEmpty)
        {
            DataChanged();
        }
    }

    /// <summary>
    ///  Atomically replaces history and resets sample indices. Empty input clears it.
    /// </summary>
    /// <param name="frames">Aligned frames; do not mutate backing values during the call.</param>
    public void ReplaceFrames(ReadOnlySpan<GraphFrame> frames)
    {
        VerifyUsable();
        _history.ReplaceFrames(frames);
        DataChanged();
    }

    /// <summary>
    ///  Clears retained data and sample indices without changing settings.
    /// </summary>
    public void Clear()
    {
        VerifyUsable();
        _history.Clear();
        DataChanged();
    }

    private void VerifyUsable()
    {
        if (_formatting)
        {
            throw new InvalidOperationException("Graph formatters cannot reenter the control.");
        }

        if (!ReferenceEquals(Thread.CurrentThread, _owningThread))
        {
            throw new InvalidOperationException("Graph access belongs to the creating UI thread.");
        }

        ObjectDisposedException.ThrowIf(Disposed || _closing || Handle.IsNull, this);
    }

    private void DataChanged()
    {
        _geometryDirty = true;
        _presentationDirty = true;
        _hoverDirty = true;
        if (_dataInvalidated || _refreshTimer != 0)
        {
            return;
        }

        RequestDataPaint(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), _nextRefresh).TotalMilliseconds);
    }

    /// <summary>
    ///  Gets the earliest time for the next data paint, given a paint at <paramref name="now"/>.
    /// </summary>
    /// <param name="now">The paint's <see cref="Stopwatch"/> timestamp.</param>
    /// <param name="scheduled">The timestamp that the paint was scheduled for, or 0 for the first paint.</param>
    internal static long GetNextRefresh(long now, long scheduled)
    {
        // Timers fire on system clock ticks, usually about 16 ms apart, so paints are often late. Schedule from the
        // intended time to keep the average at the limit. Start over when a paint isn't close to its schedule, so
        // that a delay isn't followed by a burst of paints.
        return Math.Abs(now - scheduled) <= s_refreshInterval / 2
            ? scheduled + s_refreshInterval
            : now + s_refreshInterval;
    }

    private void RequestDataPaint(double delay)
    {
        if (delay <= 0)
        {
            _dataInvalidated = true;
            this.Invalidate();
        }
        else
        {
            _refreshTimer = this.SetTimer(checked((uint)Math.Ceiling(delay)), RefreshTimerId);
        }
    }

    private void StopRefreshTimer()
    {
        if (_refreshTimer != 0)
        {
            if (!Handle.IsNull)
            {
                this.KillTimer(_refreshTimer);
            }

            _refreshTimer = 0;
        }
    }

    /// <inheritdoc/>
    protected override LRESULT WindowProcedure(HWND window, MessageType message, WPARAM wParam, LPARAM lParam)
    {
        if (message == MessageType.GetObject && unchecked((int)(nint)lParam) == (int)OBJECT_IDENTIFIER.OBJID_CLIENT)
        {
            return GetAccessibleObject(wParam);
        }

        if (message == MessageType.SetFont)
        {
            ResetTextFormat();
        }

        HandleHoverMessage(message, wParam, lParam);

        if (message == MessageType.Timer && (nuint)wParam == RefreshTimerId)
        {
            if (_refreshTimer != 0)
            {
                StopRefreshTimer();
                _dataInvalidated = true;
                this.Invalidate();
            }

            return (LRESULT)0;
        }

        if (message == MessageType.Destroy)
        {
            _closing = true;
            _accessibleGraph?.Disconnect();
            StopRefreshTimer();
            DisposeDrawingResources();
        }

        return base.WindowProcedure(window, message, wParam, lParam);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing = true;
            _accessibleGraph?.Disconnect();
        }

        // This destroys the window on its own thread, whichever thread is disposing, so it can't paint after this.
        base.Dispose(disposing);
        if (disposing)
        {
            StopRefreshTimer();
            DisposeDrawingResources();
        }
    }
}
