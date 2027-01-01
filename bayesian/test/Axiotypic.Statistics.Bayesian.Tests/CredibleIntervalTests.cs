// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class CredibleIntervalTests
{
    [Fact]
    public void CentralAndShortestIntervalsConvergeToDifferentHalvesOfAnIncreasingDensity()
    {
        // Beta(4, 1) has CDF x^4. Its density increases, so the shortest half ends at one.
        foreach (var n in new[] { 16, 256, 4096 })
        {
            var grid = Enumerable.Range(0, n).Select(i => Math.Pow((i + 0.5) / n, 0.25)).ToArray();
            var draws = Variable(grid);
            var central = draws.Summary(0, level: 0.5, TestContext.Current.CancellationToken);
            var shortest = draws.ShortestInterval(0.5);

            // On this part of the grid the quantile function has slope below one.
            var tolerance = 1.0 / n;
            Assert.Equal(Math.Pow(0.25, 0.25), central.Lower, tolerance);
            Assert.Equal(Math.Pow(0.75, 0.25), central.Upper, tolerance);
            Assert.Equal(Math.Pow(0.5, 0.25), shortest.Lower, tolerance);
            Assert.Equal(1.0, shortest.Upper, tolerance);
            Assert.Equal(Shortest(grid[n / 2], grid[^1], 0.5, level: 0.5), shortest);
        }
    }

    [Fact]
    public void TheDefaultSummaryStillInterpolatesTheFifthAndNinetyFifthPercentiles()
    {
        var draws = Variable([20, 0, 60, 40]);
        var central = DefaultSummary(draws);
        Assert.Equal(3.0, central.Lower, 12);
        Assert.Equal(57.0, central.Upper, 12);
        Assert.Equal(Shortest(0, 60, 1), draws.ShortestInterval());
        Assert.Equal(central, draws.Summary(0, 0.9, TestContext.Current.CancellationToken));
    }

    // The original call must still pick the first element and the 90% interval.
    private static ElementSummary DefaultSummary(VariableDraws draws) => draws.Summary();

    [Fact]
    public void AConstantSampleHasFullMassAtOnePoint()
    {
        Assert.Equal(Shortest(3, 3, 1, level: 0.5), Variable([3, 3, 3, 3]).ShortestInterval(0.5));
        Assert.Equal(Shortest(3, 3, 1), Variable([3]).ShortestInterval());
    }

    [Fact]
    public void EqualWidthsFavorTheLowerModeAndHigherCoverageCanSpanTheGap()
    {
        var draws = Variable([11, 0, 10, 1, 11, 0]);
        Assert.Equal(Shortest(0, 1, 0.5, level: 0.5), draws.ShortestInterval(0.5));
        Assert.Equal(Shortest(0, 11, 1, level: 0.75), draws.ShortestInterval(0.75));
        Assert.Equal(Shortest(0, 0, 2.0 / 6, level: 0.2), draws.ShortestInterval(0.2));
    }

    [Fact]
    public void BothEndpointsIncludeAllTiesAndExcludedRowsHaveNoMass()
    {
        double[] weights = [0.125, 0, 0.25, 0.125, 0.25, 0, 0.25];
        var draws = Variable([5, double.NaN, 4, 4, 5, 100, -1], weights);
        var interval = draws.ShortestInterval(0.5);
        Assert.Equal(Shortest(4, 5, 0.75, level: 0.5), interval);
        Assert.Equal(interval.CoveredMass, draws.Probability(x => x >= interval.Lower && x <= interval.Upper));
        Assert.Equal(Shortest(-1, 5, 1), draws.ShortestInterval());
        Assert.Equal(new[] { 5.0, double.NaN, 4, 4, 5, 100, -1 }, draws.Draws());
    }

    [Fact]
    public void NineTenthsOfTenDrawsNeedsOnlyNineEvenWithRoundedWeights()
    {
        double[] values = [100, 3, 2, 0, 8, 7, 4, 5, 6, 1];
        var expected = Shortest(0, 8, 0.9);
        Assert.Equal(expected, Variable(values).ShortestInterval());
        Assert.Equal(expected, Variable(values, Enumerable.Repeat(0.1, 10).ToArray()).ShortestInterval());
    }

    [Fact]
    public void TheWindowUsesMassInsteadOfDrawCount()
    {
        var draws = Variable([0, 1, 2, 50], [0.125, 0.125, 0.125, 0.625]);
        Assert.Equal(Shortest(50, 50, 0.625, level: 0.5), draws.ShortestInterval(0.5));
        Assert.Equal(Shortest(2, 50, 0.75, level: 0.75), draws.ShortestInterval(0.75));
    }

    [Fact]
    public void TheSearchPoolsChainsForOnlyTheRequestedElement()
    {
        var draws = new VariableDraws(2, 2, "x", 2, null, null, false);
        draws.Store(0, 0, [0, 20], ParameterTransform.Identity);
        draws.Store(0, 1, [0, 9], ParameterTransform.Identity);
        draws.Store(1, 0, [0, 10], ParameterTransform.Identity);
        draws.Store(1, 1, [0, 0], ParameterTransform.Identity);
        Assert.Equal(Shortest(9, 10, 0.5, level: 0.5), draws.ShortestInterval(0.5, element: 1));
    }

    [Fact]
    public void WidthsThatRoundTogetherCanStillBeOrdered()
    {
        var max = double.MaxValue;
        Assert.Equal(Shortest(1, max, 2.0 / 3, level: 0.5),
            Variable([-max, 1, max]).ShortestInterval(0.5));
        Assert.Equal(Shortest(-max / 2, max, 0.75, level: 0.75),
            Variable([-max, -max / 2, 0.75 * max, max]).ShortestInterval(0.75));
    }

    [Fact]
    public void InvalidLevelsAndElementsAreRejected()
    {
        var draws = Variable([1]);
        foreach (var level in new[] { double.NaN, double.NegativeInfinity, 0, 1, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => draws.ShortestInterval(level));
        }

        Assert.Throws<ArgumentOutOfRangeException>("element", () => draws.ShortestInterval(element: -1));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => draws.ShortestInterval(element: 1));
    }

    private static CredibleInterval Shortest(double lower, double upper, double mass, double level = 0.9) =>
        new(lower, upper, mass) { Level = level, Kind = SummaryInterval.Shortest };

    private static VariableDraws Variable(double[] values, double[]? weights = null)
    {
        var draws = new VariableDraws(1, values.Length, "x", 1, null, null, false);
        for (var i = 0; i < values.Length; i++)
        {
            if (double.IsNaN(values[i]))
            {
                draws.MarkExcluded(0, i);
            }
            else
            {
                draws.Store(0, i, values.AsSpan(i, 1), ParameterTransform.Identity);
            }
        }

        return draws.WithEstimation(weights, RowOrder.Steps);
    }
}
