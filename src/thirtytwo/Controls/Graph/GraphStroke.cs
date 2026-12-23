// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32.Graphics;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

namespace Windows;

/// <summary>
///  Owns a device-independent stroke style for graph paths.
/// </summary>
internal sealed unsafe class GraphStroke : DirectDrawBase<ID2D1StrokeStyle>
{
    private GraphStroke(ID2D1StrokeStyle* pointer) : base(pointer)
    {
    }

    /// <summary>
    ///  Creates a predefined dash pattern without caller-owned native dash arrays.
    /// </summary>
    /// <param name="style">The validated managed stroke pattern.</param>
    /// <returns>A style owning its factory-created reference.</returns>
    internal static GraphStroke Create(GraphDashStyle style)
    {
        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style));
        }

        D2D1_STROKE_STYLE_PROPERTIES properties = new()
        {
            dashStyle = (D2D1_DASH_STYLE)style,
            dashCap = D2D1_CAP_STYLE.D2D1_CAP_STYLE_ROUND,
            miterLimit = 10
        };
        Direct2dFactory factory = Application.Direct2dFactory;
        ID2D1StrokeStyle* pointer;
        factory.Pointer->CreateStrokeStyle(&properties, null, 0, &pointer).ThrowOnFailure();
        GC.KeepAlive(factory);
        return new(pointer);
    }

    /// <summary>
    ///  Draws a legend sample with the same dash pattern as the plotted series.
    /// </summary>
    /// <param name="target">The active render target.</param>
    /// <param name="start">The finite start point in DIPs.</param>
    /// <param name="end">The finite end point in DIPs.</param>
    /// <param name="brush">The target-dependent brush.</param>
    /// <param name="width">The positive stroke width in DIPs.</param>
    internal void DrawLine(RenderTarget target, PointF start, PointF end, SolidColorBrush brush, float width)
    {
        ObjectDisposedException.ThrowIf(Pointer is null, this);
        if (!float.IsFinite(start.X) || !float.IsFinite(start.Y) || !float.IsFinite(end.X) || !float.IsFinite(end.Y)
            || !float.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Legend stroke coordinates and width must be finite.");
        }

        target.Pointer->DrawLine(
            new D2D_POINT_2F { x = start.X, y = start.Y },
            new D2D_POINT_2F { x = end.X, y = end.Y }, brush, width, Pointer);
        GC.KeepAlive(target);
        GC.KeepAlive(brush);
        GC.KeepAlive(this);
    }
}
