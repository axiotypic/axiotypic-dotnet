// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PosteriorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly NutsOptions s_settings = new(722)
    {
        Chains = 2,
        Draws = 100,
        Warmup = 250,
        MaxDegreeOfParallelism = 2,
    };

    [Fact]
    public void AnUninitializedDrawRejectsScalarAccess() =>
        Assert.Throws<InvalidOperationException>(() => default(JointDraw)["sigma"]);

    [Fact]
    public void AnUninitializedDrawRejectsElementAccess() =>
        Assert.Throws<InvalidOperationException>(() => default(JointDraw)["z", 0]);

    [Fact]
    public void ProjectionUsesTheOriginalJointDrawsAndRestoresTheDeclaredScales()
    {
        var model = new Model();
        var dimension = new Dimension("school", 2);
        var offsets = model.Parameter("z", new Normal(0, 1), dimension);
        var scale = model.Parameter("sigma", new HalfNormal(2));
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
        var interior = posterior.GetDraw(1, 17);
        Assert.Throws<KeyNotFoundException>(() => interior["missing"]);
        Assert.Throws<KeyNotFoundException>(() => interior["missing", 0]);
        Assert.Equal(interior["sigma"], interior["sigma", 0]);
    }

    [Theory]
    [InlineData("scalar", 1)]
    [InlineData("scalar", -1)]
    [InlineData("pair", 2)]
    [InlineData("pair", -1)]
    [InlineData("pair", int.MinValue)]
    [InlineData("pair", int.MaxValue)]
    public void AnElementOutsideTheVariableNamesTheParameterOfTheIndexer(string name, int position)
    {
        var model = new Model();
        model.Parameter("scalar", new Normal(0, 1));
        model.Parameter("pair", new Normal(0, 1), new Dimension("item", 2));
        var prior = model.SamplePrior(3, 1, Token);

        // The middle draw has neighbors on both sides, so a missing check could read one of their values.
        var draw = prior.GetDraw(0, 1);
        Assert.Throws<ArgumentOutOfRangeException>("element", () => draw[name, position]);
        Assert.Throws<ArgumentOutOfRangeException>("element", () => prior.Probability(row => row[name, position] > 0));

        // The draw and the name are checked before the element.
        Assert.Throws<KeyNotFoundException>(() => draw["missing", position]);
        Assert.Throws<InvalidOperationException>(() => default(JointDraw)[name, position]);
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

        var summary = v.Summary(1, 0.9, Token);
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
        Assert.Equal(2, posterior.Summary(TestContext.Current.CancellationToken).Count);
        var weights = posterior.Weights();
        Assert.Equal(1, weights.Sum(), 12);
        posterior.CopyWeightsTo(single);
        Assert.Equal(1.0 / 200, single[1, 99]);
        byChain[0][0] = flat[0] = all[0, 0, 1] = double.NaN;
        Assert.True(double.IsFinite(v.ChainValues(0)[0, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => v.Draws(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => v.Summary(0, level: 1, Token));
        Assert.Throws<ArgumentException>(() => v.CopyDrawsTo(new TensorSpan<double>(buffer, [100, 2, 2])));
        Assert.Throws<ArgumentException>(() => v.CopyDrawsTo(0, new TensorSpan<double>(buffer, [2, 100], [0, 1])));
    }

    [Fact]
    public void ASummaryOfAllElementsEqualsTheSummaryOfEach()
    {
        var model = new Model();
        var v = model.Parameter("v", new Normal(0, 1), new Dimension("part", 3));
        // Many of these round to zero, so ties take the place of ranks that other elements have without a tie.
        model.Deterministic("ties", Functions.Exp(-1000 * v * v));
        model.Deterministic("constant", 0 * v);
        var posterior = model.Sample(s_settings with { Draws = 75 }, cancellationToken: TestContext.Current.CancellationToken);
        ElementSummary[] each = [.. posterior.Variables.SelectMany(variable =>
            Enumerable.Range(0, variable.Length).Select(i => variable.Summary(i, 0.8)))];
        Assert.Equal(9, each.Length);
        Assert.InRange(posterior["ties"].Draws(2).Count(0.0), 20, 130);
        Assert.Equal(each, posterior.Summary(0.8, TestContext.Current.CancellationToken));
        Assert.Equal(each, posterior.Variables.SelectMany(x => x.Summaries(0.8)));
        Assert.Throws<ArgumentOutOfRangeException>(() => posterior.Summary(1, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(3, 1, 2)]
    [InlineData(1, 20, 1)]
    [InlineData(2, 20, 1)]
    [InlineData(3, 20, 4)]
    public void CopiesFillOnlyTheirCellsInEveryLayout(int chains, int draws, int length)
    {
        var variable = new VariableDraws(chains, draws, "v", length, null, null, derived: false);
        double Value(int c, int d, int e) => 10000 * c + 10 * d + e;
        for (var c = 0; c < chains; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                variable.Store(c, d, [.. Enumerable.Range(0, length).Select(e => Value(c, d, e))], ParameterTransform.Identity);
            }
        }

        foreach (var step in new[] { 1, 3 })
        {
            foreach (var order in new int[][] { [0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
            {
                nint[] shape = [chains, draws, length];
                var cells = Enumerable.Repeat(double.NaN, step * chains * draws * length).ToArray();
                var all = new TensorSpan<double>(cells, shape, Strides(shape, order, step));
                variable.CopyDrawsTo(all);
                for (var i = 0; i < chains * draws * length; i++)
                {
                    var (c, d, e) = (i / length / draws, i / length % draws, i % length);
                    Assert.Equal(Value(c, d, e), all[c, d, e]);
                }

                Assert.Equal(chains * draws * length, cells.Count(double.IsFinite));
            }

            foreach (var order in new int[][] { [0, 1], [1, 0] })
            {
                nint[] shape = [chains, draws];
                var cells = Enumerable.Repeat(double.NaN, step * chains * draws).ToArray();
                var one = new TensorSpan<double>(cells, shape, Strides(shape, order, step));
                variable.CopyDrawsTo(length - 1, one);
                for (var i = 0; i < chains * draws; i++)
                {
                    Assert.Equal(Value(i / draws, i % draws, length - 1), one[i / draws, i % draws]);
                }

                Assert.Equal(chains * draws, cells.Count(double.IsFinite));
            }
        }
    }

    // Nests the axes in this order, from the slowest to the fastest. The step is between neighbors on the fastest one.
    private static nint[] Strides(nint[] shape, int[] order, int step)
    {
        var strides = new nint[shape.Length];
        nint next = step;
        foreach (var axis in order.Reverse())
        {
            strides[axis] = shape[axis] == 1 ? 0 : next;
            next *= shape[axis];
        }

        return strides;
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
        Assert.Equal("beta[x]", slopes.Summary(1, 0.9, Token).Name);
        Assert.InRange(slopes.Summary(0, 0.9, Token).Mean, 2.15, 2.35);
        Assert.InRange(slopes.Summary(1, 0.9, Token).Mean, 0.9, 1.1);
        Assert.InRange(slopes.Summary(1, 0.9, Token).RHat, 0.95, 1.05);
        Assert.InRange(slopes.Summary(1, 0.9, Token).RankNormalizedRHat, 0.95, 1.05);
        Assert.True(slopes.Summary(1, 0.9, Token).BulkEffectiveSampleSize > 0);
        Assert.True(slopes.Summary(1, 0.9, Token).TailEffectiveSampleSize > 0);
        Assert.Equal(1, posterior.Probability(draw =>
            Math.Abs(draw["mu", 2] - draw["mu", 0] - draw["change"]) < 1e-12));
    }

    [Fact]
    public void InvalidOutputsCannotAffectTheLogDensityOrProducePartialSummaries()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var other = new Model().FreeParameter("y");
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
        var only = Assert.Single(posterior.Summary(TestContext.Current.CancellationToken));
        Assert.Equal(only.Mean, only.Lower);
        Assert.Equal(only.Mean, only.Upper);
        Assert.True(double.IsNaN(only.StandardDeviation));
        Assert.True(double.IsNaN(only.RHat));
        Assert.True(double.IsNaN(only.EffectiveSampleSize));
    }
}
