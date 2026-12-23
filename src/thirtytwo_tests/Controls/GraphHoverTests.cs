// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows.Controls;

[TestClass]
public class GraphHoverTests
{
    [TestMethod]
    public void NearestFrame_UsesRawHistoryAndFavorsNewerTies()
    {
        GraphHistory history = new(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 3
        });
        history.AppendFrames([Frame(10), Frame(20), Frame(30)]);
        GraphMapping.FindNearestVisibleFrame(history, 0).Should().Be(0);
        GraphMapping.FindNearestVisibleFrame(history, 0.25).Should().Be(1);
        GraphMapping.FindNearestVisibleFrame(history, 0.5).Should().Be(1);
        GraphMapping.FindNearestVisibleFrame(history, 0.75).Should().Be(2);
        GraphMapping.FindNearestVisibleFrame(history, 1).Should().Be(2);
    }

    [TestMethod]
    public void NearestFrame_ExcludesOffscreenNeighbors()
    {
        GraphHistory history = new(new() { VisibleDuration = TimeSpan.FromSeconds(5) });
        // The first frame is just outside the view and nearer to its left edge than the second frame.
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(4), [1]);
        history.AppendFrame(DateTimeOffset.UnixEpoch.AddSeconds(10), [2]);
        GraphMapping.FindNearestVisibleFrame(history, 0).Should().Be(1);
    }

    [TestMethod]
    public void NearestFrame_HandlesEmptyAndPartialHistory()
    {
        GraphHistory history = new(new());
        GraphMapping.FindNearestVisibleFrame(history, 0).Should().Be(-1);
        history.AppendFrame(DateTimeOffset.UnixEpoch, [1]);
        GraphMapping.FindNearestVisibleFrame(history, 0).Should().Be(0);
    }

    [TestMethod]
    public void NearestFrame_DoesNotUseReducedGeometry()
    {
        GraphHistory history = new(new()
        {
            HorizontalMode = GraphHorizontalMode.Samples,
            VisibleSampleCount = 500,
            Capacity = 500
        });
        for (int i = 0; i < 500; i++)
        {
            history.AppendFrame(null, [i]);
        }

        GraphGeometry.Build(history, new(0, 0, 1, 100), 1, GraphMapping.ResolveRange(history, out _))[0].Lines[0].Length.Should().BeLessThan(500);
        GraphMapping.FindNearestVisibleFrame(history, 245d / 499).Should().Be(245);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(-0.1)]
    [DataRow(1.1)]
    public void InvalidPointerPosition_IsRejected(double position)
    {
        Action find = () => GraphMapping.FindNearestVisibleFrame(new(new()), position);
        find.Should().Throw<ArgumentOutOfRangeException>();
    }

    [TestMethod]
    public void PopupPlacement_ClampsAllEdgesIncludingNegativeMonitorCoordinates()
    {
        Rectangle work = new(-1920, -200, 1920, 1080);
        Rectangle placed = GraphHoverPlacement.Place(new(-5, 875), new(300, 200), work, 16);
        work.Contains(placed).Should().BeTrue();
        placed.Bottom.Should().BeLessThan(875);
        placed = GraphHoverPlacement.Place(new(int.MinValue, int.MaxValue), new(3000, 2000), work, 16);
        placed.Should().Be(work);
    }

    [TestMethod]
    public void PopupPlacement_RejectsOverflowingOrInvalidWorkAreas()
    {
        Action overflow = () => GraphHoverPlacement.Place(Point.Empty, new(100, 100), new(int.MaxValue, 0, 100, 100), 16);
        overflow.Should().Throw<ArgumentOutOfRangeException>();
        Action empty = () => GraphHoverPlacement.Place(Point.Empty, Size.Empty, new(0, 0, 100, 100), 16);
        empty.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static GraphFrame Frame(params double?[] values) => new(null, values);
}
