// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

public sealed class SubsetSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C13OneStepAndTheRefittedInterceptAreDistinct()
    {
        // The synthetic groups and 50-digit reference in the categorical OneStepTests.
        var design = new DesignMatrixBuilder(8).Intercept()
            .Continuous<double>("x1", [-1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2])
            .Continuous<double>("x2", [1, 0, 1, 1, 0, 0, 1, 0])
            .Continuous<double>("x3", [2, 3, 1, 5, 4, 2, 6, 3]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([3, 7, 5, 12, 13, 11, 19, 18],
            [24, 31, 19, 28, 35, 22, 27, 30]), Link.Logit);
        var options = new CountFitOptions { Tolerance = 1e-12 };
        var full = GeneralizedLinearModel.FitBinomial(spec, options, Token).GetFitOrThrow();
        Term[] forced = [design.Schema.Term("x1"), design.Schema.Term("x2")];
        var exact = SubsetSearch.Exact(spec, forced, options: options, cancellationToken: Token);
        var working = SubsetSearch.WorkingResponse(full, forced, cancellationToken: Token);
        var score = SubsetSearch.Score(spec, forced, options: options, cancellationToken: Token);
        foreach (var search in new[] { exact, working, score })
        {
            Assert.Equal(2, search.Evaluated);
            Assert.Empty(search.Failures);
            Assert.All(search.Ranked, model => Assert.Subset(model.Terms.ToHashSet(), forced.ToHashSet()));
        }

        var refit = exact.Ranked.Single(model => model.ParameterCount == 3);
        var step = working.Ranked.Single(model => model.ParameterCount == 3);
        Near([-0.82040774756714104, 0.72192434407623602, 0.38786089851917757], refit.Coefficients!.AsReadOnlySpan());
        Near([-0.81765840437690021, 0.71935287232212009, 0.38915897324670238], step.Coefficients!.AsReadOnlySpan());
        Near(2.0569159775455037, step.Statistic!.Value);
        Near(0.0569159775455037, step.Value!.Value);
        Near(0.81834228120176852, score.Ranked[0].Value!.Value);
        Near(0, score.Ranked[1].Value!.Value);
        Assert.Null(score.Ranked[0].Coefficients);
    }

    [Fact]
    public void C37RegroupingPreservesTheScoreAndShiftsLikelihoodCriteria()
    {
        // Synthetic C09. Add or subtract two from each fitted count according to cell parity.
        int[] hits = [9, 29, 19, 37];
        int[] totals = [55, 63, 51, 65];
        var grouped = Injury([0, 1, 2, 3], Response.Binomial(hits, totals));
        var profiles = Enumerable.Range(0, 4).SelectMany(i => Enumerable.Repeat(i, totals[i])).ToArray();
        var outcomes = Enumerable.Range(0, 4).SelectMany(i => Enumerable.Range(0, totals[i]).Select(j => j < hits[i] ? 1 : 0));
        var individual = Injury(profiles, Response.Binomial([.. outcomes], 1));
        var fit = GeneralizedLinearModel.FitBinomial(grouped).GetFitOrThrow();
        Near([11.0 / 55, 27.0 / 63, 17.0 / 51, 39.0 / 65], fit.FittedValues);
        var groups = SubsetSearch.Exact(grouped, cancellationToken: Token);
        var trials = SubsetSearch.Exact(individual, cancellationToken: Token);
        var constant = 0.0;
        for (var i = 0; i < hits.Length; i++)
        {
            for (var j = 1; j <= hits[i]; j++)
            {
                constant += Math.Log((totals[i] + 1.0 - j) / j);
            }
        }

        Assert.Equal(4, groups.Ranked.Length);
        Assert.Equal(4, trials.Ranked.Length);
        foreach (var (a, b) in groups.Ranked.Zip(trials.Ranked))
        {
            Assert.Equal(a.Terms.Select(t => t.Name), b.Terms.Select(t => t.Name));
            Near(2 * constant, b.Value!.Value - a.Value!.Value);
            Near(a.Coefficients!.AsReadOnlySpan(), b.Coefficients!.AsReadOnlySpan());
        }

        // For one indicator the efficient score is the squared pooled two-proportion z statistic.
        var p = 94.0 / 234;
        var difference = 38.0 / 118 - 56.0 / 116;
        var expected = difference * difference / (p * (1 - p) * (1.0 / 118 + 1.0 / 116));
        foreach (var spec in new[] { grouped, individual })
        {
            var scores = SubsetSearch.Score(spec, cancellationToken: Token);
            var model = scores.Ranked.Single(m => m.Terms.Length == 2 && m.Terms[1].Name == "a");
            Near(expected, model.Value!.Value);
        }

        static RegressionSpec Injury(int[] profiles, BinomialResponse response)
        {
            var design = new DesignMatrixBuilder(profiles.Length).Intercept()
                .Continuous<int>("a", [.. profiles.Select(i => i / 2)])
                .Continuous<int>("b", [.. profiles.Select(i => i % 2)]).Build();
            return new RegressionSpec(design, response, Link.Logit);
        }
    }

    [Fact]
    public void TheScoreOnlyMeasuresWhatTheAddedPredictorExplains()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<int>("x", [0, 0, 1, 1]).Build();
        var options = new CountFitOptions { Tolerance = 0.5 };
        var same = new RegressionSpec(design, Response.Binomial([10000, 50000, 10000, 50000], 100000), Link.Logit);
        var tied = SubsetSearch.Score(same, options: options, cancellationToken: Token);
        Assert.Equal([1, 2], tied.Ranked.Select(model => model.ParameterCount));
        Assert.All(tied.Ranked, model => Assert.Equal(0d, model.Value));

        // With unequal rates the adjusted score is half the difference in successes. The information
        // for x centered at 1/2 is the total number of trials times p(1-p)/4 at the restricted fit.
        var different = new RegressionSpec(design, Response.Binomial([10000, 40000, 20000, 50000], 100000), Link.Logit);
        var reduced = different.Without(design.Schema.Term("x"));
        var p = GeneralizedLinearModel.FitBinomial(reduced, options, Token).GetFitOrThrow().FittedValues[0];
        var ranked = SubsetSearch.Score(different, options: options, cancellationToken: Token);
        Near(10000.0 * 10000 / (100000 * p * (1 - p)), ranked.Ranked[0].Value!.Value);
    }

    [Theory]
    [InlineData(5e12)]
    [InlineData(-5e12)]
    public void DistantOriginsPreserveWorkingRankAndTheOriginalCoefficientScale(double origin)
    {
        var design = new DesignMatrixBuilder(3).Intercept().Continuous<double>("x", [origin, origin + 1, origin + 2])
            .Continuous<int>("z", [0, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([2, 5, 8], 10), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var search = SubsetSearch.WorkingResponse(fit, useBounds: false, cancellationToken: Token);
        Assert.Empty(search.Failures);
        Assert.Equal(4, search.Ranked.Length);
        var best = search.Ranked[0];
        Assert.Same(design.Schema.Term("x"), best.Terms[1]);
        // The log odds are −log(4), 0 and log(4). The two-column fit is exact and Cₚ = 4 − 3.
        Near(1, best.Value!.Value);
        Near([-(origin + 1) * Math.Log(4), Math.Log(4)], best.Coefficients!.AsReadOnlySpan());
    }

    [Fact]
    public void AShiftOfTheForcedPredictorPreservesTheWorkingRanking()
    {
        // At consecutive integers the odds are powers of three, so x alone fits exactly.
        // The weighted residual sums of squares vanish and Cₚ is 2k − 5 in both models.
        foreach (var origin in new[] { 0, 1.7e12 })
        {
            var design = new DesignMatrixBuilder(5).Intercept()
                .Continuous<double>("x", [origin - 2, origin - 1, origin, origin + 1, origin + 2])
                .Continuous<int>("z", [0, 0, 1, 0, 0]).Build();
            var response = Response.Binomial([100000000, 250000000, 500000000, 750000000, 900000000], 1000000000);
            var fit = GeneralizedLinearModel.FitBinomial(new RegressionSpec(design, response, Link.Logit)).GetFitOrThrow();
            var search = SubsetSearch.WorkingResponse(fit, [design.Schema.Term("x")], cancellationToken: Token);
            Assert.Empty(search.Failures);
            Assert.Equal([2, 3], search.Ranked.Select(model => model.ParameterCount));
            Near(-1, search.Ranked[0].Value!.Value);
            Near(1, search.Ranked[1].Value!.Value);
        }
    }

    [Fact]
    public void AConstantOffsetEntersTheWorkingResponseOnlyOnce()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<int>("x", [0, 0, 1, 1])
            .Continuous<int>("z", [0, 1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([2, 2, 8, 8], 10), Link.Logit,
            Offset.Fixed([0.2, 0.2, 0.2, 0.2]));
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var search = SubsetSearch.WorkingResponse(fit, dispersion: 2, cancellationToken: Token);
        Assert.Equal(SubsetCriterion.Cp, search.Criterion);
        Assert.Equal(2, search.Dispersion);
        Assert.Equal([2, 3, 1, 2], search.Ranked.Select(m => m.ParameterCount));
        var best = search.Ranked[0];
        Assert.Same(design.Schema.Term("x"), best.Terms[1]);
        Near([-Math.Log(4) - 0.2, 2 * Math.Log(4)], best.Coefficients!.AsReadOnlySpan());
        Near(0, best.Value!.Value);
        // Each weight is 10 × 0.2 × 0.8 and the two working log odds are ±log(4) less the offset.
        var intercept = search.Ranked[2];
        Near(-0.2, intercept.Coefficients![0]);
        Near(4 * 1.6 * Math.Pow(Math.Log(4), 2) / 2 - 2, intercept.Value!.Value);
        var exact = SubsetSearch.Exact(spec, cancellationToken: Token);
        Assert.Equal(SubsetCriterion.Aic, exact.Criterion);
        var logLikelihood = 4 * (Math.Log(45) + 2 * Math.Log(0.2) + 8 * Math.Log(0.8));
        Near(4 - 2 * logLikelihood, exact.Ranked[0].Value!.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    public void LeapsAndBoundsReturnsTheSameLeadersAsEnumeration(int keep)
    {
        // Six independent indicators. Before deleting x1 alone, the search has seen eight models
        // without x0 that keep x1. Their small errors rule out every model below that deletion.
        var builder = new DesignMatrixBuilder(64).Intercept();
        var rows = Enumerable.Range(0, 64).ToArray();
        for (var j = 0; j < 6; j++)
        {
            builder.Continuous<int>($"x{j}", [.. rows.Select(i => (i >> j) & 1)]);
        }

        var y = rows.Select(i => 3 + (i & 1) + 20 * ((i >> 1) & 1) + i % 5).ToArray();
        var spec = new RegressionSpec(builder.Build(), Response.Binomial(y, 32), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        Term[] forced = [fit.Schema.Term("x2")];
        var all = SubsetSearch.WorkingResponse(fit, forced, useBounds: false, cancellationToken: Token);
        var bounded = SubsetSearch.WorkingResponse(fit, forced, keep, cancellationToken: Token);
        Assert.Equal(32, all.Evaluated);
        Assert.Empty(all.Failures);
        Assert.Empty(bounded.Failures);
        Assert.Equal(0, all.PrunedBranches);
        Assert.True(bounded.PrunedBranches > 0);
        Assert.True(bounded.Evaluated < all.Evaluated);
        Assert.Equal(keep, bounded.Ranked.Length);
        foreach (var (expected, actual) in all.Ranked.Zip(bounded.Ranked))
        {
            Assert.Equal<Term>(expected.Terms, actual.Terms);
            Near(expected.Value!.Value, actual.Value!.Value);
        }
    }

    [Fact]
    public void ProductsKeepBothMainEffectsAndTheOriginalTermIdentities()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<int>("a", [0, 0, 1, 1])
            .Continuous<int>("b", [0, 1, 0, 1]).Interaction("a", "b").Build();
        var spec = new RegressionSpec(design, Response.Binomial([2, 3, 4, 6], 8), Link.Logit);
        var interaction = design.Schema.Interaction("a", "b");
        var all = SubsetSearch.Exact(spec, cancellationToken: Token);
        Assert.Equal(5, all.Evaluated);
        var forced = SubsetSearch.Exact(spec, [interaction], cancellationToken: Token);
        Assert.Equal(design.Schema.Terms, Assert.Single(forced.Ranked).Terms);
        var main = SubsetSearch.Score(spec, [design.Schema.Term("b")], cancellationToken: Token);
        Assert.Equal(3, main.Evaluated);
        Assert.Empty(main.Failures);
        Assert.All(main.Ranked, model => Assert.Contains(design.Schema.Term("b"), model.Terms));
    }

    [Fact]
    public void FailedCandidatesStayVisibleOutsideTheRankingLimit()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<int>("x", [0, 0, 1, 1])
            .Continuous<int>("copy", [0, 0, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([0, 0, 1, 1], 1), Link.Logit);
        var search = SubsetSearch.Exact(spec, keep: 1, cancellationToken: Token);
        Assert.Equal(4, search.Evaluated);
        Assert.Equal(1, Assert.Single(search.Ranked).ParameterCount);
        Assert.Equal(3, search.Failures.Length);
        Assert.Equal(2, search.Failures.Count(m => m.Status == FitStatus.Separated));
        Assert.Single(search.Failures, m => m.Status == FitStatus.RankDeficient);
        Assert.All(search.Failures, m => Assert.Null(m.Value));

        // A score is available for each separating predictor because the intercept has a finite fit.
        var scores = SubsetSearch.Score(spec, keep: 1, cancellationToken: Token);
        Assert.Equal(FitStatus.RankDeficient, Assert.Single(scores.Failures).Status);
        var winner = Assert.Single(scores.Ranked);
        Assert.Same(design.Schema.Term("x"), winner.Terms[1]);
        Near(4, winner.Value!.Value);
        var impossible = SubsetSearch.Score(spec, [design.Schema.Term("x")], cancellationToken: Token);
        Assert.Empty(impossible.Ranked);
        Assert.Equal(2, impossible.Failures.Length);
        Assert.All(impossible.Failures, m => Assert.Equal(FitStatus.Separated, m.Status));
    }

    [Fact]
    public void ValidateTheReferenceAndHonorCancellation()
    {
        var design = new DesignMatrixBuilder(3).Continuous<int>("x", [1, 2, 3]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 2, 3], 4), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var other = new DesignMatrixBuilder(3).Intercept().Build().Schema.Terms[0];
        Assert.Throws<ArgumentException>("forced", () => SubsetSearch.Score(spec, cancellationToken: Token));
        Assert.Throws<ArgumentException>("forced", () => SubsetSearch.Exact(spec, [other], cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("keep", () => SubsetSearch.Exact(spec, keep: 0, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("dispersion",
            () => SubsetSearch.WorkingResponse(fit, dispersion: double.NaN, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => SubsetSearch.Exact(spec, cancellationToken: new(true)));
        Assert.Throws<OperationCanceledException>(() => SubsetSearch.WorkingResponse(fit, cancellationToken: new(true)));
    }
}
