// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using Windows;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

namespace thirtytwo.perf;

/// <summary>
///  Counts native paints so runs can confirm the refresh limit, and can force a Direct2D renderer.
/// </summary>
internal sealed unsafe class PaintCountingGraph : GraphControl
{
    private readonly D2D1_RENDER_TARGET_TYPE _renderer;
    private long _lastPaint;

    /// <param name="bounds">The child bounds in parent client pixels.</param>
    /// <param name="parent">The parent window.</param>
    /// <param name="renderer">The Direct2D renderer to use.</param>
    internal PaintCountingGraph(Rectangle bounds, Window parent, D2D1_RENDER_TARGET_TYPE renderer) : base(bounds, parent)
        => _renderer = renderer;

    internal int Paints { get; private set; }

    /// <summary>
    ///  The shortest time between paints in milliseconds.
    /// </summary>
    internal double ShortestInterval { get; private set; } = double.MaxValue;

    /// <summary>
    ///  The longest time between paints in milliseconds.
    /// </summary>
    internal double LongestInterval { get; private set; }

    /// <summary>
    ///  Clears the paint count and intervals.
    /// </summary>
    internal void ResetPaints()
    {
        Paints = 0;
        ShortestInterval = double.MaxValue;
        LongestInterval = 0;
        _lastPaint = 0;
    }

    /// <summary>
    ///  Gets whether Direct2D is using its hardware or software renderer.
    /// </summary>
    internal string DescribeRenderer()
    {
        D2D1_RENDER_TARGET_PROPERTIES software = new()
        {
            type = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE
        };
        return RenderTarget.Pointer->IsSupported(&software) ? "software" : "hardware";
    }

    /// <inheritdoc/>
    protected override void RenderTargetCreated()
    {
        if (_renderer != D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_DEFAULT)
        {
            ReplaceRenderTarget();
        }

        base.RenderTargetCreated();
    }

    /// <inheritdoc/>
    protected override void OnPaint()
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastPaint != 0)
        {
            double interval = Stopwatch.GetElapsedTime(_lastPaint, now).TotalMilliseconds;
            ShortestInterval = Math.Min(ShortestInterval, interval);
            LongestInterval = Math.Max(LongestInterval, interval);
        }

        _lastPaint = now;
        Paints++;
        base.OnPaint();
    }

    private void ReplaceRenderTarget()
    {
        // Window always asks for the default renderer, so swap in an otherwise identical target.
        ref HwndRenderTarget? target = ref RenderTargetField(this);
        target?.Dispose();
        target = null;

        Size size = this.GetClientRectangle().Size;
        D2D1_RENDER_TARGET_PROPERTIES properties = new() { type = _renderer };
        D2D1_HWND_RENDER_TARGET_PROPERTIES windowProperties = new()
        {
            hwnd = Handle,
            pixelSize = new D2D_SIZE_U { width = (uint)size.Width, height = (uint)size.Height }
        };

        ID2D1HwndRenderTarget* created;
        Application.Direct2dFactory.Pointer->CreateHwndRenderTarget(&properties, &windowProperties, &created).ThrowOnFailure();
        target = new HwndRenderTarget(created);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_renderTarget")]
    private static extern ref HwndRenderTarget? RenderTargetField(Window window);
}
