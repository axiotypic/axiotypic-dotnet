// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ModelComparisonTests
{
    private static readonly NutsOptions s_settings = new(7441) { Chains = 2, Warmup = 200, Draws = 120 };

    [Fact]
    public void GaussianLogDensitiesExcludePriorsJacobiansAndOtherFactors()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("mu", new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(1));
        double[] values = [1, 3, 2];
        model.Observe("y", new Normal(x, sd), values);
        model.Observe("other", new Normal(x, 1), [4d]);
        model.Deterministic("twice", x * 2);
        var target = model.Compile();
        values[0] = 999;
        var fit = target.Sample(s_settings, cancellationToken: token).Keep("sd", "mu");
        model.Outcome("future", new Normal(x, sd), 3);
        var ll = model.LogLikelihood(fit, "y", token);
        Assert.Equal("Normal", ll.Distribution);
        Assert.Equal(LikelihoodKind.Density, ll.Kind);
        Assert.Same(fit, ll.Source);
        var terms = ll.AsTensorSpan();
        var other = target.LogLikelihood(fit, "other", token).AsTensorSpan();
        Assert.Equal(1, other.Lengths[2]);
        var buffer = new double[fit.Draws * 10];
        var copy = new TensorSpan<double>(buffer, [2, fit.Draws, 3], [3, 10, 1]);
        ll.CopyTo(copy);
        var group = ll.ByGroup([8, 9, 8]);
        Assert.Equal([8, 9], group.Units);
        var joint = group.AsTensorSpan();
        var gradient = new double[2];
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var draw = fit.GetDraw(c, d);
                var mu = draw["mu"];
                var sigma = draw["sd"];
                var expected = -0.5 * Math.Log(2 * Math.PI) - Math.Log(sigma)
                    - 0.5 * Math.Pow((1 - mu) / sigma, 2);
                Assert.Equal(expected, terms[c, d, 0], 11);
                Assert.Equal(terms[c, d, 2], copy[c, d, 2]);
                Assert.Equal(terms[c, d, 0] + terms[c, d, 2], joint[c, d, 0]);
                Assert.Equal(terms[c, d, 1], joint[c, d, 1]);
                var prior = -Math.Log(2 * Math.PI) - mu * mu / 8 - sigma * sigma / 2 + Math.Log(sigma);
                var logJoint = target.Evaluate([mu, Math.Log(sigma)], gradient);
                Assert.Equal(logJoint, prior + joint[c, d, 0] + joint[c, d, 1] + other[c, d, 0], 10);
            }
        }

        Assert.Throws<ArgumentException>(() => ll.CopyTo(new TensorSpan<double>(buffer, [fit.Draws, 2, 3])));
        Assert.Throws<ArgumentException>(() => ll.CopyTo(new TensorSpan<double>(buffer, [2, fit.Draws, 3], [0, 3, 1])));
        Assert.Throws<ArgumentException>(() => model.LogLikelihood(fit, "future", token));
        Assert.Throws<ArgumentException>(() => model.LogLikelihood(fit.Keep("mu"), "y", token));
        Assert.Throws<ArgumentException>(() => ll.ByGroup([1, 2]));
        var lowest = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density,
            Enumerable.Repeat(-1e308, 2 * fit.Chains * fit.Draws).ToArray(), 2, null);
        Assert.Throws<OverflowException>(() => lowest.ByGroup([4, 4]));
        Assert.Equal([4, 5], lowest.ByGroup([4, 5]).Units);
        Assert.Throws<ArgumentException>(() => group.ByGroup([1, 2]));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => ll.Loo(canceled));
        Assert.Throws<OperationCanceledException>(() => target.LogLikelihood(fit, "other", canceled));
        model.AddLogDensity(x * 0.1);
        Assert.Throws<ArgumentException>(() => model.LogLikelihood(fit, "y", token));
        Assert.Equal(3, target.LogLikelihood(fit, "y", token).Units.Count);
    }

    [Fact]
    public void GroupingSingletonsOnlyChangesTheKeys()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Draws = 2, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density,
            [1, 2, 3, 4, 5, 6], 3, null);
        var grouped = rows.ByGroup([7, -1, 3]);
        Assert.Equal([7, -1, 3], grouped.Units);
        Assert.Same(rows.Values, grouped.Values);
        Assert.Throws<ArgumentException>(() => grouped.ByGroup([1, 1, 1]));
    }

    [Fact]
    public void PairsAndSingletonsKeepTheirKeysAndDrawOrder()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Draws = 2, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density,
            [1, 2, 3, 4, -1, 10, 20, 30, 40, 50], 5, null);

        var grouped = rows.ByGroup([-1, 9, 9, 4, -1]);
        Assert.Equal([-1, 9, 4], grouped.Units);
        Assert.Equal([0, 5, 4, 60, 50, 40], grouped.Values);
    }

    [Fact]
    public void GroupingRetainsSmallLogDensitiesWhenOtherTermsCancel()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Draws = 2, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        var small = Math.ScaleB(1, -48);
        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density,
            [512, 4, small, -512, -512, -1, -small, 512], 4, null);

        var joint = rows.ByGroup([7, 3, 7, 7]).AsTensorSpan();
        Assert.Equal(small, joint[0, 0, 0]);
        Assert.Equal(-small, joint[0, 1, 0]);
        Assert.Equal(4, joint[0, 0, 1]);
        Assert.Equal(-1, joint[0, 1, 1]);
    }

    [Fact]
    public void AFiniteGroupCanHaveAnOverflowingIntermediateInTwoSum()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Draws = 5, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        // Adding -1.5 units in the last place to MaxValue rounds up. Subtracting that addend then overflows.
        var first = -Math.ScaleB(3, 970);
        var values = Enumerable.Repeat(new[] { first, double.MaxValue, -double.MaxValue }, fit.Draws)
            .SelectMany(row => row).ToArray();
        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density, values, 3, null);
        Assert.All(rows.ByGroup([0, 0, 0]).Values, value => Assert.Equal(first, value));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1025)]
    public void GroupingKeepsObservationOrderWhenReversingItWouldOverflow(int observations)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Draws = 5, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        var labels = new int[observations];
        labels[1] = 7;
        var values = new double[observations * fit.Draws];
        for (var d = 0; d < fit.Draws; d++)
        {
            var offset = d * observations;
            values[offset] = -double.MaxValue;
            values[offset + 1] = d;
            values[offset + 2] = values[offset + 3] = double.MaxValue;
        }

        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density, values, observations, null);
        var grouped = rows.ByGroup(labels).AsTensorSpan();
        for (var d = 0; d < fit.Draws; d++)
        {
            Assert.Equal(double.MaxValue, grouped[0, d, 0]);
            Assert.Equal(d, grouped[0, d, 1]);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(256)]
    [InlineData(257)]
    public void GroupingPreservesSmallTermsAcrossDrawsAndChains(int groups)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 3, Draws = 5, Warmup = 10 },
            cancellationToken: TestContext.Current.CancellationToken);
        var keys = Enumerable.Range(0, groups).ToArray();
        var labels = keys.SelectMany(i => new[] { i, i }).Concat(keys).ToArray();
        var values = new double[labels.Length * fit.Chains * fit.Draws];
        for (var d = 0; d < fit.Chains * fit.Draws; d++)
        {
            var offset = d * labels.Length;
            for (var i = 0; i < groups; i++)
            {
                values[offset + 2 * i] = 1e30;
                values[offset + 2 * i + 1] = d * groups + i + 1;
                values[offset + 2 * groups + i] = -1e30;
            }
        }

        var rows = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density, values, labels.Length, null);
        var grouped = rows.ByGroup(labels);
        Assert.Equal(Enumerable.Range(1, groups * fit.Chains * fit.Draws).Select(i => (double)i), grouped.Values);
    }

    [Fact]
    public void PoissonUsesLogMeansAtUnderflowAndRetainsLogFactorials()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([1, 4]), Link.Log, Offset.Fixed([-1000d, Math.Log(2)]));
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("visits", spec, beta);
        var fit = model.Sample(s_settings, cancellationToken: token);
        var ll = model.LogLikelihood(fit, "visits", token);
        var terms = ll.AsTensorSpan();
        for (var d = 0; d < fit.Draws; d++)
        {
            var x = fit.GetDraw(0, d)["beta"];
            Assert.Equal(x - 1000, terms[0, d, 0]);
            var logRate = x + Math.Log(2);
            // The response sums log(2), log(3) and log(4). Computing log(24) rounds only once.
            var expected = 4 * logRate - Math.Exp(logRate) - Math.Log(24);
            Assert.Equal(expected, terms[0, d, 1], 8 * (Math.BitIncrement(expected) - expected));
        }

        Assert.True(double.IsFinite(ll.Loo(token).Elpd));
        Assert.True(double.IsFinite(ll.Waic(token).Elpd));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void LeavingOutOneBinomialCountAgreesWithEachConjugateRefit()
    {
        var token = TestContext.Current.CancellationToken;
        int[] successes = [3, 4, 5, 6, 7, 5];
        var design = new DesignMatrixBuilder(successes.Length).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial(successes, 10), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("logit", design.Schema, new Normal(0, 1));
        var x = beta.Values;
        // Cancel the Gaussian kernel and put a Beta(2,2) prior on the probability with its Jacobian.
        model.AddLogDensity(0.5 * x * x + 2 * (Functions.LogLogistic(x) + Functions.Log1mLogistic(x)));
        model.Observe("hits", spec, beta);
        var settings = new NutsOptions(347) { Chains = 4, Draws = 4000, Warmup = 400 };
        var fit = model.Sample(settings, cancellationToken: token);
        var ll = model.LogLikelihood(fit, "hits", token);
        var terms = ll.AsTensorSpan();
        Assert.Equal(6, terms.Lengths[2]);
        var loo = ll.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        var exact = 0.0;
        for (var i = 0; i < successes.Length; i++)
        {
            var y = successes[i];
            // Each deletion leaves Beta(32-y,32-(10-y)). Integrate p^y (1-p)^(10-y) analytically.
            var logChoose = Rising(11 - y, y) - Rising(1, y);
            var expected = logChoose + Rising(32 - y, y) + Rising(22 + y, 10 - y) - Rising(54, 10);
            exact += expected;
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - expected), 0, 0.02);
            Assert.True(double.IsFinite(loo.Pointwise[i].ParetoK!.Value));
            var p = 1 / (1 + Math.Exp(-fit.GetDraw(0, 1)["logit"]));
            Assert.Equal(logChoose + y * Math.Log(p) + (10 - y) * Math.Log(1 - p), terms[0, 1, i], 11);
        }

        Assert.InRange(Math.Abs(loo.Elpd - exact), 0, 0.08);
        Assert.Equal(-2 * loo.Elpd, loo.InformationCriterion);
        Assert.True(loo.StandardError > 0);
        Assert.True(loo.EffectiveParameters > 0);
        var paired = ll.ByGroup([0, 1, 2, 2, 1, 0]).Loo(token);
        Assert.Equal(3, paired.Pointwise.Count);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(loo, paired));
        static double Rising(int first, int count) => Enumerable.Range(first, count).Sum(i => Math.Log(i));
    }

    [Fact]
    public void LooUsesTheLikelihoodEfficiencyAcrossChainsForEachUnit()
    {
        var token = TestContext.Current.CancellationToken;
        var settings = s_settings with { Draws = 500 };
        var likelihood = Gaussian([1d, -1, 2, 0], 0.6, token, settings);
        var score = likelihood.Loo(token);
        var tensor = likelihood.AsTensorSpan();
        var size = settings.Chains * settings.Draws;
        var sensitiveToEfficiency = false;
        for (var i = 0; i < likelihood.Units.Count; i++)
        {
            var chains = new double[settings.Chains][];
            var column = new double[size];
            for (var c = 0; c < chains.Length; c++)
            {
                chains[c] = new double[settings.Draws];
                for (var d = 0; d < settings.Draws; d++)
                {
                    column[c * settings.Draws + d] = tensor[c, d, i];
                    chains[c][d] = Math.Exp(tensor[c, d, i]);
                }
            }

            var efficiency = ChainDiagnostics.EffectiveSampleSize(chains) / size;
            var (elpd, k) = ParetoLeaveOneOut.Estimate(column, efficiency);
            Assert.Equal(k, score.Pointwise[i].ParetoK!.Value, 11);
            Assert.Equal(elpd, score.Pointwise[i].Elpd, 11);
            var independent = ParetoLeaveOneOut.Estimate(column, 1);
            sensitiveToEfficiency |= Math.Abs(k - independent.ParetoK) > 1e-6;
        }

        Assert.True(sensitiveToEfficiency);
    }

    [Fact]
    public void ShortRunsFlagFiniteTailShapesBelowTheLargeSampleThreshold()
    {
        var token = TestContext.Current.CancellationToken;
        const int draws = 40;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(s_settings with { Chains = 1, Draws = draws }, cancellationToken: token);
        // Fix the two sets of likelihoods so that the tails fall on opposite sides of the warning threshold.
        var values = new double[2 * draws];
        for (var i = 0; i < draws; i++)
        {
            var logRatio = Math.Log((i + 0.5) / draws);
            values[2 * i] = 0.5 * logRatio;
            values[2 * i + 1] = -0.25 * logRatio;
        }

        var score = new PointwiseLogLikelihood(fit, "y", "Normal", LikelihoodKind.Density, values, 2, null).Loo(token);
        var threshold = 1 - 1 / Math.Log10(draws);
        Assert.Contains(score.Pointwise, p => p.HasWarning && p.ParetoK < 0.7);
        Assert.Contains(score.Pointwise, p => !p.HasWarning && double.IsFinite(p.ParetoK!.Value));
        Assert.All(score.Pointwise, p => Assert.Equal(p.ParetoK >= threshold, p.HasWarning));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(25)]
    public void ScoresKeepLogProbabilitiesWhenEveryProbabilityRoundsToOne(int draws)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(s_settings with { Chains = 1, Draws = draws }, cancellationToken: token);
        var values = Enumerable.Range(0, draws).Select(i => -2e-20 * i).ToArray();
        var likelihood = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Probability,
            new ReadOnlyTensorSpan<double>(values, [1, draws, 1]), [1]);

        // Both scores agree with the mean log probability to first order. Even the largest squared
        // term is below 3e-37, far smaller than the rounding allowance.
        var expected = -(draws - 1) * 1e-20;
        var loo = likelihood.Loo(token);
        Assert.Equal(expected, likelihood.Waic(token).Elpd, 1e-33);
        Assert.Equal(expected, loo.Elpd, 1e-33);
        Assert.Equal(draws == 25, double.IsFinite(loo.Pointwise[0].ParetoK!.Value));
    }

    [Fact]
    public void OppositeLogDensitiesKeepTheQuadraticContributionToBothScores()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(s_settings with { Chains = 1, Draws = 2 }, cancellationToken: token);
        var likelihood = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density,
            new ReadOnlyTensorSpan<double>(new[] { -1e-20, 1e-20 }, [1, 2, 1]), [1]);

        // The log mean is log(cosh(x)) ≈ x²/2. Unsmoothed LOO negates it and WAIC subtracts 2x².
        Assert.Equal(-5e-41, likelihood.Loo(token).Elpd, 1e-54);
        Assert.Equal(-1.5e-40, likelihood.Waic(token).Elpd, 1e-54);
    }

    [Fact]
    public void WaicAndPairedErrorsMatchDirectCalculations()
    {
        var token = TestContext.Current.CancellationToken;
        var first = Gaussian([1d, -1, 2, 0], 0.6, token);
        var second = Gaussian([1d, -1, 2, 0], 2, token);
        var a = first.Waic(token);
        var b = second.Waic(token);
        var comparison = ModelComparison.Compare(a, b);
        var difference = new double[4];
        for (var i = 0; i < difference.Length; i++)
        {
            var column = new List<double>();
            for (var c = 0; c < first.Source.Chains; c++)
            {
                for (var d = 0; d < first.Source.Draws; d++)
                {
                    column.Add(first.AsTensorSpan()[c, d, i]);
                }
            }

            var center = column.Average();
            var penalty = column.Sum(x => (x - center) * (x - center)) / (column.Count - 1);
            var expected = Math.Log(column.Average(Math.Exp)) - penalty;
            Assert.Equal(expected, a.Pointwise[i].Elpd, 12);
            Assert.Equal(penalty, a.Pointwise[i].EffectiveParameters, 12);
            Assert.Equal(penalty > 0.4, a.Pointwise[i].HasWarning);
            Assert.Null(a.Pointwise[i].ParetoK);
            difference[i] = b.Pointwise[i].Elpd - expected;
        }

        Assert.Equal(difference.Sum(), comparison.ElpdDifference, 11);
        var se = Math.Sqrt(4 * difference.Sum(x => Math.Pow(x - difference.Average(), 2)) / 3);
        Assert.Equal(se, comparison.StandardError, 11);
        Assert.Equal(0, ModelComparison.Compare(a, a).StandardError);
        Assert.Equal(-comparison.ElpdDifference, ModelComparison.Compare(b, a).ElpdDifference);
        Assert.Equal(4, ModelComparison.Compare(first.Loo(token), second.Loo(token)).PointwiseDifferences.Count);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(a, second.Loo(token)));
        var reordered = Gaussian([-1d, 1, 2, 0], 1, token);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(a, reordered.Waic(token)));
        var left = first.ByGroup([0, 0, 1, 1]).Waic(token);
        var right = second.ByGroup([0, 1, 0, 1]).Waic(token);
        var mismatch = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(left, right));
        Assert.Contains("grouping", mismatch.Message, StringComparison.Ordinal);
        var renamed = second.ByGroup([5, 5, 7, 7]).Waic(token);
        Assert.Equal([5, 7], renamed.Pointwise.Select(p => p.Unit));
        var original = second.ByGroup([0, 0, 1, 1]).Waic(token);
        Assert.Equal(ModelComparison.Compare(left, original).PointwiseDifferences.ToArray(),
            ModelComparison.Compare(left, renamed).PointwiseDifferences.ToArray());
        Assert.True(double.IsNaN(first.ByGroup([2, 2, 2, 2]).Waic(token).StandardError));
    }

    [Fact]
    public void ShortRunsWarnAndComparisonsCheckTheBinomialDenominators()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        PointwiseLogLikelihood Sample(int trials, int draws)
        {
            var spec = new RegressionSpec(design, Response.Binomial([2, 3], trials), Link.Logit);
            var model = new Model();
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
            model.Observe("hits", spec, beta);
            var fit = model.Sample(s_settings with { Chains = 1, Draws = draws }, cancellationToken: token);
            return model.LogLikelihood(fit, "hits", token);
        }

        var reference = Sample(10, 12).Loo(token);
        Assert.Equal(2, reference.WarningCount);
        Assert.All(reference.Pointwise, score => Assert.Equal(double.PositiveInfinity, score.ParetoK));
        Assert.True(ModelComparison.Compare(reference, reference).HasWarnings);
        var other = Sample(12, 12).Loo(token);
        var error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, other));
        Assert.Contains("trial counts", error.Message, StringComparison.Ordinal);
        var single = Sample(10, 1);
        Assert.Throws<InvalidOperationException>(() => single.Loo(token));
        Assert.Throws<InvalidOperationException>(() => single.Waic(token));
    }

    private static PointwiseLogLikelihood Gaussian(double[] y, double priorScale, CancellationToken token,
        NutsOptions? settings = null)
    {
        var model = new Model();
        var mu = model.Parameter("mean", new Normal(0, priorScale));
        model.Observe("value", new Normal(mu, 1), y);
        return model.LogLikelihood(model.Sample(settings ?? s_settings, cancellationToken: token), "value", token);
    }
}
