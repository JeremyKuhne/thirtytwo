// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32.Graphics;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.System.Com;

namespace Windows;

/// <summary>
///  Owns a target-dependent triangle mesh that fills jagged areas without Direct2D's path tessellation cost.
/// </summary>
internal sealed unsafe class GraphMesh : DirectDrawBase<ID2D1Mesh>
{
    /// <summary>
    ///  The vertical travel, in plot widths, beyond which a mesh replaces an antialiased path fill.
    /// </summary>
    private const float JaggedTravel = 8;

    private GraphMesh(ID2D1Mesh* pointer) : base(pointer)
    {
    }

    /// <summary>
    ///  Determines whether the top edges travel vertically far enough that path tessellation becomes expensive.
    /// </summary>
    /// <param name="areas">Area figures in <see cref="GraphSeriesGeometry.Areas"/> order.</param>
    /// <param name="plotWidth">The plot width in DIPs.</param>
    internal static bool IsJagged(IReadOnlyList<PointF[]> areas, float plotWidth)
    {
        double travel = 0;
        foreach (PointF[] area in areas)
        {
            for (int i = 1; i < area.Length / 2; i++)
            {
                travel += Math.Abs(area[i].Y - area[i - 1].Y);
            }
        }

        return travel > JaggedTravel * plotWidth;
    }

    /// <summary>
    ///  Determines whether areas have more than one column for every two pixels, where a mesh is cheaper than a path for any shape.
    /// </summary>
    /// <param name="areas">Area figures in <see cref="GraphSeriesGeometry.Areas"/> order.</param>
    /// <param name="pixelWidth">The plot width in physical pixels.</param>
    internal static bool IsDense(IReadOnlyList<PointF[]> areas, int pixelWidth)
    {
        long columns = 0;
        foreach (PointF[] area in areas)
        {
            columns += area.Length / 2;
        }

        return columns * 2 > pixelWidth;
    }

    /// <summary>
    ///  Creates two triangles between each pair of area columns.
    /// </summary>
    /// <param name="target">The render target that will draw the mesh.</param>
    /// <param name="areas">Finite area figures in <see cref="GraphSeriesGeometry.Areas"/> order.</param>
    internal static GraphMesh Create(RenderTarget target, IReadOnlyList<PointF[]> areas)
    {
        List<D2D1_TRIANGLE> triangles = [];
        foreach (PointF[] area in areas)
        {
            for (int i = 1; i < area.Length / 2; i++)
            {
                D2D_POINT_2F topLeft = ToPoint(area[i - 1]);
                D2D_POINT_2F topRight = ToPoint(area[i]);
                D2D_POINT_2F baseLeft = ToPoint(area[^i]);
                D2D_POINT_2F baseRight = ToPoint(area[^(i + 1)]);
                if (topLeft.y != baseLeft.y)
                {
                    triangles.Add(new() { point1 = topLeft, point2 = topRight, point3 = baseLeft });
                }

                if (topRight.y != baseRight.y)
                {
                    triangles.Add(new() { point1 = topRight, point2 = baseRight, point3 = baseLeft });
                }
            }
        }

        ID2D1Mesh* pointer;
        target.Pointer->CreateMesh(&pointer).ThrowOnFailure();
        GC.KeepAlive(target);
        GraphMesh mesh = new(pointer);
        try
        {
            using ComScope<ID2D1TessellationSink> sink = new();
            pointer->Open(sink).ThrowOnFailure();
            fixed (D2D1_TRIANGLE* first = CollectionsMarshal.AsSpan(triangles))
            {
                if (triangles.Count > 0)
                {
                    sink.Pointer->AddTriangles(first, (uint)triangles.Count);
                }
            }

            sink.Pointer->Close().ThrowOnFailure();
            return mesh;
        }
        catch
        {
            mesh.Dispose();
            throw;
        }

        static D2D_POINT_2F ToPoint(PointF point)
            => float.IsFinite(point.X) && float.IsFinite(point.Y)
                ? new() { x = point.X, y = point.Y }
                : throw new ArgumentOutOfRangeException(nameof(areas), "Mesh coordinates must be finite.");
    }

    /// <summary>
    ///  Fills the mesh. Direct2D requires aliased drawing for meshes; the previous mode is restored.
    /// </summary>
    internal void Fill(RenderTarget target, SolidColorBrush brush)
    {
        D2D1_ANTIALIAS_MODE mode = target.Pointer->GetAntialiasMode();
        target.Pointer->SetAntialiasMode(D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
        target.Pointer->FillMesh(Pointer, brush);
        target.Pointer->SetAntialiasMode(mode);
        GC.KeepAlive(target);
        GC.KeepAlive(brush);
        GC.KeepAlive(this);
    }
}
