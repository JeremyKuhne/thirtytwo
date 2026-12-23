// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32.Graphics;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.System.Com;

namespace Windows;

/// <summary>
///  Owns a device-independent Direct2D path for cached graph figures.
/// </summary>
internal sealed unsafe class GraphPath : DirectDrawBase<ID2D1PathGeometry>
{
    private GraphPath(ID2D1PathGeometry* pointer) : base(pointer)
    {
    }

    /// <summary>
    ///  Copies finite managed figures into a closed native geometry.
    /// </summary>
    /// <param name="figures">Open polylines or closed polygons; not retained.</param>
    /// <param name="filled">Whether figures are closed and filled.</param>
    /// <returns>A path owning its factory-created reference.</returns>
    internal static GraphPath Create(IReadOnlyList<PointF[]> figures, bool filled)
    {
        ArgumentNullException.ThrowIfNull(figures);
        foreach (PointF[] figure in figures)
        {
            ArgumentNullException.ThrowIfNull(figure);
            foreach (PointF point in figure)
            {
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                {
                    throw new ArgumentOutOfRangeException(nameof(figures), "Path coordinates must be finite.");
                }
            }
        }

        Direct2dFactory factory = Application.Direct2dFactory;
        ID2D1PathGeometry* pointer;
        factory.Pointer->CreatePathGeometry(&pointer).ThrowOnFailure();
        GC.KeepAlive(factory);
        GraphPath path = new(pointer);
        try
        {
            using ComScope<ID2D1GeometrySink> sink = new();
            pointer->Open(sink).ThrowOnFailure();
            foreach (PointF[] figure in figures)
            {
                if (figure.Length < (filled ? 3 : 2))
                {
                    continue;
                }

                sink.Pointer->BeginFigure(
                    new D2D_POINT_2F { x = figure[0].X, y = figure[0].Y },
                    filled ? D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED : D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_HOLLOW);
                for (int i = 1; i < figure.Length; i++)
                {
                    sink.Pointer->AddLine(new D2D_POINT_2F { x = figure[i].X, y = figure[i].Y });
                }

                sink.Pointer->EndFigure(
                    filled ? D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED : D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
            }

            sink.Pointer->Close().ThrowOnFailure();
            return path;
        }
        catch
        {
            path.Dispose();
            throw;
        }
    }

    /// <summary>
    ///  Draws this path using borrowed target, brush, and stroke-style references.
    /// </summary>
    /// <param name="target">The active render target.</param>
    /// <param name="brush">The target-dependent stroke brush.</param>
    /// <param name="width">The stroke width in DIPs.</param>
    /// <param name="stroke">The device-independent dash style.</param>
    internal void Draw(RenderTarget target, SolidColorBrush brush, float width, GraphStroke stroke)
    {
        target.Pointer->DrawGeometry((ID2D1Geometry*)Pointer, brush, width, stroke.Pointer);
        GC.KeepAlive(target);
        GC.KeepAlive(brush);
        GC.KeepAlive(stroke);
        GC.KeepAlive(this);
    }

    /// <summary>
    ///  Fills this path using borrowed target and brush references.
    /// </summary>
    /// <param name="target">The active render target.</param>
    /// <param name="brush">The target-dependent fill brush.</param>
    internal void Fill(RenderTarget target, SolidColorBrush brush)
    {
        target.Pointer->FillGeometry((ID2D1Geometry*)Pointer, brush, null);
        GC.KeepAlive(target);
        GC.KeepAlive(brush);
        GC.KeepAlive(this);
    }
}
