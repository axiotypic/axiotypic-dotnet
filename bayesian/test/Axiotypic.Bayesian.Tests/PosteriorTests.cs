// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed class PosteriorTests
{
    private static readonly NutsOptions s_settings = new(722)
    {
        Chains = 2,
        Draws = 100,
        Warmup = 250,
        MaxDegreeOfParallelism = 2,
    };

    [Fact]
    public void ProjectionUsesTheOriginalJointDrawsAndRestoresTheDeclaredScales()
    {
        var model = new Model();
        var dimension = new Dimension("school", 2);
        var offsets = model.Parameter("z", new Normal(0, 1), dimension);
        var scale = model.HalfNormal("sigma", 2);
        var original = model.Compile();
        var effects = model.Deterministic("effect", scale * offsets, dimension);
        model.Deterministic("total", Functions.Sum(effects));
        model.Deterministic("alias", effects, dimension);
        var compiled = model.Compile();
        var token = TestContext.Current.CancellationToken;
        var raw = NutsSampler.Sample(compiled, s_settings, cancellationToken: token);
        var posterior = raw.ToPosterior(token);
        Assert.Equal(s_settings.Seed, posterior.Seed);
        Assert.Equal(s_settings.Draws, posterior.Draws);
        Assert.Equal(s_settings.Chains, posterior.Chains);
        Assert.Equal(["z", "sigma", "effect", "total", "alias"], posterior.Variables.Select(v => v.Name));
        Assert.Same(dimension, posterior["z"].Dimension);
        Assert.Same(dimension, posterior["effect"].Dimension);
        Assert.True(posterior["total"].IsDeterministic);
        Assert.False(posterior["sigma"].IsDeterministic);
        Assert.Equal(original.WorkspaceLength, compiled.WorkspaceLength);
        var baseline = original.Sample(s_settings, cancellationToken: token);
        Assert.Equal(2, baseline.Variables.Count);
        Assert.Equal(baseline["sigma"].Draws(), posterior["sigma"].Draws());
        var positive = 0;
        var divergences = 0;
        var depthHits = 0;
        for (var c = 0; c < posterior.Chains; c++)
        {
            var positions = raw.Chains[c].Positions;
            Assert.Equal(raw.Chains[c].Diagnostics.ToArray(), posterior.Statistics(c).ToArray());
            var sigma = posterior["sigma"].ChainValues(c);
            Assert.Equal(2, sigma.Rank);
            Assert.Equal(1, sigma.Lengths[1]);
            for (var d = 0; d < posterior.Draws; d++)
            {
                var draw = posterior.GetDraw(c, d);
                Assert.Equal(Math.Exp(positions[d, 2]), sigma[d, 0], 12);
                Assert.Equal(sigma[d, 0], draw["sigma"]);
                Assert.Equal(positions[d, 0] * draw["sigma"], draw["effect", 0], 12);
                Assert.Equal(positions[d, 1] * draw["sigma"], draw["effect", 1], 12);
                Assert.Equal(draw["alias", 0], draw["effect", 0]);
                Assert.Equal(draw["effect", 0] + draw["effect", 1], draw["total"], 12);
                positive += draw["total"] > 0 ? 1 : 0;
                divergences += raw.Chains[c].Diagnostics[d].Termination == NutsTermination.Divergence ? 1 : 0;
                depthHits += raw.Chains[c].Diagnostics[d].Termination == NutsTermination.MaximumDepth ? 1 : 0;
            }
        }

        Assert.Equal(divergences, posterior.Divergences);
        Assert.Equal(depthHits, posterior.MaximumDepthHits);
        Assert.Equal(positive / 200d, posterior.Probability(r => r["effect", 0] + r["effect", 1] > 0));
        Assert.Equal(positive / 200d, posterior["total"].Probability(v => v > 0));
        var subset = posterior.Keep("total", "sigma");
        Assert.Same(posterior["total"], subset.Variables[0]);
        Assert.Equal(posterior.GetDraw(1, 17)["sigma"], subset.GetDraw(1, 17)["sigma"]);
        Assert.Throws<KeyNotFoundException>(() => subset["z"]);
        Assert.Throws<ArgumentException>(() => subset.Keep("sigma", "sigma"));
        Assert.Throws<ArgumentException>(() => posterior.GetDraw(0, 0)["z"]);
    }

    [Fact]
    public void ArrayAndStridedTensorExportsPreserveAxesAndDoNotAlias()
    {
        var model = new Model();
        model.Parameter("v", new Normal(0, 1), new Dimension("pair", 2));
        var posterior = model.Sample(s_settings, cancellationToken: TestContext.Current.CancellationToken);
        var v = posterior["v"];
        var buffer = Enumerable.Repeat(double.NaN, 800).ToArray();
        var all = new TensorSpan<double>(buffer, [2, 100, 2], [2, 8, 1]);
        v.CopyDrawsTo(all);
        var flat = v.Draws(1);
        var byChain = v.ByChain(1);
        var singleBuffer = new double[400];
        var single = new TensorSpan<double>(singleBuffer, [2, 100], [1, 4]);
        v.CopyDrawsTo(1, single);
        for (var c = 0; c < 2; c++)
        {
            var chain = v.ChainValues(c);
            for (var d = 0; d < 100; d++)
            {
                Assert.Equal(chain[d, 0], all[c, d, 0]);
                Assert.Equal(chain[d, 1], all[c, d, 1]);
                Assert.Equal(flat[c * 100 + d], single[c, d]);
                Assert.Equal(byChain[c][d], single[c, d]);
                Assert.True(double.IsNaN(buffer[8 * d + 4]));
            }
        }

        var summary = v.Summary(1);
        Assert.Equal(ChainDiagnostics.SplitRHat(single), summary.RHat, 12);
        Assert.Equal(ChainDiagnostics.EffectiveSampleSize(single), summary.EffectiveSampleSize, 12);
        var ranks = ChainDiagnostics.EvaluateRanks(single);
        Assert.Equal(ranks.RankNormalizedRHat, summary.RankNormalizedRHat);
        Assert.Equal(ranks.BulkEffectiveSampleSize, summary.BulkEffectiveSampleSize);
        Assert.Equal(ranks.TailEffectiveSampleSize, summary.TailEffectiveSampleSize);
        Assert.Equal(flat.Average(), summary.Mean, 12);
        var sd = Math.Sqrt(flat.Sum(x => Math.Pow(x - flat.Average(), 2)) / 199);
        Assert.Equal(sd, summary.StandardDeviation, 12);
        Assert.Equal(sd / Math.Sqrt(summary.EffectiveSampleSize), summary.MonteCarloStandardError, 12);
        Assert.Equal(flat.Min(), v.Quantile(0, 1));
        Assert.Equal(flat.Max(), v.Quantile(1, 1));
        Assert.Equal(2, posterior.Summary().Count);
        var weights = posterior.Weights();
        Assert.Equal(1, weights.Sum(), 12);
        posterior.CopyWeightsTo(single);
        Assert.Equal(1.0 / 200, single[1, 99]);
        byChain[0][0] = flat[0] = all[0, 0, 1] = double.NaN;
        Assert.True(double.IsFinite(v.ChainValues(0)[0, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => v.Draws(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => v.Summary(level: 1));
        Assert.Throws<ArgumentException>(() => v.CopyDrawsTo(new TensorSpan<double>(buffer, [100, 2, 2])));
        Assert.Throws<ArgumentException>(() => v.CopyDrawsTo(0, new TensorSpan<double>(buffer, [2, 100], [0, 1])));
    }

    [Fact]
    public void CoefficientLabelsAndPredictionsRemainPaired()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 4, 4]), Link.Identity);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta, 1);
        model.Deterministic("mu", spec.PredictMean(beta));
        model.Deterministic("change", Contrast.Difference(design, 2, 0).Evaluate(beta));
        var posterior = model.Sample(s_settings with { Chains = 4, Draws = 2000 },
            cancellationToken: TestContext.Current.CancellationToken);
        var slopes = posterior["beta"];
        Assert.Same(design.Schema, slopes.Schema);
        Assert.Equal("beta[x]", slopes.Summary(1).Name);
        Assert.InRange(slopes.Summary().Mean, 2.15, 2.35);
        Assert.InRange(slopes.Summary(1).Mean, 0.9, 1.1);
        Assert.InRange(slopes.Summary(1).RHat, 0.95, 1.05);
        Assert.InRange(slopes.Summary(1).RankNormalizedRHat, 0.95, 1.05);
        Assert.True(slopes.Summary(1).BulkEffectiveSampleSize > 0);
        Assert.True(slopes.Summary(1).TailEffectiveSampleSize > 0);
        Assert.Equal(1, posterior.Probability(draw =>
            Math.Abs(draw["mu", 2] - draw["mu", 0] - draw["change"]) < 1e-12));
    }

    [Fact]
    public void InvalidOutputsCannotAffectTheLogDensityOrProducePartialSummaries()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var other = new Model().Parameter("y");
        Assert.Throws<ArgumentException>(() => model.Deterministic("bad", other));
        Assert.Throws<ArgumentException>(() => model.Deterministic("bad", x, new Dimension("pair", 2)));
        Assert.Throws<ArgumentException>(() => model.Deterministic("x", x));
        model.Deterministic("bad", Functions.Exp(x + 1000));
        var token = TestContext.Current.CancellationToken;
        var sample = NutsSampler.Sample(model.Compile(), s_settings, cancellationToken: token);
        Assert.Throws<ArithmeticException>(() => sample.ToPosterior(token));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => sample.ToPosterior(stop.Token));
    }

    [Fact]
    public void AOneDrawSummaryKeepsTheValueAndReportsUndefinedDiagnostics()
    {
        var model = new Model();
        model.Parameter("a", new Normal(0, 1));
        var posterior = model.Sample(s_settings with { Chains = 1, Draws = 1 },
            cancellationToken: TestContext.Current.CancellationToken);
        var only = Assert.Single(posterior.Summary());
        Assert.Equal(only.Mean, only.Lower);
        Assert.Equal(only.Mean, only.Upper);
        Assert.True(double.IsNaN(only.StandardDeviation));
        Assert.True(double.IsNaN(only.RHat));
        Assert.True(double.IsNaN(only.EffectiveSampleSize));
    }

    [Theory]
    [InlineData(1e8)]
    [InlineData(1e12)]
    [InlineData(1e13)]
    public void ASummaryOfDrawsFarFromZeroKeepsTheDigitsOfTheirMean(double offset)
    {
        // The draws are exact, and each of the 21 steps from zero to 20 occurs equally often.
        const int draws = 10500;
        var variable = new PosteriorVariable(4, draws, "x", 1, null, null, false);
        var weights = new double[4 * draws];
        for (var i = 0; i < weights.Length; i++)
        {
            var step = i * 8 % 21;
            variable.Store(i / draws, i % draws, [offset + (100 + step) / 512.0], ParameterTransform.Identity);
            weights[i] = (step + 1) / (231.0 * 2000);
        }

        var spacing = Math.BitIncrement(offset) - offset;
        Assert.InRange(variable.Summary().Mean - (offset + 110 / 512.0), -spacing, spacing);

        // Weights in proportion to step + 1 move the mean step from 10 to 3080 / 231.
        var weighted = variable.WithEstimation(weights, false).Summary().Mean;
        Assert.InRange(weighted - (offset + (100 + 3080 / 231.0) / 512), -spacing, spacing);
    }

    [Fact]
    public void ASummaryKeepsAFiniteMeanWhenTheDeviationsOverflow()
    {
        var variable = new PosteriorVariable(1, 3, "x", 1, null, null, false);
        double[] draws = [double.MaxValue, -double.MaxValue, -double.MaxValue];
        for (var i = 0; i < draws.Length; i++)
        {
            variable.Store(0, i, [draws[i]], ParameterTransform.Identity);
        }

        const double expected = -double.MaxValue / 3;
        Assert.Equal(1, variable.Summary().Mean / expected, 14);
        var third = 1.0 / 3;
        Assert.Equal(1, variable.WithEstimation([third, third, third], false).Summary().Mean / expected, 14);
    }
}
