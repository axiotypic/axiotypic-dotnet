// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Count models with counts so large that rounding in a fitted log mean shows in the deviance.</summary>
public sealed class LargeCountTests
{
    private static RegressionSpec Example()
    {
        int[] events = [29424, 25530, 59149, 50535, 117004, 100040, 232790, 199115, 463818, 394805, 917809, 785287,
            1829058, 1561273, 3632343, 3102142, 7211268];
        var rows = Enumerable.Range(0, events.Length).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", rows)
            .Continuous("even", rows.Select(i => 1 - i % 2).ToArray()).Build();
        return new RegressionSpec(design, Response.Poisson(events), Link.Log);
    }

    [Fact]
    public void RoundingInTheDevianceDoesNotPreventAFit()
    {
        var fit = GeneralizedLinearModel.FitPoisson(Example()).GetFitOrThrow();
        // Newton's method in mpmath with 60 significant digits.
        double[] expected = [9.7980547670798041, 0.34329296780978876, 0.50073314952713361];
        double[] errors = [0.0011291052556531414, 8.0945293864127336e-5, 0.00048578351299639983];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], fit.Coefficients[i], 1e-11);
            Assert.Equal(1, Math.Sqrt(fit.Covariance[i, i]) / errors[i], 1e-9);
        }

        Assert.InRange(fit.Iterations, 1, 12);
    }

    // Two groups with the same counts at each x have the same fitted line, so the exact statistic is zero. Rounding of
    // the log means can make the deviance of the larger model the larger of the two, by about 1e-9 for counts near 1e9.
    [Theory]
    [InlineData(0, new[] { 59976, 66520, 73056, 80658, 89416 })]
    [InlineData(0, new[] { 601535, 662576, 731663, 808545, 895564 })]
    [InlineData(0, new[] { 599229, 663981, 732154, 808376, 896635 })]
    [InlineData(0, new[] { 5996528, 6634605, 7327621, 8096982, 8953544 })]
    [InlineData(0, new[] { 59985342, 66321187, 73277636, 81007290, 89505403 })]
    [InlineData(0, new[] { 599984653, 663113110, 732887931, 809884176, 895150173 })]
    [InlineData(200_000_000, new[] { 75515340, 85115207, 95006588, 105009337, 114887761 })]
    [InlineData(2_000_000_000, new[] { 755105063, 851076334, 950086129, 1049939233, 1148872523 })]
    public void RoundingInTheDevianceDoesNotPreventAComparison(int trials, int[] counts)
    {
        var (full, reduced) = FitTwoEqualGroups(counts, trials, CountFitOptions.DefaultTolerance);
        var test = LikelihoodRatioTest.Compare(reduced, full);
        Assert.InRange(test.Statistic, 0, 1e-7);
        Assert.InRange(test.PValue, 0.999, 1);
    }

    [Theory]
    [InlineData(0, new[] { 6, 7, 7, 8, 9 })]
    [InlineData(0, new[] { 599984653, 663113110, 732887931, 809884176, 895150173 })]
    [InlineData(2_000_000_000, new[] { 900000000, 300000000, 700000000, 200000000, 800000000 })]
    public void ALargerModelThatStoppedTooEarlyIsStillRefused(int trials, int[] counts)
    {
        // With this tolerance the larger model stops after one step, short of the maximum that the smaller one reaches.
        var (full, reduced) = FitTwoEqualGroups(counts, trials, 0.9);
        Assert.Equal(1, full.Iterations);
        Assert.InRange(full.Deviance - reduced.Deviance, 1e-3, double.MaxValue);
        var error = Assert.Throws<InvalidOperationException>(() => LikelihoodRatioTest.Compare(reduced, full));
        Assert.StartsWith("The larger model has a worse fit.", error.Message, StringComparison.Ordinal);
    }

    // Trials of zero give Poisson counts. Only the larger model has a term for the group and uses the tolerance.
    private static (CountFit Full, CountFit Reduced) FitTwoEqualGroups(int[] counts, int trials, double tolerance)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0, 1, 2, 3, 4, 0, 1, 2, 3, 4])
            .Continuous("group", [0, 0, 0, 0, 0, 1, 1, 1, 1, 1]).Build();
        int[] both = [.. counts, .. counts];
        var spec = trials == 0
            ? new RegressionSpec(design, Response.Poisson(both), Link.Log)
            : new RegressionSpec(design, Response.Binomial(both, trials), Link.Logit);
        return (Fit(spec, tolerance), Fit(spec.Without(design.Schema.Term("group")), CountFitOptions.DefaultTolerance));

        static CountFit Fit(RegressionSpec spec, double tolerance) => spec.Response is PoissonResponse
            ? GeneralizedLinearModel.FitPoisson(spec, tolerance: tolerance).GetFitOrThrow()
            : GeneralizedLinearModel.FitBinomial(spec, tolerance: tolerance).GetFitOrThrow();
    }

    [Fact]
    public void AStepThatOvershootsIsStillShortened()
    {
        // The first full step adds about 99 to the log mean of the last row. Later full steps lower it by only about 1
        // each, so without a shorter step the fit would need more than the 50 iterations allowed.
        var rows = Enumerable.Range(1, 100).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("last", rows.Select(i => i == 100 ? 1 : 0).ToArray()).Build();
        var events = rows.Select(i => i == 100 ? 1000000 : 2).ToArray();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson(events), Link.Log)).GetFitOrThrow();
        Assert.Equal(Math.Log(2), fit.Coefficients[0], 1e-11);
        Assert.Equal(Math.Log(500000), fit.Coefficients[1], 1e-11);
    }

    [Fact]
    public void ALargeScoreDoesNotHideAStepThatOvershoots()
    {
        // The design cannot move the mean of the first row, but its score is about 1000. The first full step adds about
        // 100 to the log mean of another row, and raises the deviance by only about 2e-11.
        var design = new DesignMatrixBuilder().Continuous("x", [0, 100, -100, -1]).Build();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson([1001000, 0, 0, 0]), Link.Log,
            Offset.Fixed([Math.Log(1e6), -125, -125, -80]))).GetFitOrThrow();
        // The root of the score equation, from mpmath with 60 significant digits.
        Assert.Equal(0.39994881003972187, fit.Coefficients[0], 1e-11);
    }

    [Fact]
    public void AStepThatOvershootsIsShortenedNearTheLargestDeviance()
    {
        // The deviance is about 1.6e308, and the scores add up to 0.8e308. The largest double is 1.8e308.
        var design = new DesignMatrixBuilder().Continuous("x", [0, 1, -1, -0.1]).Build();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson([0, 1, 0, 0]), Link.Log,
            Offset.Fixed([709, -700, -700, -2.59]))).GetFitOrThrow();
        // The other rows move the root of the score equation away from 700 by less than 1e-32.
        Assert.Equal(700, fit.Coefficients[0], 1e-10);
    }

    [Fact]
    public void AGroupWithoutEventsIsStillSeparated()
    {
        var rows = Enumerable.Range(0, 12).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", rows)
            .Categorical("g", rows.Select(i => i % 3).ToArray(), [0, 1, 2]).Build();
        int[] events = [1003960, 998213, 0, 1012377, 987654, 0, 1001876, 1009341, 0, 995128, 1004417, 0];
        Assert.IsType<Separated>(GeneralizedLinearModel.FitPoisson(
            new RegressionSpec(design, Response.Poisson(events), Link.Log)).Value);
        Assert.IsType<Separated>(GeneralizedLinearModel.FitBinomial(
            new RegressionSpec(design, Response.Binomial(events, 3000000), Link.Logit)).Value);
    }

    [Fact]
    public void ADesignThatLosesRankStillDoesNotConverge()
    {
        // Every trial succeeds in the first row and none does in the others, so there is no finite maximum. The first
        // step does not show that. The second starts where the weights are too small to give two independent columns.
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [-2, -1, -1, -1, -1, -1, 0, 1, 1, 2]).Build();
        const int Trials = 100000000;
        var spec = new RegressionSpec(design, Response.Binomial([Trials, 0, 0, 0, 0, 0, 0, 0, 0, 0], Trials), Link.Logit);
        Assert.IsType<NotConverged>(GeneralizedLinearModel.FitBinomial(spec).Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000000)]
    public void AModelWithoutAFiniteMaximumIsNeverFitted(int events)
    {
        // A change of the coefficients in proportion to (-1, -1, 0, 0) lowers the means of four rows without events and
        // leaves the others alone. The deviance therefore falls ever more slowly and never reaches its limit. Either
        // result is right, because the solver need not notice the separation.
        var design = new DesignMatrixBuilder().Intercept().Continuous("a", [-1, -1, 0, 0, 2, -1, 0])
            .Continuous("b", [2, 2, 1, 1, -2, 2, 2]).Continuous("c", [1, 1, -2, 1, -2, 2, 2]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, events, 0, 0, 0, 0, 0]), Link.Log);
        Assert.True(GeneralizedLinearModel.FitPoisson(spec).Value is Separated or NotConverged);
    }

    [Fact]
    public void TheIterationLimitStillApplies() =>
        Assert.Equal(new NotConverged(4), GeneralizedLinearModel.FitPoisson(Example(), maxIterations: 4).Value);
}
