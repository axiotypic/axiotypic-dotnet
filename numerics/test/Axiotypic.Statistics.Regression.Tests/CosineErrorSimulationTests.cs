// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Reproduces a trial with 120 months, whose results are in <c>docs/forecasting-plan.md</c>.</summary>
[Trait("Tier", "Slow")]
public sealed class CosineErrorSimulationTests
{
    private const int Cases = 10_000;
    private const int Months = 120;

    [Fact]
    public void TheCosineMethodHelpsWithMonthlyDependenceOnlyInTheOrderOfTheMonths()
    {
        var periods = CosineErrorTests.Months(Months);

        // The driver and the errors both have a correlation of 0.8 between neighboring months.
        var shares = CoverageSimulation.Run(Cases, 3, random =>
        {
            var driver = CoverageSimulation.Autoregression(random, Months, 0.8);
            var errors = CoverageSimulation.Autoregression(random, Months, 0.8);
            var ordered = CoverageSimulation.FitLine(driver, errors);
            var order = Shuffle(random);
            var shuffled = CoverageSimulation.FitLine(
                Array.ConvertAll(order, i => driver[i]), Array.ConvertAll(order, i => errors[i]));
            return [ordered.GetCoefficientTest(1).GetConfidenceInterval(), Cosine(ordered), Cosine(shuffled)];
        });

        // The trial also had 10,000 cases.
        CoverageSimulation.Check(0.65, 10_000, shares[0], Cases);
        CoverageSimulation.Check(0.90, 10_000, shares[1], Cases);
        CoverageSimulation.Check(0.68, 10_000, shares[2], Cases);

        (double Lower, double Upper) Cosine(GaussianFit fit) =>
            fit.WithErrors(ErrorMethod.NearbyPeriods(periods)).GetCoefficientTest(1).GetConfidenceInterval();
    }

    [Fact]
    public void AJointTestOfTwoDriversRejectsAboutAsOftenAsItsLevelWithoutDependence()
    {
        // With independent rows the correction for several restrictions is right, apart from the estimated design.
        var held = JointTest(0);
        Assert.InRange(held[0], 0.935, 0.965);

        // Four standard errors of a difference between shares near 94% are 1.35 points.
        Assert.True(held[1] < held[0] - 0.0135, $"The test held {held[0]:P1}, and {held[1]:P1} without the correction.");
    }

    [Fact]
    public void AJointTestUnderDependenceHoldsLessOftenThanItsLevel() =>
        // Another simulation, with 6,000 cases, held the true values in 88%.
        CoverageSimulation.Check(0.88, 6_000, JointTest(0.8)[0], Cases);

    // The shares with the correction for several restrictions and without it.
    private static double[] JointTest(double correlation)
    {
        var periods = CosineErrorTests.Months(Months);
        return CoverageSimulation.Run(Cases, 2, random =>
        {
            var x = CoverageSimulation.Autoregression(random, Months, correlation);
            var z = CoverageSimulation.Autoregression(random, Months, correlation);
            var y = CoverageSimulation.Autoregression(random, Months, correlation);
            var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build();
            var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(
                design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
            var both = Contrast.Stack([.. fit.Schema.Columns.Skip(1).Select(Contrast.ForColumn)]);
            var test = fit.WithErrors(ErrorMethod.NearbyPeriods(periods)).WaldTest(both.EqualTo());

            // Without the correction, the test would use F with 2 and 9 degrees of freedom.
            var plain = new FDistribution(2, 9).UpperProbability(test.Statistic / test.Scaling);
            return [Accept(test.PValue), Accept(plain)];
        });

        static (double, double) Accept(double p) => p >= 0.05 ? (0, 0) : (1, 1);
    }

    /// <summary>Another simulation of the same cases gave the figures. The limits are those of <c>Check</c>.</summary>
    [Theory]
    [InlineData(120, 0.95, 0.78)]
    [InlineData(60, 0.8, 0.88)]
    public void StrongerDependenceAndShorterSeriesHoldTheSlopeLessOften(int months, double correlation, double other)
    {
        var periods = CosineErrorTests.Months(months);
        var share = CoverageSimulation.Run(Cases, 1, random =>
        {
            var fit = CoverageSimulation.FitLine(CoverageSimulation.Autoregression(random, months, correlation),
                CoverageSimulation.Autoregression(random, months, correlation));
            return [fit.WithErrors(ErrorMethod.NearbyPeriods(periods)).GetCoefficientTest(1).GetConfidenceInterval()];
        })[0];
        CoverageSimulation.Check(other, Cases, share, Cases);
    }

    private static int[] Shuffle(IRandomSource random)
    {
        int[] order = [.. Enumerable.Range(0, Months)];
        for (var i = Months - 1; i > 0; i--)
        {
            var j = random.NextInt32(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        return order;
    }
}
