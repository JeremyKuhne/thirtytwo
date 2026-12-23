// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows.Controls;

[TestClass]
public class GraphTicksTests
{
    [TestMethod]
    public void LinearTicks_UseNiceIntervalsAndIncludeBounds()
    {
        GraphTick[] ticks = GraphTicks.Create(new(0, 100), GraphScale.Linear, 5);
        ticks.Select(tick => tick.Value).Should().Equal(0, 20, 40, 60, 80, 100);
        ticks.Select(tick => tick.Position).Should().Equal(0, 0.2, 0.4, 0.6, 0.8, 1);
    }

    [TestMethod]
    public void SignedLinearTicks_AreAlignedToZero()
    {
        GraphTick[] ticks = GraphTicks.Create(new(-7, 21), GraphScale.Linear, 4);
        ticks.Select(tick => tick.Value).Should().Equal(-7, 0, 10, 20, 21);
    }

    [TestMethod]
    public void LogarithmicTicks_UsePowersOfTen()
    {
        GraphTick[] ticks = GraphTicks.Create(new(1, 1000), GraphScale.Logarithmic, 10);
        ticks.Select(tick => tick.Value).Should().Equal(1, 10, 100, 1000);
        ticks[1].Position.Should().BeApproximately(1d / 3, 1e-14);
        ticks[2].Position.Should().BeApproximately(2d / 3, 1e-14);
    }

    [TestMethod]
    public void SparseLogarithmicTicks_StayBoundedAcrossExtremeDomain()
    {
        GraphTick[] ticks = GraphTicks.Create(new(double.Epsilon, double.MaxValue), GraphScale.Logarithmic, 5);
        ticks.Length.Should().BeLessThanOrEqualTo(8);
        AssertOrdered(ticks);
    }

    [TestMethod]
    public void ExtremeLinearTicks_StayFinite()
    {
        AssertOrdered(GraphTicks.Create(new(-double.MaxValue, double.MaxValue), GraphScale.Linear, 5));
        AssertOrdered(GraphTicks.Create(new(-double.MaxValue, double.MaxValue), GraphScale.Linear, 1));
        AssertOrdered(GraphTicks.Create(new(0, double.Epsilon), GraphScale.Linear, 5));
        AssertOrdered(GraphTicks.Create(new(1e300, Math.BitIncrement(Math.BitIncrement(1e300))), GraphScale.Linear, 5));
    }

    [TestMethod]
    public void InvalidTickArguments_AreRejected()
    {
        Action automatic = () => GraphTicks.Create(GraphRange.Automatic, GraphScale.Linear, 5);
        automatic.Should().Throw<ArgumentException>();
        Action intervals = () => GraphTicks.Create(new(0, 100), GraphScale.Linear, 0);
        intervals.Should().Throw<ArgumentOutOfRangeException>();
        Action scale = () => GraphTicks.Create(new(0, 100), (GraphScale)99, 5);
        scale.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static void AssertOrdered(GraphTick[] ticks)
    {
        ticks.Length.Should().BeGreaterThanOrEqualTo(2);
        ticks[0].Position.Should().Be(0);
        ticks[^1].Position.Should().Be(1);
        for (int i = 0; i < ticks.Length; i++)
        {
            double.IsFinite(ticks[i].Value).Should().BeTrue();
            double.IsFinite(ticks[i].Position).Should().BeTrue();
            ticks[i].Position.Should().BeInRange(0, 1);
            if (i > 0)
            {
                ticks[i].Value.Should().BeGreaterThan(ticks[i - 1].Value);
                ticks[i].Position.Should().BeGreaterThan(ticks[i - 1].Position);
            }
        }
    }
}
