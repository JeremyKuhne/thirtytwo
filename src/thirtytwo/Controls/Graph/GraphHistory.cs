// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Owns copied, bounded frame storage. The owning control provides thread-affinity enforcement.
/// </summary>
internal sealed class GraphHistory
{
    private double?[] _values;
    private DateTimeOffset?[] _timestamps;
    private int _start;
    private long _nextIndex;

    /// <summary>
    ///  Allocates a circular history for aligned series.
    /// </summary>
    /// <param name="options">Validated before storage is allocated.</param>
    /// <param name="seriesCount">The positive number of values in every frame.</param>
    internal GraphHistory(GraphOptions options, int seriesCount = 1)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seriesCount);
        _values = new double?[checked(options.Capacity * seriesCount)];
        _timestamps = new DateTimeOffset?[options.Capacity];
        Options = options;
        SeriesCount = seriesCount;
    }

    /// <summary>
    ///  Gets the immutable settings currently applied to storage.
    /// </summary>
    internal GraphOptions Options { get; private set; }

    /// <summary>
    ///  Gets the number of aligned series.
    /// </summary>
    internal int SeriesCount { get; private set; }

    /// <summary>
    ///  Gets the retained frame count.
    /// </summary>
    internal int Count { get; private set; }

    /// <summary>
    ///  Gets the logical index assigned before retention removed older frames.
    /// </summary>
    /// <param name="frame">The zero-based index within retained history.</param>
    /// <returns>The index since the last clear or replacement.</returns>
    internal long GetSampleIndex(int frame) => _nextIndex - Count + ValidateIndex(frame);

    /// <summary>
    ///  Gets a retained frame's original timestamp.
    /// </summary>
    /// <param name="frame">The zero-based index within retained history.</param>
    /// <returns>The timestamp, or null in sample mode.</returns>
    internal DateTimeOffset? GetTimestamp(int frame) => _timestamps[GetSlot(frame)];

    /// <summary>
    ///  Borrows a frame's values until the next history mutation.
    /// </summary>
    /// <param name="frame">The zero-based index within retained history.</param>
    /// <returns>A read-only span in series order.</returns>
    internal ReadOnlySpan<double?> GetValues(int frame)
        => _values.AsSpan(checked(GetSlot(frame) * SeriesCount), SeriesCount);

    /// <summary>
    ///  Validates configuration atomically, retaining the newest frames when capacity shrinks.
    /// </summary>
    /// <param name="options">The replacement settings.</param>
    /// <param name="seriesCount">The positive series count; may change only with empty history.</param>
    internal void Configure(GraphOptions options, int seriesCount)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seriesCount);
        if (Count != 0 && (options.HorizontalMode != Options.HorizontalMode || seriesCount != SeriesCount))
        {
            throw new InvalidOperationException("Clear history before changing its horizontal mode or series count.");
        }

        int retained = Math.Min(Count, options.Capacity);
        if (options.PlotMode == GraphPlotMode.Stacked && Options.PlotMode != GraphPlotMode.Stacked)
        {
            for (int i = Count - retained; i < Count; i++)
            {
                ValidateValues(GetValues(i), seriesCount, options.PlotMode);
            }
        }

        int length = checked(options.Capacity * seriesCount);
        if (options.Capacity != Options.Capacity || seriesCount != SeriesCount)
        {
            double?[] values = new double?[length];
            DateTimeOffset?[] timestamps = new DateTimeOffset?[options.Capacity];
            for (int i = 0; i < retained; i++)
            {
                int source = Count - retained + i;
                GetValues(source).CopyTo(values.AsSpan(checked(i * seriesCount), seriesCount));
                timestamps[i] = GetTimestamp(source);
            }

            _values = values;
            _timestamps = timestamps;
            _start = 0;
            Count = retained;
        }

        Options = options;
        SeriesCount = seriesCount;
    }

    /// <summary>
    ///  Validates and copies one frame, discarding the oldest frame if necessary.
    /// </summary>
    /// <param name="timestamp">Required in time mode and absent in sample mode.</param>
    /// <param name="values">One nullable finite value per series.</param>
    internal void AppendFrame(DateTimeOffset? timestamp, ReadOnlySpan<double?> values)
    {
        ValidateTimestamp(timestamp, Count == 0 ? null : GetTimestamp(Count - 1));
        ValidateValues(values, SeriesCount, Options.PlotMode);
        _ = checked(_nextIndex + 1);
        WriteFrame(timestamp, values);
    }

    /// <summary>
    ///  Validates an entire batch before copying its newest frames into bounded storage.
    /// </summary>
    /// <param name="frames">Ordered frames whose backing values must not change during ingestion.</param>
    internal void AppendFrames(ReadOnlySpan<GraphFrame> frames)
    {
        ValidateFrames(frames, replace: false);
        int skip = Math.Max(0, frames.Length - Options.Capacity);
        if (skip > 0)
        {
            ClearStorage();
            _nextIndex += skip;
        }

        foreach (ref readonly GraphFrame frame in frames[skip..])
        {
            WriteFrame(frame.Timestamp, frame.Values.Span);
        }
    }

    /// <summary>
    ///  Copies replacement history atomically and restarts logical sample indices at zero.
    /// </summary>
    /// <param name="frames">Ordered frames; an empty batch clears history.</param>
    internal void ReplaceFrames(ReadOnlySpan<GraphFrame> frames)
    {
        ValidateFrames(frames, replace: true);
        int skip = Math.Max(0, frames.Length - Options.Capacity);
        int retained = frames.Length - skip;
        double?[] values = new double?[checked(Options.Capacity * SeriesCount)];
        DateTimeOffset?[] timestamps = new DateTimeOffset?[Options.Capacity];
        for (int i = 0; i < retained; i++)
        {
            frames[skip + i].Values.Span.CopyTo(values.AsSpan(checked(i * SeriesCount), SeriesCount));
            timestamps[i] = frames[skip + i].Timestamp;
        }

        _values = values;
        _timestamps = timestamps;
        _start = 0;
        Count = retained;
        _nextIndex = frames.Length;
    }

    /// <summary>
    ///  Removes all retained data and resets logical sample indices.
    /// </summary>
    internal void Clear()
    {
        ClearStorage();
        _nextIndex = 0;
    }

    private void ClearStorage()
    {
        Array.Clear(_values);
        Array.Clear(_timestamps);
        _start = 0;
        Count = 0;
    }

    private void ValidateFrames(ReadOnlySpan<GraphFrame> frames, bool replace)
    {
        _ = checked((replace ? 0 : _nextIndex) + frames.Length);
        DateTimeOffset? previous = replace || Count == 0 ? null : GetTimestamp(Count - 1);
        foreach (ref readonly GraphFrame frame in frames)
        {
            ValidateTimestamp(frame.Timestamp, previous);
            ValidateValues(frame.Values.Span, SeriesCount, Options.PlotMode);
            previous = frame.Timestamp;
        }
    }

    private void ValidateTimestamp(DateTimeOffset? timestamp, DateTimeOffset? previous)
    {
        if (Options.HorizontalMode == GraphHorizontalMode.Time)
        {
            if (timestamp is null || (previous is not null && timestamp <= previous))
            {
                throw new ArgumentException("Time frames require strictly increasing timestamps.", nameof(timestamp));
            }
        }
        else if (timestamp is not null)
        {
            throw new ArgumentException("Sample frames cannot have timestamps.", nameof(timestamp));
        }
    }

    private static void ValidateValues(ReadOnlySpan<double?> values, int seriesCount, GraphPlotMode mode)
    {
        if (values.Length != seriesCount)
        {
            throw new ArgumentException("A frame must contain one value per series.", nameof(values));
        }

        double total = 0;
        foreach (double? value in values)
        {
            if (value is not { } number)
            {
                continue;
            }

            if (!double.IsFinite(number) || (mode == GraphPlotMode.Stacked && number < 0))
            {
                throw new ArgumentOutOfRangeException(nameof(values), "Invalid value for the graph plot mode.");
            }

            if (mode == GraphPlotMode.Stacked)
            {
                total += number;
                if (!double.IsFinite(total))
                {
                    throw new ArgumentOutOfRangeException(nameof(values), "The cumulative stack must remain finite.");
                }
            }
        }
    }

    private void WriteFrame(DateTimeOffset? timestamp, ReadOnlySpan<double?> values)
    {
        int slot;
        if (Count == Options.Capacity)
        {
            slot = _start;
            _start = (int)(((long)_start + 1) % Options.Capacity);
        }
        else
        {
            slot = (int)(((long)_start + Count) % Options.Capacity);
            Count++;
        }

        values.CopyTo(_values.AsSpan(checked(slot * SeriesCount), SeriesCount));
        _timestamps[slot] = timestamp;
        _nextIndex++;
    }

    private int GetSlot(int frame)
    {
        long slot = (long)_start + ValidateIndex(frame);
        return (int)(slot < Options.Capacity ? slot : slot - Options.Capacity);
    }

    private int ValidateIndex(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, Count);
        return frame;
    }
}
