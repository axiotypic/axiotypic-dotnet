// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public sealed class MetricsRangeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OppositeResidualsKeepTheirLowBitsInEitherOrder(bool reverse)
    {
        const double m = double.MaxValue;
        double[] targets = reverse ? [-m, m] : [m, -m];
        var p = Math.ScaleB(1, 997);

        // The mean magnitude is m. The root of m² + p² rounds to m, but
        // doubling p takes the root past the overflow midpoint.
        Assert.Equal(m, Metrics.MeanAbsoluteError(targets, [p, p]));
        Assert.Equal(m, Metrics.RootMeanSquaredError(targets, [p, p]));
        Assert.Equal(m, Metrics.MeanAbsoluteError(targets, [2 * p, 2 * p]));
        Assert.Equal(double.PositiveInfinity, Metrics.RootMeanSquaredError(targets, [2 * p, 2 * p]));
    }

    [Fact]
    public void ScoresRoundToEvenAtTheLastTwoMidpoints()
    {
        const double m = double.MaxValue;
        var halfSpacing = Math.ScaleB(1, 970);
        var previous = Math.BitDecrement(m);
        Assert.Equal(previous, Metrics.MeanAbsoluteError([m], [halfSpacing]));
        Assert.Equal(previous, Metrics.RootMeanSquaredError([m], [halfSpacing]));
        Assert.Equal(double.PositiveInfinity, Metrics.MeanAbsoluteError([m], [-halfSpacing]));
        Assert.Equal(double.PositiveInfinity, Metrics.RootMeanSquaredError([m], [-halfSpacing]));
    }

    [Fact]
    public void RoundingTheSquareUpDoesNotBreakAnEvenTie()
    {
        // After scaling, (1.5 + 2⁻⁵³)² rounds up to the successor of 2.25.
        // Its rounded square root would select the odd neighbor above the tie.
        var even = Math.ScaleB(1.5, 1023);
        Assert.Equal(even, Metrics.RootMeanSquaredError([even], [-Math.ScaleB(1, 970)]));
    }

    [Fact]
    public void TheRootCanRoundUpWhenTheMeanRoundsDown()
    {
        const double m = double.MaxValue;
        var previous = Math.BitDecrement(m);
        // The mean is exactly halfway. The nonzero variance puts the root just above it.
        Assert.Equal(previous, Metrics.MeanAbsoluteError([previous, m], [0, 0]));
        Assert.Equal(m, Metrics.RootMeanSquaredError([previous, m], [0, 0]));

        // Even the smallest positive input puts the mean below the overflow tie.
        var spacing = m - previous;
        Assert.Equal(m, Metrics.MeanAbsoluteError([m, m], [-spacing, double.Epsilon]));
        Assert.Equal(double.PositiveInfinity, Metrics.RootMeanSquaredError([m, m], [-spacing, double.Epsilon]));
    }

    [Theory]
    [InlineData(new double[] { 1, 2, 3, 4 }, new double[] { 1, 3, 5, 14 }, 1.5)]
    [InlineData(new double[] { 1, 2, 3 }, new double[] { 1, 2.5, 1e300 }, 0.5)]
    [InlineData(new double[] { 7 }, new double[] { 4 }, 3)]
    public void TheMedianErrorIgnoresTheSizeOfTheLargestOnes(double[] targets, double[] predictions, double expected)
    {
        Assert.Equal(expected, Metrics.MedianAbsoluteError(targets, predictions));
        Array.Reverse(targets);
        Array.Reverse(predictions);
        Assert.Equal(expected, Metrics.MedianAbsoluteError(targets, predictions));
    }

    [Fact]
    public void TheMedianOfTwoErrorsCanFitWhenOneOverflows()
    {
        const double m = double.MaxValue;
        Assert.Equal(m, Metrics.MedianAbsoluteError([m, 0], [-m, 0]));
        Assert.Equal(double.PositiveInfinity, Metrics.MedianAbsoluteError([m, m], [-m, 0]));
        Assert.Equal(double.PositiveInfinity, Metrics.MedianAbsoluteError([m], [-m]));
        Assert.Equal(double.Epsilon, Metrics.MedianAbsoluteError([double.Epsilon], [0]));
    }

    [Fact]
    public void AnInvalidRowIsNamedInOrder()
    {
        foreach (var metric in new RegressionMetric[] { Metrics.MeanAbsoluteError, Metrics.MedianAbsoluteError })
        {
            var error = Assert.Throws<ArgumentException>("predictions", () => metric([1, 2, double.NaN], [1, double.NaN, 3]));
            Assert.StartsWith("The prediction at row 1 must be finite.", error.Message, StringComparison.Ordinal);
            error = Assert.Throws<ArgumentException>("targets", () => metric([1, double.NegativeInfinity], [1, double.NaN]));
            Assert.StartsWith("The target at row 1 must be finite.", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("targets", () => metric([], []));
            Assert.Throws<ArgumentException>("predictions", () => metric([1], []));
        }
    }
}
