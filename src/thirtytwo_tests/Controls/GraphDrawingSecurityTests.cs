// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32.Graphics.Direct2D;

namespace Windows.Controls;

[TestClass]
public class GraphDrawingSecurityTests
{
    [TestMethod]
    public void NativePath_RejectsNonfiniteCoordinatesBeforeNativeCalls()
    {
        Action nan = () => GraphPath.Create([new PointF[] { new(0, 0), new(float.NaN, 1) }], filled: false);
        nan.Should().Throw<ArgumentOutOfRangeException>();
        Action infinity = () => GraphPath.Create([new PointF[] { new(0, 0), new(1, float.PositiveInfinity) }], filled: true);
        infinity.Should().Throw<ArgumentOutOfRangeException>();
        Action nullFigure = () => GraphPath.Create([null!], filled: false);
        nullFigure.Should().Throw<ArgumentNullException>();
    }

    [TestMethod]
    public void EmptyNativePath_ClosesWithoutBorrowingEmptyBuffers()
    {
        using GraphPath path = GraphPath.Create([], filled: false);
        using GraphPath filled = GraphPath.Create([Array.Empty<PointF>()], filled: true);
    }

    [TestMethod]
    public void Stroke_RejectsUnknownNativeStyle()
    {
        Action invalid = () => GraphStroke.Create((GraphDashStyle)int.MaxValue);
        invalid.Should().Throw<ArgumentOutOfRangeException>();
    }

    [STATestMethod]
    public void RenderTargetDpiAndClip_RejectInvalidAndDisposedInputs()
    {
        using Window window = new(new Rectangle(0, 0, 100, 100));
        using HwndRenderTarget target = HwndRenderTarget.CreateForWindow(Application.Direct2dFactory, window, new Size(100, 100));
        Action zero = () => target.SetDpi(0);
        zero.Should().Throw<ArgumentOutOfRangeException>();
        Action nan = () => target.SetDpi(float.NaN);
        nan.Should().Throw<ArgumentOutOfRangeException>();
        Action infinite = () => target.SetDpi(float.PositiveInfinity);
        infinite.Should().Throw<ArgumentOutOfRangeException>();
        Action invalidClip = () => target.PushAxisAlignedClip(new(float.NaN, 0, 1, 1));
        invalidClip.Should().Throw<ArgumentOutOfRangeException>();
        Action negativeClip = () => target.PushAxisAlignedClip(new(0, 0, -1, 1));
        negativeClip.Should().Throw<ArgumentOutOfRangeException>();
        target.Dispose();
        Action disposedDpi = () => target.SetDpi(96);
        disposedDpi.Should().Throw<ObjectDisposedException>();
        Action disposedClip = () => target.PushAxisAlignedClip(new(0, 0, 1, 1));
        disposedClip.Should().Throw<ObjectDisposedException>();
        Action disposedPop = target.PopAxisAlignedClip;
        disposedPop.Should().Throw<ObjectDisposedException>();
    }

    [TestMethod]
    public void SeriesStyles_RejectNonfiniteOrInvalidParameters()
    {
        GraphSeriesOptions[] invalid =
        [
            new() { Key = "a", StrokeWidth = 0 },
            new() { Key = "a", StrokeWidth = float.PositiveInfinity },
            new() { Key = "a", FillOpacity = float.NaN },
            new() { Key = "a", FillOpacity = -float.Epsilon },
            new() { Key = "a", FillOpacity = MathF.BitIncrement(1) },
            new() { Key = "a", DashStyle = (GraphDashStyle)int.MaxValue }
        ];
        foreach (GraphSeriesOptions series in invalid)
        {
            Action validate = series.Validate;
            validate.Should().Throw<ArgumentOutOfRangeException>();
        }

        new GraphSeriesOptions { Key = "a", FillOpacity = 0 }.Validate();
        new GraphSeriesOptions { Key = "a", FillOpacity = 1 }.Validate();
    }
}
