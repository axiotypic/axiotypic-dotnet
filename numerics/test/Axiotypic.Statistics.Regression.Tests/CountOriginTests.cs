// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Count models whose predictors lie far from zero relative to their spread.</summary>
/// <remarks>
/// Expected values come from Newton's method in mpmath with 60 significant digits. A change of origin
/// leaves slopes and their standard errors unchanged.
/// </remarks>
public sealed class CountOriginTests
{
    private static readonly int[] s_counts = [2, 1, 4, 3, 6, 5, 9, 12];
    private static readonly int[] s_hits = [1, 2, 3, 3, 5, 6, 8, 9];

    [Fact]
    public void CalendarYearsAndTheirSquaresFitTogether()
    {
        var years = Enumerable.Range(2000, 21).Select(year => (double)year).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("year", years)
            .Continuous("square", years.Select(year => year * year).ToArray()).Build();
        int[] events = [12, 15, 11, 14, 18, 13, 17, 16, 21, 15, 19, 18, 23, 20, 19, 24, 26, 22, 25, 27, 24];
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson(events), Link.Log)).GetFitOrThrow();
        double[] expected = [-2211.4376182572059, 2.1664923697868617, -0.0005297573697223787];
        double[] errors = [6305.1670808050982, 6.272150882022597, 0.0015598159618007357];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(1, fit.Coefficients[i] / expected[i], 1e-9);
            Assert.Equal(1, Math.Sqrt(fit.Covariance[i, i]) / errors[i], 1e-9);
        }

        Assert.Equal(4.9833812086028527, fit.Deviance, 1e-9);
        Assert.Equal(25.919544474948018, fit.FittedValues[20], 1e-7);
    }

    [Theory]
    [InlineData(1e5)]
    [InlineData(1e8)]
    [InlineData(1.7e9)]
    public void TranslationPreservesSlopesAndStandardErrors(double origin)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", Shifted(origin)).Build();
        CheckSlope(design, Response.Poisson(s_counts), 0.28547169773737146, 0.076182006171225622);
        CheckSlope(design, Response.Binomial(s_hits, 10), 0.57198065463920674, 0.13431855943322227);
    }

    [Theory]
    [InlineData(1e5)]
    [InlineData(1e8)]
    public void TranslationPreservesSlopesWithoutAnIntercept(double origin)
    {
        var groups = Enumerable.Range(0, s_counts.Length).Select(i => i % 2 == 0 ? "a" : "b").ToArray();
        var design = new DesignMatrixBuilder().Categorical("g", groups, ["a", "b"], Coding.Indicators())
            .Continuous("x", Shifted(origin)).Build();
        CheckSlope(design, Response.Poisson(s_counts), 0.30414676498131033, 0.079854097217167607);
        CheckSlope(design, Response.Binomial(s_hits, 10), 0.57741858127835231, 0.13555521300184624);
    }

    [Fact]
    public void PairsBootstrapRefitsDateSerials()
    {
        int[] events = [3, 5, 2, 4, 6, 3, 5, 7, 4, 5, 6, 4, 8, 5, 7, 6, 9, 5, 8, 7, 6, 9, 8, 10, 7, 9, 8, 11, 9, 10];
        var dates = Resample(45000);
        var days = Resample(0);
        Assert.Equal(0, dates.Failed);
        Assert.Equal(0.033800238404934687, dates.Intervals[1].Estimate, 1e-10);
        Assert.Equal(days.Intervals[1].Lower, dates.Intervals[1].Lower, 1e-9);
        Assert.Equal(days.Intervals[1].Upper, dates.Intervals[1].Upper, 1e-9);
        for (var i = 0; i < dates.Replicates.Count; i++)
        {
            Assert.Equal(days.Replicates[i].Estimates[1], dates.Replicates[i].Estimates[1], 1e-9);
        }

        PairsBootstrap Resample(int first)
        {
            var design = new DesignMatrixBuilder().Intercept()
                .Continuous("date", Enumerable.Range(first, events.Length).ToArray()).Build();
            var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Poisson(events), Link.Log)).GetFitOrThrow();
            return PairsBootstrap.ConfidenceIntervals(fit, 999, 21,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void MissingDataThenRankThenSeparationDetermineTheStatus()
    {
        var x = Shifted(1e5);
        var single = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var aliased = new DesignMatrixBuilder().Intercept().Continuous("x", x)
            .Continuous("next", x.Select(value => value + 1).ToArray()).Build();
        // Every outcome is zero below the origin and one from it onwards.
        double[] split = [0, 0, 0, 1, 1, 1, 1, 1];
        double[] missing = [0, 0, 0, 1, 1, 1, 1, double.NaN];
        Assert.IsType<MissingData>(Fit(aliased, Response.Bernoulli<double>(missing)).Value);
        Assert.IsType<RankDeficient>(Fit(aliased, Response.Bernoulli<double>(split)).Value);
        Assert.IsType<RankDeficient>(Fit(aliased, Response.Poisson(new int[8])).Value);
        Assert.IsType<Separated>(Fit(single, Response.Bernoulli<double>(split)).Value);
        Assert.IsType<Separated>(Fit(single, Response.Poisson(new int[8])).Value);
    }

    [Fact]
    public void AGroupWithoutEventsSeparatesALargeDesign()
    {
        // Rounding in the direction must stay below the separation tolerance as rows are added.
        const int N = 20000;
        var groups = Enumerable.Range(0, N).Select(i => i % 3).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Categorical("g", groups, [0, 1, 2])
            .Continuous("x", Enumerable.Range(0, N).Select(i => 50 + i * 7 % 41 / 2.0).ToArray()).Build();
        var events = groups.Select((group, i) => group == 2 ? 0 : i * 11 % 5).ToArray();
        Assert.IsType<Separated>(Fit(design, Response.Poisson(events)).Value);
        Assert.IsType<Separated>(Fit(design, Response.Binomial(events, 4)).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    [InlineData(1e5)]
    [InlineData(1e8)]
    public void TranslationPreservesSeparation(double origin)
    {
        // A value between 11 and 12 separates the outcomes of group 1. Those of group 0 overlap.
        double[] offsets = [2, 4, 12, 18, 8, 7, 11, 9, 8, 1];
        int[] groups = [0, 1, 1, 0, 0, 0, 1, 0, 0, 1];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", offsets.Select(x => origin + x).ToArray())
            .Categorical("g", groups, [0, 1]).Interaction("x", "g").Build();
        Assert.IsType<Separated>(Fit(design, Response.Bernoulli([0, 0, 1, 1, 0, 1, 0, 0, 0, 0])).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(2000)]
    [InlineData(1e5)]
    public void RoundingInStoredDecimalsDoesNotHideSeparation(double origin)
    {
        // The first four points lie on the line that separates the others, until their tenths are stored rounded.
        int[] x = [4, 1, 8, 7, 5, 8, 4, 3];
        int[] w = [5, 8, 1, 2, 8, 5, 3, 7];
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", x.Select(value => origin + value / 10.0).ToArray())
            .Continuous("w", w.Select(value => origin + value / 10.0).ToArray()).Build();
        Assert.IsType<Separated>(Fit(design, Response.Bernoulli([0, 1, 0, 1, 1, 1, 0, 1])).Value);
    }

    [Theory]
    [InlineData(1e6)]
    [InlineData(1e8)]
    public void ALargeOriginDoesNotHideOrInventSeparation(double origin)
    {
        var separated = 0;
        for (ulong seed = 0; seed < 300; seed++)
        {
            var expected = FitYearByGroup(seed, 0) is Separated;
            Assert.True(expected == FitYearByGroup(seed, origin) is Separated, $"Seed {seed}, separated: {expected}");
            separated += expected ? 1 : 0;
        }

        Assert.InRange(separated, 50, 250);

        static object? FitYearByGroup(ulong seed, double first)
        {
            var random = new Pcg64Dxsm(seed);
            var years = new double[10 + (int)(20 * random.NextDouble())];
            var groups = new int[years.Length];
            var outcomes = new int[years.Length];
            for (var i = 0; i < years.Length; i++)
            {
                years[i] = first + (int)(20 * random.NextDouble());
                groups[i] = i % 2;
                outcomes[i] = random.NextDouble() < 0.35 ? 1 : 0;
            }

            var design = new DesignMatrixBuilder().Intercept().Continuous("x", years)
                .Categorical("g", groups, [0, 1]).Interaction("x", "g").Build();
            return Fit(design, Response.Bernoulli(outcomes)).Value;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e8)]
    public void OneWeakOpposingRowKeepsTheMaximumFinite(double origin)
    {
        var fit = FitWithOpposingRow(origin, -1e-6).GetFitOrThrow();
        Assert.Equal(0.503660761622904294, fit.Coefficients[1], 1e-7);
        Assert.Equal(17.394713987674233, fit.Coefficients[2], 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e6)]
    public void AVeryWeakOpposingRowIsNotSeparation(double origin)
    {
        // Rounding decides whether the steps become small enough to converge, so only the reason is certain.
        Assert.IsNotType<Separated>(FitWithOpposingRow(origin, -1e-8).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    [InlineData(1e8)]
    public void TranslatingAnUnrelatedPredictorDoesNotInventSeparation(double origin)
    {
        var fit = FitWeaklyOpposedSplit(origin, 0).GetFitOrThrow();
        // By symmetry only this slope b is not zero, and 1 / (1 + exp(b)) is close to 2^30 * 2^-34 / 2 = 1/32.
        Assert.Equal(Math.Log(31), fit.Coefficients[1], 1e-8);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(2000)]
    [InlineData(2000.5)]
    [InlineData(1e8)]
    public void TranslatingARelatedPredictorDoesNotInventSeparation(double origin)
    {
        // With so many trials, rounding decides whether the steps become small enough to converge.
        Assert.IsNotType<Separated>(FitWeaklyOpposedSplit(origin, 0.125).Value);
        Assert.IsNotType<Separated>(FitWeaklyOpposedSplit(origin, 0.5).Value);
        Assert.IsNotType<Separated>(FitWeaklyOpposedSplit(origin, 1).Value);
    }

    // The slope of x splits the first two rows. The other two oppose it weakly, but with many trials.
    private static FitResult<RegressionFit> FitWeaklyOpposedSplit(double origin, double shared)
    {
        const int Trials = 1 << 30;
        var weak = Math.ScaleB(1.0, -34);
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", [1 - shared, -1 - shared, shared - weak, shared + weak])
            .Continuous("z", [origin - 1, origin - 1, origin + 1, origin + 1]).Build();
        return Fit(design, Response.Binomial([1, 0, Trials, 0], [1, 1, Trials, Trials]));
    }

    // Every outcome with a positive w is one, and only the last row keeps the coefficient of w finite.
    private static FitResult<RegressionFit> FitWithOpposingRow(double origin, double opposing)
    {
        var x = Enumerable.Range(0, 12).Select(i => origin + i % 6).ToArray();
        double[] w = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, opposing];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("w", w).Build();
        return Fit(design, Response.Bernoulli([0, 1, 0, 1, 0, 1, 1, 1, 1, 1, 1, 1]));
    }

    private static double[] Shifted(double origin) =>
        Enumerable.Range(-3, s_counts.Length).Select(value => origin + value).ToArray();

    private static FitResult<RegressionFit> Fit(DesignMatrix design, Response response) => GeneralizedLinearModel.Fit(
        new RegressionSpec(design, response, response is PoissonResponse ? Link.Log : Link.Logit));

    private static void CheckSlope(DesignMatrix design, Response response, double slope, double error)
    {
        var fit = Fit(design, response).GetFitOrThrow();
        var estimate = fit.Estimate(Contrast.ForTerm(fit.Schema.Term("x")))[0];
        Assert.Equal(slope, estimate.Estimate, 1e-8);
        Assert.Equal(error, estimate.StandardError, 1e-8);
    }
}
