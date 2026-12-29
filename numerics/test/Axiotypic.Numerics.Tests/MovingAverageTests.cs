// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Numerics;

public sealed class MovingAverageTests
{
    [Fact]
    public void Simple_RequiresACompleteWindow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverage.Simple([], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverage.Simple([1], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverage.Simple([1], -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverage.Simple([1, 2], 3));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Exponential_RejectsInvalidWeightEvenOnEmptyInput(double alpha)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverage.Exponential([], alpha));
    }

    [Fact]
    public void Buffers_RejectOffsetOverlapAndShortDestinationsWithoutWriting()
    {
        double[] values = [1, 2, 3, 4];
        Assert.Throws<NumericsArgumentException>(() => MovingAverage.Simple(values, 2, values.AsSpan(1)));
        Assert.Throws<NumericsArgumentException>(() => MovingAverage.Simple(values, 2, values.AsSpan(0, 2)));
        Assert.Throws<NumericsArgumentException>(() => MovingAverage.Exponential(values.AsSpan(1), 0.5, values));
        Assert.Throws<NumericsArgumentException>(() => MovingAverage.Exponential(values, 0.5, values.AsSpan(0, 3)));
        Assert.Equal([1.0, 2, 3, 4], values);
    }

    [Fact]
    public void Simple_MissingAndInfiniteValuesAffectOnlyTheirOwnWindows()
    {
        double[] values = [double.NaN, 1, 2, double.PositiveInfinity, double.NegativeInfinity, 5, 6, 7];
        double[] expected = [double.NaN, 1.5, double.PositiveInfinity, double.NaN, double.NegativeInfinity, 5.5, 6.5];
        Assert.Equal(expected, MovingAverage.Simple(values, 2));
        Assert.Equal(values, MovingAverage.Simple(values, 1));
    }

    [Fact]
    public void Simple_CompensatesForCancellationAndKeepsExtremeFiniteMeansFinite()
    {
        double[] values = [double.MaxValue, 1, -double.MaxValue, 2, double.MaxValue];
        Assert.Equal([1.0 / 3, (3 - double.MaxValue) / 3, 2.0 / 3], MovingAverage.Simple(values, 3));
        Assert.Equal([1.0 / 3, 1.0 / 3], MovingAverage.Simple([1e100, 1, -1e100, 1e100], 3));
        Assert.Equal([double.Epsilon], MovingAverage.Simple([double.Epsilon, double.Epsilon], 2));
        double[] huge = [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue];
        Assert.Equal([double.MaxValue, double.MaxValue], MovingAverage.Simple(huge, 3));
    }

    [Fact]
    public void Simple_LargeDepartingSamplesCannotEraseTheRestOfTheWindow()
    {
        double[] values = [1e200, 1e100, 1, 1, 1];
        Assert.Equal(1, MovingAverage.Simple(values, 3)[2]);
        MovingAverage.Simple(values, 3, values);
        Assert.Equal(1, values[2]);
    }

    [Fact]
    public void Simple_LargeOpposingValuesCancelAcrossTheScalingThreshold()
    {
        double[] values = [1e298, 1, -2e298, 1e298];
        Assert.Equal(0.25, MovingAverage.Simple(values, 4)[0]);
    }

    [Fact]
    public void Exponential_KeepsTheRemainderWhenOppositeSignsNearlyCancel()
    {
        // The next value above 1 differs by 2^-52. Above 3 the gap is 2^-51.
        var remainder = double.ScaleB(1, -53);
        Assert.Equal(remainder, MovingAverage.Exponential([-1, double.BitIncrement(1)], 0.5)[1]);
        Assert.Equal(remainder, MovingAverage.Exponential([-1, double.BitIncrement(3)], 0.25)[1]);
        double[] values = [double.BitIncrement(3), -1, 0];
        MovingAverage.Exponential(values, 0.75, values);
        Assert.Equal(remainder, values[1]);
        Assert.Equal(remainder / 4, values[2]);
    }

    [Fact]
    public void Exponential_FirstObservationSeedsTheRecurrence()
    {
        Assert.Empty(MovingAverage.Exponential([], 0.25));
        Assert.Equal([3.0, 3.5, 4.25], MovingAverage.Exponential([3, 5, 6.5], 0.25));
        double[] values = [double.MaxValue, -double.MaxValue, double.NaN, 4];
        Assert.Equal([double.MaxValue, 0, double.NaN, double.NaN], MovingAverage.Exponential(values, 0.5));
        Assert.Equal(values, MovingAverage.Exponential(values, 1));
    }

    [Fact]
    public void Simple_AgreesWithDirectSummationForEveryWindowWidth()
    {
        var values = Enumerable.Range(0, 97).Select(i => Math.Cos(i * 0.37)).ToArray();
        for (var window = 1; window <= values.Length; window++)
        {
            var means = MovingAverage.Simple(values, window);
            Assert.Equal(values.Length - window + 1, means.Length);
            for (var i = 0; i < means.Length; i++)
            {
                var expected = Stats.Mean<double, double>(values.AsSpan(i, window));
                Assert.Equal(expected, means[i], 1e-15);
            }
        }
    }
}
