// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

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
        var periods = CosineErrorTests.Months(Months);
        var held = CoverageSimulation.Run(Cases, 2, random =>
        {
            var x = CoverageSimulation.Autoregression(random, Months, 0);
            var z = CoverageSimulation.Autoregression(random, Months, 0);
            var y = CoverageSimulation.Autoregression(random, Months, 0);
            var design = new Modeling.DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build();
            var fit = GeneralizedLinearModel.FitGaussian(new Modeling.RegressionSpec(
                design, Modeling.Response.Gaussian(y), Modeling.Link.Identity)).GetFitOrThrow();
            var both = Modeling.Contrast.Stack([.. fit.Schema.Columns.Skip(1).Select(Modeling.Contrast.ForColumn)]);
            var test = fit.WithErrors(ErrorMethod.NearbyPeriods(periods)).WaldTest(both.EqualTo());

            // Without the correction, the test would use F with 2 and 9 degrees of freedom.
            var plain = new FDistribution(2, 9).UpperProbability(test.Statistic / test.Scaling);
            return [Accept(test.PValue), Accept(plain)];
        });
        Assert.InRange(held[0], 0.935, 0.965);
        Assert.True(held[1] < 0.93, $"The uncorrected test held {held[1]:P1}.");

        static (double, double) Accept(double p) => p >= 0.05 ? (0, 0) : (1, 1);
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
