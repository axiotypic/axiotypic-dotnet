// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SuppliedLikelihoodTests
{
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0.6)]
    [InlineData(0.0)]
    public void IntegratingOneSharedEffectMatchesTheJointNormalAndEachGroupRefit(double tau)
    {
        var token = TestContext.Current.CancellationToken;
        const int groups = 6;
        double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
        int[] keys = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("group", groups));
        model.Observe("y", new Normal(mu + tau * Functions.Gather(z, keys), 1), y);
        var options = new NutsOptions(3513) { Chains = 2, Warmup = 400, Draws = 1500 };
        var fit = model.Sample(options, cancellationToken: token);
        var terms = new double[fit.Chains * fit.Draws * groups];
        var means = fit["mu"].Draws();
        for (var i = 0; i < means.Length; i++)
        {
            for (var g = 0; g < groups; g++)
            {
                var x = y[2 * g] - means[i];
                var w = y[2 * g + 1] - means[i];
                var integrated = Integrate(x, w, tau);
                Assert.Equal(Joint(x, w, tau * tau), integrated, 3e-12);
                terms[i * groups + g] = integrated;
            }
        }

        var likelihood = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density,
            new ReadOnlyTensorSpan<double>(terms, [fit.Chains, fit.Draws, groups]), y, groups: keys);
        var score = likelihood.Loo(token);
        Assert.Equal(0, score.WarningCount);
        // Group means have variance tau² + 1/2 about mu. Update its N(0,1) prior with the other five means.
        var variance = tau * tau + 0.5;
        var posteriorVariance = 1 / (1 + (groups - 1) / variance);
        for (var g = 0; g < groups; g++)
        {
            var first = y[2 * g];
            var second = y[2 * g + 1];
            var center = posteriorVariance * (y.Sum() - first - second) / (2 * variance);
            var exact = Joint(first - center, second - center, tau * tau + posteriorVariance);
            var point = score.Pointwise[g];
            Assert.True(double.IsFinite(point.ParetoK!.Value));
            Assert.True(Math.Abs(exact - point.Elpd) < 0.08,
                $"Seed {options.Seed}, group {g}, exact {exact}, LOO {point.Elpd}, k {point.ParetoK}");
        }

        // Rotate the joint normal onto the difference and sum axes. Only the sum has extra variance.
        static double Joint(double x, double w, double sharedVariance)
        {
            var v = 1 + 2 * sharedVariance;
            return -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - 0.25 * ((x - w) * (x - w) + (x + w) * (x + w) / v);
        }

        // Midpoint quadrature over +/-10 standard deviations, with the normal density as the weight.
        static double Integrate(double x, double w, double scale)
        {
            Span<double> joint = stackalloc double[160];
            for (var i = 0; i < joint.Length; i++)
            {
                var effect = 20 * (i + 0.5) / joint.Length - 10;
                var a = x - scale * effect;
                var b = w - scale * effect;
                joint[i] = -0.5 * (a * a + b * b + effect * effect);
            }

            return LogSumKernels.LogSumExp(joint) + Math.Log(20.0 / joint.Length) - 1.5 * Math.Log(2 * Math.PI);
        }
    }

    [Fact]
    public void AStridedCopyGivesTheSameScoresAndChecksTheOriginalResponses()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mean = model.Parameter("mu", new Normal(0, 1));
        double[] y = [0.5, 1, -2];
        model.Observe("y", new Normal(mean, 1), y);
        var fit = model.Sample(new NutsOptions(238) { Chains = 2, Warmup = 100, Draws = 125 }, cancellationToken: token);
        var original = model.LogLikelihood(fit, "y", token);
        var data = new double[fit.Draws * 6];
        var strided = new TensorSpan<double>(data, [2, fit.Draws, 3], [3, 6, 1]);
        original.CopyTo(strided);
        var copy = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density, strided, y);
        Array.Clear(data);
        y[0] = 42;

        Assert.Same(fit, copy.Source);
        Assert.Equal("Custom", copy.Distribution);
        CheckIdentical(original.Loo(token), copy.Loo(token));
        CheckIdentical(original.Waic(token), copy.Waic(token));
        CheckIdentical(original.ByGroup([5, 1, 5]).Loo(token), copy.ByGroup([5, 1, 5]).Loo(token));
        var different = PointwiseLogLikelihood.FromValues(fit, "y", copy.Kind, copy.AsTensorSpan(), y);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(copy.Loo(token), different.Loo(token)));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(copy.Waic(token), copy.ByGroup([0, 1, 2]).Waic(token)));

        static void CheckIdentical(PredictiveScore expected, PredictiveScore actual)
        {
            Assert.Equal(expected.Pointwise.ToArray(), actual.Pointwise.ToArray());
            Assert.Equal(expected.Elpd, actual.Elpd);
            Assert.Equal(expected.EffectiveParameters, actual.EffectiveParameters);
            Assert.Equal(expected.StandardError, actual.StandardError);
            Assert.Equal(0, ModelComparison.Compare(expected, actual).ElpdDifference);
        }
    }

    [Fact]
    public void SuppliedGroupsRetainThePartitionAndTrialCounts()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        int[] trials = [2, 3, 4];
        model.Observe("y", new Binomial(p), Response.Binomial([1, 2, 3], trials));
        var fit = model.Sample(new NutsOptions(71) { Chains = 1, Warmup = 50, Draws = 80 }, cancellationToken: token);
        var grouped = model.LogLikelihood(fit, "y", token).ByGroup([1, 1, 0]);
        int[] keys = [93, 93, -7];
        PointwiseLogLikelihood Supply() => PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Probability,
            grouped.AsTensorSpan(), [1, 2, 3], trials, keys);
        var copy = Supply();
        trials[0]++;
        var changedTrials = Supply();
        trials[0]--;
        keys[1] = -7;
        var changedPartition = Supply();

        Assert.Equal([93, -7], copy.Units);
        Assert.Throws<ArgumentException>(() => copy.ByGroup([1, 2]));
        var reference = grouped.Loo(token);
        Assert.Equal(0, ModelComparison.Compare(reference, copy.Loo(token)).ElpdDifference);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(reference, changedTrials.Loo(token)));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(reference, changedPartition.Loo(token)));
    }

    [Fact]
    public void AnExactRefitReplacesOnlyTheNamedGroupAndRestoresTheFullDataPenalty()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("p", new Beta(1, 1));
        var fit = model.Sample(new NutsOptions(29) { Chains = 1, Warmup = 10, Draws = 2 }, cancellationToken: token);
        // One constant score and one unresolved tail. Leaving out the two successes gives a Beta(1,2)
        // posterior after one failure. Its second moment, the probability of two successes, is 1/6.
        var likelihood = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Probability,
            new ReadOnlyTensorSpan<double>([-1, -2, -1, -4], [1, 2, 2]), [0, 1, 1], groups: [8, -4, -4]);
        var original = likelihood.Loo(token);
        var exact = -Math.Log(6);
        var score = original.WithExactRefits(new Dictionary<int, double> { [-4] = exact });
        var point = score.Pointwise[1];
        Assert.Equal(-4, point.Unit);
        Assert.True(point.IsExactRefit);
        Assert.Equal(exact, point.Elpd);
        Assert.Null(point.ParetoK);
        Assert.False(point.HasWarning);
        Assert.Equal(original.Pointwise[0], score.Pointwise[0]);
        Assert.False(score.Pointwise[0].IsExactRefit);
        Assert.Equal(1, score.ExactRefitCount);
        Assert.Equal(0, score.WarningCount);
        Assert.Equal(1, original.WarningCount);
        Assert.Equal(double.PositiveInfinity, original.Pointwise[1].ParetoK);
        Assert.Equal(-1 + exact, score.Elpd);
        Assert.Equal(-2 * score.Elpd, score.InformationCriterion);
        Assert.Equal(Math.Abs(-1 - exact), score.StandardError, 1e-14);
        var logMean = Math.Log((Math.Exp(-2) + Math.Exp(-4)) / 2);
        Assert.Equal(logMean - exact, point.EffectiveParameters, 1e-14);
        Assert.Equal(point.EffectiveParameters, score.EffectiveParameters);
        var comparison = ModelComparison.Compare(original, score);
        Assert.True(comparison.HasExactRefits);
        Assert.True(ModelComparison.Compare(score, original).HasExactRefits);
        Assert.False(ModelComparison.Compare(original, original).HasExactRefits);
        Assert.False(ModelComparison.Compare(score, score).HasWarnings);
        Assert.Equal(exact - original.Pointwise[1].Elpd, comparison.ElpdDifference);
        var both = score.WithExactRefits(new Dictionary<int, double> { [8] = -2, [-4] = -3 });
        Assert.Equal(2, both.ExactRefitCount);
        Assert.Equal(logMean + 3, both.Pointwise[1].EffectiveParameters, 1e-14);

        Assert.Throws<ArgumentException>(() => original.WithExactRefits(new Dictionary<int, double> { [1] = -1 }));
        Assert.Throws<ArgumentException>(() => original.WithExactRefits(new Dictionary<int, double> { [-4] = double.NaN }));
        Assert.Throws<ArgumentException>(() => original.WithExactRefits(new Dictionary<int, double> { [-4] = 1 }));
        Assert.Throws<InvalidOperationException>(() => likelihood.Waic(token).WithExactRefits(new Dictionary<int, double>()));
    }

    [Fact]
    public void InvalidShapesTermsAndMetadataAreRejected()
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Warmup = 10, Draws = 2 },
            cancellationToken: TestContext.Current.CancellationToken);
        double[] terms = [-1, -2];
        ReadOnlyTensorSpan<double> Values() => new(terms, [1, 2, 1]);
        const LikelihoodKind mass = LikelihoodKind.Probability;
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, " ", mass, Values(), [0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PointwiseLogLikelihood.FromValues(fit, "y", (LikelihoodKind)9, Values(), [0]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), []));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [double.NaN]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [2], [1]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [0], [1, 1]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [0], groups: [1, 1]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [0, 1]));
        Assert.Throws<ArgumentException>(() => PointwiseLogLikelihood.FromValues(fit, "y", mass,
            new ReadOnlyTensorSpan<double>(terms, [2, 1, 1]), [0]));
        foreach (var invalid in new[] { 0.1, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            terms[1] = invalid;
            Assert.Throws<ArgumentException>("values", () => PointwiseLogLikelihood.FromValues(fit, "y", mass, Values(), [0]));
        }
    }
}
