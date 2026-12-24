// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Checks the estimates and tests of a design in which some columns are combinations of others.</summary>
public sealed partial class DesignRankTests
{
    // Three groups with means 2, 5 and 9, and 2, 3 and 4 rows. The squared residuals add up to 2 + 2 + 10 = 14 on six
    // degrees of freedom.
    private static readonly int[] s_groups = [0, 1, 2, 1, 0, 2, 2, 1, 2];
    private static readonly double[] s_response = [1, 4, 7, 5, 3, 8, 11, 6, 10];

    [Fact]
    public void GroupDifferencesMatchTheGroupMeansAndAFullRankFit()
    {
        var fit = Estimable(EveryGroup(s_groups, 3), Response.Gaussian(s_response));
        Assert.Equal(["g2"], fit.DesignRank.AliasedColumns.Select(column => column.DisplayName));
        var contrast = Rows(fit, [0, 1, -1, 0], [0, 1, 0, -1], [0, 0, 1, -1], [1, 1, 0, 0]);
        var estimates = fit.Estimate(contrast);

        // The same groups with one of them as the reference, which is a design of full rank.
        var reference = new DesignMatrixBuilder().Intercept().Categorical<int>("g", s_groups, [0, 1, 2]).Build();
        var ordinary = GeneralizedLinearModel.FitGaussian(new RegressionSpec(reference, Response.Gaussian(s_response), Link.Identity)).GetFitOrThrow();
        var expected = ordinary.Estimate(Contrast.Stack(Contrast.Linear(reference.Schema, [0, -1, 0]),
            Contrast.Linear(reference.Schema, [0, 0, -1]), Contrast.Linear(reference.Schema, [0, 1, -1]), Contrast.Linear(reference.Schema, [1, 0, 0])));

        double[] values = [2 - 5, 2 - 9, 5 - 9, 2], inverseCounts = [1 / 2.0 + 1 / 3.0, 1 / 2.0 + 1 / 4.0, 1 / 3.0 + 1 / 4.0, 1 / 2.0];
        Assert.Same(contrast, estimates.Contrast);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i], estimates[i].Estimate, 1e-12);
            Assert.Equal(Math.Sqrt(14 / 6.0 * inverseCounts[i]), estimates[i].StandardError, 1e-12);
            Assert.Equal(6, estimates[i].DegreesOfFreedom);
            Assert.Equal(expected[i].Estimate, estimates[i].Estimate, 1e-12);
            Assert.Equal(expected[i].StandardError, estimates[i].StandardError, 1e-12);
            Assert.Equal(expected[i].PValue, estimates[i].PValue, 1e-12);
            for (var j = 0; j < values.Length; j++)
            {
                Assert.Equal(expected.Covariance[i, j], estimates.Covariance[i, j], 1e-12);
            }
        }
    }

    [Fact]
    public void TheJointTestComparesTheGroupMeansWithTheirTargets()
    {
        var fit = Estimable(EveryGroup(s_groups, 3), Response.Gaussian(s_response));

        // The rows add up to 55, so the groups explain 2 × 2² + 3 × 5² + 4 × 9² - 55² / 9 = 407 - 3025 / 9 = 638 / 9.
        var equal = fit.WaldTest(Rows(fit, [0, 1, -1, 0], [0, 0, 1, -1]).EqualTo());
        Assert.Equal((2, 6), (equal.NumeratorDegreesOfFreedom, equal.DenominatorDegreesOfFreedom));
        Assert.Equal(638 / 9.0 / 2 / (14 / 6.0), equal.Statistic, 1e-11);
        Assert.Equal(new FDistribution(2, 6).UpperProbability(equal.Statistic), equal.PValue, 1e-12);

        // One restriction gives the square of (2 - 5 + 2) over its standard error.
        var shifted = fit.WaldTest(Rows(fit, [0, 1, -1, 0]).EqualTo([-2]));
        Assert.Equal(1 / (14 / 6.0 * (1 / 2.0 + 1 / 3.0)), shifted.Statistic, 1e-12);
    }

    [Fact]
    public void ACoefficientThatIsNotEstimableIsRefusedByName()
    {
        var design = EveryGroup(s_groups, 3);
        var fit = Estimable(design, Response.Gaussian(s_response));
        Assert.All(design.Schema.Columns, column =>
        {
            var single = Contrast.ForColumn(column);
            Assert.Contains($"'{column.DisplayName}'", Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(single)).Message, StringComparison.Ordinal);
            Assert.Contains($"'{column.DisplayName}'", Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(single.EqualTo())).Message, StringComparison.Ordinal);
        });

        // The message names only the rows that are refused.
        var mixed = Contrast.Stack(Contrast.Linear(design.Schema, [0, 1, 0, 0], "first"),
            Contrast.Linear(design.Schema, [0, 1, -1, 0], "second"), Contrast.Linear(design.Schema, [1, 0, 0, 0], "third"));
        Assert.Contains("'first', 'third',", Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(mixed)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOrdinaryFitStillRefusesADependentDesign()
    {
        var design = EveryGroup(s_groups, 3);
        Response[] responses = [Response.Gaussian(s_response), Response.Poisson(s_groups), Response.Binomial(s_groups, 3)];
        Link[] links = [Link.Identity, Link.Log, Link.Logit];
        Assert.All(responses.Zip(links), pair =>
            Assert.IsType<RankDeficient>(GeneralizedLinearModel.Fit(new RegressionSpec(design, pair.First, pair.Second)).Value));
    }

    [Fact]
    public void IndependentColumnsGiveTheOrdinaryEstimates()
    {
        var design = WithIntercept(("x", Uniform(1, 40)), ("y", Uniform(2, 40)));
        var spec = new RegressionSpec(design, Response.Gaussian(Uniform(3, 40)), Link.Identity);
        var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
        var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

        Assert.Empty(fit.DesignRank.AliasedColumns);
        Assert.All(design.Schema.Columns, column =>
            Assert.Equal(ordinary.Estimate(Contrast.ForColumn(column))[0], fit.Estimate(Contrast.ForColumn(column))[0]));
    }

    [Fact]
    public void RatesOfGroupsMatchTheirTotals()
    {
        // The log rate of a group is log(events / exposure), and its variance is 1 / events. The groups have 5, 15 and 27
        // events in 5, 9 and 16 units of exposure.
        int[] events = [2, 4, 7, 5, 3, 8, 9, 6, 3];
        double[] exposure = [1, 2, 3, 3, 4, 5, 6, 4, 2];
        var fit = Estimable(EveryGroup(s_groups, 3), Response.Poisson(events), Link.Log, Offset.LogExposure(exposure));

        var estimates = fit.Estimate(Rows(fit, [0, 1, -1, 0], [1, 0, 0, 1]));
        Assert.Equal(Math.Log(5 / 5.0) - Math.Log(15 / 9.0), estimates[0].Estimate, 1e-9);
        Assert.Equal(Math.Sqrt(1 / 5.0 + 1 / 15.0), estimates[0].StandardError, 1e-9);
        Assert.Equal(Math.Log(27 / 16.0), estimates[1].Estimate, 1e-9);
        Assert.Equal(Math.Sqrt(1 / 27.0), estimates[1].StandardError, 1e-9);
        Assert.Null(estimates[0].DegreesOfFreedom);
        Assert.Null(fit.WaldTest(Rows(fit, [0, 1, -1, 0]).EqualTo()).DenominatorDegreesOfFreedom);
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(Rows(fit, [0, 1, 0, 0])));
    }

    [Fact]
    public void OddsOfGroupsMatchTheirTotals()
    {
        // The log odds of a group are log(successes / failures), with variance 1 / successes + 1 / failures. The groups
        // have 5 of 20, 15 of 30 and 27 of 40 successes.
        int[] successes = [2, 4, 7, 5, 3, 8, 9, 6, 3];
        var fit = Estimable(EveryGroup(s_groups, 3), Response.Binomial(successes, 10), Link.Logit);

        var difference = fit.Estimate(Rows(fit, [0, 1, 0, -1]))[0];
        Assert.Equal(Math.Log(5 / 15.0) - Math.Log(27 / 13.0), difference.Estimate, 1e-9);
        Assert.Equal(Math.Sqrt(1 / 5.0 + 1 / 15.0 + 1 / 27.0 + 1 / 13.0), difference.StandardError, 1e-9);
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(Rows(fit, [0, 1, 0, 0])));
    }

    // The fit leaves out the later columns, so another order leaves out others. If the solver accepts the columns that
    // are left in both orders, the answers must not depend on that.
    [Theory]
    [MemberData(nameof(ContrastDesigns))]
    public void TheOrderOfTheColumnsDoesNotChangeTheEstimates(string name)
    {
        const int Rows = 60;
        var (design, estimable, refused) = s_contrasts[name](Rows);
        var response = Response.Gaussian(Uniform(9, Rows));
        int[] forward = [.. Enumerable.Range(0, design.ColumnCount)], backward = [.. forward.Reverse()];
        DesignMatrix Order(int[] order) => Without([.. order.Select(j => ($"x{j}", Column(design, j)))]);
        EstimableFit first = Estimable(Order(forward), response), second = Estimable(Order(backward), response);
        Assert.NotEqual(first.DesignRank.AliasedColumns.Select(column => column.DisplayName).Order(),
            second.DesignRank.AliasedColumns.Select(column => column.DisplayName).Order());

        Assert.All(estimable, weights =>
        {
            var a = first.Estimate(DesignRankTests.Rows(first, weights))[0];
            var b = second.Estimate(DesignRankTests.Rows(second, [.. weights.Reverse()]))[0];

            // Compare on the scale of the standard error, because an estimate can be near zero.
            Assert.Equal(a.Estimate / a.StandardError, b.Estimate / a.StandardError, 1e-4);
            Assert.Equal(1, b.StandardError / a.StandardError, 1e-4);
        });
        Assert.All(refused, weights =>
            Assert.Throws<ArgumentException>("contrast", () => first.Estimate(DesignRankTests.Rows(first, weights))));
    }

    [Theory]
    [MemberData(nameof(ContrastDesigns))]
    public void AnExactResponseGivesTheValuesThatMadeIt(string name)
    {
        // Every set of coefficients that fits these data gives an estimable contrast the same value. This set made them.
        var (design, estimable, _) = s_contrasts[name](60);
        double[] sizes = [.. Enumerable.Range(0, design.ColumnCount).Select(j => Column(design, j).Max(Math.Abs))];
        double[] coefficients = [.. sizes.Select((size, j) => (j * j + 1) / size)];
        double[] response = [.. Enumerable.Range(0, 60).Select(i => coefficients.Select((value, j) => value * design[i, j]).Sum())];
        var fit = Estimable(design, Response.Gaussian(response));

        Assert.All(estimable, weights =>
        {
            var expected = coefficients.Zip(weights, (value, weight) => value * weight).Sum();
            var terms = coefficients.Zip(weights, (value, weight) => Math.Abs(value * weight)).Sum();
            var estimate = fit.Estimate(Rows(fit, weights));

            // The rounding of the response, about 2e-16 of its size, moves the estimate by that times the standard error
            // of the contrast when σ is 1. A noisy response gives that standard error.
            var noisy = Estimable(design, Response.Gaussian(Uniform(9, 60)));
            var unit = noisy.Estimate(Rows(noisy, weights))[0].StandardError / 0.3;
            var tolerance = 1e-12 * terms + 1e-12 * unit;
            Assert.True(Math.Abs(expected) > 10 * tolerance, "An estimate of zero would pass.");
            Assert.Equal(expected, estimate.Values[0], tolerance);
        });
    }

    [Fact]
    public void ADesignWithMoreColumnsThanRowsCanBeFitted()
    {
        // Two rows for each of four cells, and a column for each factor level, each cell and the intercept.
        int[] rows = [.. Enumerable.Range(0, 8)];
        double[] Is(Func<int, bool> choose) => [.. rows.Select(i => choose(i) ? 1.0 : 0)];
        var design = WithIntercept([("a", Is(i => i % 2 == 0)), ("b", Is(i => i % 2 == 1)), ("x", Is(i => i / 2 % 2 == 0)), ("y", Is(i => i / 2 % 2 == 1)),
            .. Enumerable.Range(0, 4).Select(cell => ($"cell {cell}", Is(i => i % 4 == cell)))]);
        Assert.True(design.ColumnCount > design.RowCount);
        var fit = Estimable(design, Response.Gaussian([1, 5, 2, 9, 3, 7, 4, 13]));
        Assert.Equal(4, fit.DesignRank.Rank);

        // The cell means are 2, 6, 3 and 11, and the squared residuals add up to 2 + 2 + 2 + 8 = 14 on four degrees of freedom.
        var estimate = fit.Estimate(Rows(fit, [0, 1, -1, 0, 0, 1, -1, 0, 0]))[0];
        Assert.Equal(2 - 6, estimate.Estimate, 1e-12);
        Assert.Equal(Math.Sqrt(14 / 4.0), estimate.StandardError, 1e-12);
    }

    [Fact]
    public void TheNamesOfTheDataDoNotMatter()
    {
        // The fit makes up names for the columns that it keeps. They must differ from these.
        double[] values = [2, 4, 7, 5, 3, 8, 9, 6, 3];
        foreach (var name in new[] { "0", "1", "x", "x0" })
        {
            var response = Response.Gaussian(ReadOnlySeries.Create(values, name: name));
            var offset = Offset.Fixed(ReadOnlySeries.Create(Uniform(1, 9), name: name + "1"));
            Assert.Equal(3, Estimable(EveryGroup(s_groups, 3), response, Link.Identity, offset).DesignRank.Rank);
        }

        int[] successes = [.. values.Select(value => (int)value)], trials = [.. successes.Select(count => count + 3)];
        var counts = Response.Binomial(ReadOnlySeries.Create(successes, name: "0"), ReadOnlySeries.Create(trials, name: "00"));
        Assert.Equal(3, Estimable(EveryGroup(s_groups, 3), counts, Link.Logit).DesignRank.Rank);
    }

    [Fact]
    public void ReasonsForNoFitAreReported()
    {
        static object? Fit(DesignMatrix design, Response response, Link link = Link.Identity) =>
            GeneralizedLinearModel.FitEstimable(new RegressionSpec(design, response, link)).Value;

        var design = EveryGroup(s_groups, 3);
        double[] incomplete = [.. s_response];
        incomplete[4] = double.NaN;
        Assert.Equal([new MissingObservation("response", 4)], Assert.IsType<MissingData>(Fit(design, Response.Gaussian(incomplete))).Observations);
        Assert.IsType<MissingData>(Fit(Without(("x", [1, double.NaN, 3])), Response.Gaussian([1, 2, 3])));
        Assert.IsType<RankDeficient>(Fit(Without(("zero", [0, 0, 0])), Response.Gaussian([1, 2, 3])));

        // The first group has no events, so its rate has no finite estimate.
        Assert.IsType<Separated>(Fit(design, Response.Poisson(s_groups), Link.Log));
    }

    [Fact]
    public void TheSolverCanRefuseColumnsThatTheRuleKeeps()
    {
        // .NET ticks that span 0.1 s. What an intercept leaves of them is about 2.25 times the limit of the rule, but
        // the solver for counts compares it with a limit that grows with the number of rows.
        const int Rows = 4000;
        var design = WithIntercept(("ticks", Uniform(1, Rows, x => 6.39e17 + Math.Round(1e6 * x / 128) * 128)));
        Assert.Empty(DesignRank.Create(design).AliasedColumns);
        var counts = Response.Poisson([.. Enumerable.Range(0, Rows).Select(i => i % 5)]);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.FitEstimable(new RegressionSpec(design, counts, Link.Log)).Value);
    }

    [Fact]
    public void TheSolverStillCentersColumnsBesideAnIntercept()
    {
        // The same ticks, twice. Without centering, the solver would refuse them too. The other fit has only one copy,
        // from which the caller has subtracted the origin.
        const int Rows = 4000;
        double[] elapsed = Uniform(1, Rows, x => Math.Round(1e6 * x / 128) * 128), ticks = Map(elapsed, x => 6.39e17 + x);
        var response = Response.Gaussian(Map(elapsed, Uniform(2, Rows), (x, noise) => 3e-6 * x + noise));
        var fit = Estimable(WithIntercept(("ticks", ticks), ("twice", Map(ticks, x => 2 * x))), response);
        var expected = Estimable(WithIntercept(("elapsed", elapsed)), response);

        var actual = fit.Estimate(DesignRankTests.Rows(fit, [0, 1, 2]))[0];
        var slope = expected.Estimate(DesignRankTests.Rows(expected, [0, 1]))[0];
        Assert.Equal(1, actual.Estimate / slope.Estimate, 1e-9);
        Assert.Equal(1, actual.StandardError / slope.StandardError, 1e-9);
    }

    [Fact]
    public void TheCallerCanChangeTheRankTolerance()
    {
        // These columns differ by 1e-10 of their size, so only the larger tolerance calls them the same.
        var spec = new RegressionSpec(NearlyAliased(200, 1e-10), Response.Gaussian(Uniform(9, 200)), Link.Identity);
        var strict = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
        var loose = GeneralizedLinearModel.FitEstimable(spec, 1e-8).GetFitOrThrow();
        Assert.Equal((4, 3), (strict.DesignRank.Rank, loose.DesignRank.Rank));
        Assert.Equal(1e-8, loose.DesignRank.Tolerance);

        foreach (var tolerance in new[] { 0, 1, -1e-13, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("rankTolerance", () => GeneralizedLinearModel.FitEstimable(spec, tolerance));
        }
    }

    [Fact]
    public void InferenceNeedsResidualDegreesOfFreedom()
    {
        var fit = Estimable(EveryGroup([0, 1, 2], 3), Response.Gaussian([1, 2, 4]));
        var difference = Rows(fit, [0, 1, -1, 0]);
        Assert.Throws<InvalidOperationException>(() => fit.Estimate(difference));
        Assert.Throws<InvalidOperationException>(() => fit.WaldTest(difference.EqualTo()));

        // The caller learns first that no amount of data would help.
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(Rows(fit, [0, 1, 0, 0])));
    }

    [Fact]
    public void IncompatibleRequestsAreRefused()
    {
        var design = EveryGroup(s_groups, 3);
        var fit = Estimable(design, Response.Gaussian(s_response));
        var other = Contrast.Linear(EveryGroup(s_groups, 3).Schema, [0, 1, -1, 0]);
        Assert.Throws<ArgumentNullException>("contrast", () => fit.Estimate(null!));
        Assert.Throws<ArgumentNullException>("hypothesis", () => fit.WaldTest(null!));
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(other));
        Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(other.EqualTo()));

        // The third difference follows from the other two. Four restrictions are more than the rank of three.
        Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(Rows(fit, [0, 1, -1, 0], [0, 0, 1, -1], [0, 1, 0, -1]).EqualTo()));
        Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(Rows(fit, [0, 1, -1, 0], [0, 0, 1, -1], [0, 1, 0, -1], [1, 1, 0, 0]).EqualTo()));

        var spec = new RegressionSpec(design, Response.Gaussian(s_response), Link.Identity);
        Assert.Throws<ArgumentNullException>("spec", () => GeneralizedLinearModel.FitEstimable(null!));
        var intercepts = new DesignMatrixBuilder(s_groups.Length).Intercept().Build();
        Assert.Throws<ArgumentException>("spec", () => GeneralizedLinearModel.FitEstimable(spec.WithVarying(GroupIndex.Create(ReadOnlySeries.Create(s_groups, name: "g"), [0, 1, 2]), intercepts)));
    }

    // An intercept and an indicator of every group.
    private static DesignMatrix EveryGroup(int[] groups, int count) =>
        WithIntercept([.. Enumerable.Range(0, count).Select(k => ($"g{k}", Array.ConvertAll(groups, g => g == k ? 1.0 : 0)))]);

    private static EstimableFit Estimable(DesignMatrix design, Response response, Link link = Link.Identity, Offset? offset = null) =>
        GeneralizedLinearModel.FitEstimable(new RegressionSpec(design, response, link, offset)).GetFitOrThrow();

    private static Contrast Rows(EstimableFit fit, params double[][] weights) =>
        Contrast.Stack([.. weights.Select(row => Contrast.Linear(fit.DesignRank.Schema, row))]);
}
