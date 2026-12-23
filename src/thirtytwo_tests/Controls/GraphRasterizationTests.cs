// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using Windows.Win32.System.WinRT;

namespace Windows.Controls;

[TestClass]
public class GraphRasterizationTests
{
    [STATestMethod]
    public void Direct2dPixels_ShowStrokeAndTranslucentFillAboveBackground()
    {
        GraphHistory history = Samples(2);
        history.AppendFrames([Frame(50), Frame(50)]);
        byte[] pixels = Render(history);
        Pixel(pixels, 32, 16).Should().Be(Color.FromArgb(20, 20, 20));
        Pixel(pixels, 32, 32).ToArgb().Should().Be(Color.Cyan.ToArgb());
        Color fill = Pixel(pixels, 32, 48);
        fill.R.Should().BeInRange((byte)15, (byte)17);
        fill.G.Should().BeInRange((byte)66, (byte)68);
        fill.B.Should().BeInRange((byte)66, (byte)68);
    }

    [STATestMethod]
    public void Direct2dPixels_DoNotFillAcrossMissingFrames()
    {
        GraphHistory history = Samples(5);
        history.AppendFrames([Frame(50), Frame(50), Frame((double?)null), Frame(50), Frame(50)]);
        byte[] pixels = Render(history);
        Pixel(pixels, 32, 48).Should().Be(Color.FromArgb(20, 20, 20));
        Pixel(pixels, 8, 48).Should().NotBe(Color.FromArgb(20, 20, 20));
        Pixel(pixels, 56, 48).Should().NotBe(Color.FromArgb(20, 20, 20));
    }

    [STATestMethod]
    public void MeshFill_MatchesPathFillAwayFromItsAliasedEdge()
    {
        GraphHistory history = new(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 5,
            Range = new(-100, 100)
        });
        history.AppendFrames([Frame(80), Frame(-60), Frame(150), Frame((double?)null), Frame(20)]);
        byte[] path = Render(history);
        byte[] mesh = Render(history, useMesh: true);
        int different = 0;
        for (int i = 0; i < path.Length; i += 4)
        {
            if (Math.Abs(path[i] - mesh[i]) > 2)
            {
                different++;
            }
        }

        // The two-pixel stroke leaves only a few partially covered pixels beside the area's edges.
        different.Should().BeLessThan(64);
        Pixel(mesh, 1, 24).Should().NotBe(Color.FromArgb(20, 20, 20));
        Pixel(mesh, 60, 24).Should().Be(Color.FromArgb(20, 20, 20));
    }

    [TestMethod]
    public void FillStrategy_SeparatesSmoothJaggedAndDenseAreas()
    {
        PointF[] smooth = [new(0, 10), new(50, 5), new(100, 10), new(100, 100), new(50, 100), new(0, 100)];
        GraphMesh.IsJagged([smooth], 100).Should().BeFalse();
        GraphMesh.IsDense([smooth], 100).Should().BeFalse();
        GraphMesh.IsDense([smooth], 2).Should().BeTrue();

        PointF[] jagged = new PointF[40];
        for (int i = 0; i < 20; i++)
        {
            jagged[i] = new(i * 5, i % 2 == 0 ? 0 : 100);
            jagged[^(i + 1)] = new(i * 5, 100);
        }

        GraphMesh.IsJagged([jagged], 100).Should().BeTrue();
    }

    private static unsafe byte[] Render(GraphHistory history, bool useMesh = false)
    {
        PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_SINGLETHREADED).ThrowOnFailure();
        try
        {
            using ImagingFactory imaging = new();
            using ComScope<IWICBitmap> bitmap = new();
            Guid format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
            imaging.Pointer->CreateBitmap(64, 64, &format, WICBitmapCreateCacheOption.WICBitmapCacheOnLoad, bitmap)
                .ThrowOnFailure();
            D2D1_RENDER_TARGET_PROPERTIES properties = new()
            {
                type = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE
            };
            ID2D1RenderTarget* pointer;
            Application.Direct2dFactory.Pointer->CreateWicBitmapRenderTarget(bitmap, &properties, &pointer)
                .ThrowOnFailure();
            using RenderTarget target = new(pointer);
            target.SetDpi(96);
            GraphSeriesGeometry geometry = GraphGeometry.Build(history, new(0, 0, 64, 64), 64, GraphMapping.ResolveRange(history, out _))[0];
            using GraphPath line = GraphPath.Create(geometry.Lines, filled: false);
            using GraphPath area = GraphPath.Create(geometry.Areas, filled: true);
            using GraphMesh mesh = GraphMesh.Create(target, geometry.Areas);
            using GraphStroke stroke = GraphStroke.Create(GraphDashStyle.Solid);
            using SolidColorBrush lineBrush = target.CreateSolidColorBrush(Color.Cyan);
            using SolidColorBrush fillBrush = target.CreateSolidColorBrush(Color.FromArgb(51, Color.Cyan));
            target.BeginDraw();
            target.Clear(Color.FromArgb(20, 20, 20));
            if (useMesh)
            {
                mesh.Fill(target, fillBrush);
            }
            else
            {
                area.Fill(target, fillBrush);
            }

            line.Draw(target, lineBrush, 2, stroke);
            target.EndDraw(out bool recreate);
            recreate.Should().BeFalse();

            byte[] pixels = new byte[64 * 64 * 4];
            fixed (byte* buffer = pixels)
            {
                bitmap.Pointer->CopyPixels(null, 64 * 4, checked((uint)pixels.Length), buffer).ThrowOnFailure();
            }

            return pixels;
        }
        finally
        {
            PInvoke.RoUninitialize();
        }
    }

    private static Color Pixel(byte[] pixels, int x, int y)
    {
        int offset = ((y * 64) + x) * 4;
        return Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
    }

    private static GraphHistory Samples(int visible) => new(new()
    {
        HorizontalMode = GraphHorizontalMode.Samples,
        VisibleSampleCount = visible
    });

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
