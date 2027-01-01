// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class NewGroupPredictionTests
{
    private static GroupIndex<string> Schools()
    {
        var categories = CategorySet.Create(new SortedSet<string>(["C", "B", "A"], StringComparer.OrdinalIgnoreCase));
        return GroupIndex.Create(Series.Create(["A", "B", "A"], name: "school", categories: categories));
    }

    [Fact]
    public void CorrelatedFutureRowsUseTheJointPosteriorAndShareInnovationsAcrossOutcomes()
    {
        var token = TestContext.Current.CancellationToken;
        var groups = Schools();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity, Offset.Fixed([1d, 0, -1]))
            .WithVarying(groups, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2));
        var u = model.GroupEffects("school", spec.Varying[0], prior);
        model.Observe("score", spec, beta, varying: [u], standardDeviation: 1);
        var original = model.Compile();
        var fit = original.Sample(new NutsOptions(187) { Chains = 2, Warmup = 120, Draws = 60 }, cancellationToken: token);
        var before = original.Simulate(fit, 751, token);

        string[] keys = ["D", "d", "C", "E", "a", "D"];
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0d, 1, 0, 0, 0, 0], name: "x")];
        var rows = design.Schema.Transform(frame);
        var mapping = u.ForPrediction(rows, keys);
        keys[0] = "A";
        Assert.Equal(3, groups.Count);
        Assert.Equal(5, mapping.Groups.Count);
        Assert.Equal([3, 3, 2, 4, 0, 3], mapping.Groups.Codes.ToArray());
        Assert.Throws<ArgumentException>(() => groups.Map(["D"]));
        model.OutcomeWithNewGroups("first", spec, rows, beta, [mapping],
            Offset.Fixed([1d, 1, 1, 1, 1, 1]), standardDeviation: 1);
        var first = model.Compile();
        var predicted = first.PredictExpectedResponseWithNewGroups(fit, 751, token);
        var firstSimulated = first.Simulate(fit, 751, token);

        ReadOnlyDataFrame next = [ReadOnlySeries.Create([0d, 0, 0], name: "x")];
        var more = design.Schema.Transform(next);
        model.OutcomeWithNewGroups("second", spec, more, beta, [u.ForPrediction<string>(more, ["e", "F", "d"])],
            Offset.Fixed([1d, 1, 1]), standardDeviation: 1);
        var target = model.Compile();
        Assert.Equal(original.CoordinateCount, target.CoordinateCount);
        Assert.Throws<InvalidOperationException>(() => target.PredictExpectedResponse(fit, token));
        var means = target.PredictExpectedResponseWithNewGroups(fit, 751, token);
        var observed = model.Simulate(fit, 751, token);
        Assert.Same(fit, means.Source);
        Assert.Equal(751UL, means.Seed);
        Assert.Equal(before["score"].Draws(0), observed["score"].Draws(0));
        Assert.Equal(original.PredictExpectedResponse(fit, token)["score"].Draws(0), means["score"].Draws(0));
        Assert.Equal(predicted["first"].Draws(0), means["first"].Draws(0));
        Assert.Equal(firstSimulated["first"].Draws(0), observed["first"].Draws(0));
        Assert.Equal(means["first"].Draws(0), means["first"].Draws(5));
        Assert.Equal(means["first"].Draws(0), means["second"].Draws(2));
        Assert.Equal(means["first"].Draws(3), means["second"].Draws(0));
        Assert.NotEqual(means["first"].Draws(0), means["second"].Draws(1));
        Assert.NotEqual(observed["first"].Draws(0), observed["first"].Draws(5));
        Assert.NotEqual(means["first"].Draws(0), model.PredictExpectedResponseWithNewGroups(fit, 752, token)["first"].Draws(0));
        Assert.Equal(means["first"].Draws(0), model.PredictExpectedResponseWithNewGroups(fit, 751, token)["first"].Draws(0));

        for (var chain = 0; chain < fit.Chains; chain++)
        {
            for (var draw = 0; draw < fit.Draws; draw++)
            {
                var index = chain * fit.Draws + draw;
                var rng = new Philox(((UInt128)8 << 96) | 751, (uint)index);
                var noise = new Philox(((UInt128)9 << 96) | 751, (uint)index);
                var source = fit.GetDraw(chain, draw);
                var prediction = means.GetDraw(chain, draw);
                var rho = source["school.correlation", 0];
                var z0 = NormalDistribution.Standard.Sample(rng);
                var z1 = NormalDistribution.Standard.Sample(rng);
                var a = source["school.intercept.scale", 0] * z0;
                var b = source["school.slope.scale", 0] * (rho * z0 + Math.Sqrt(1 - rho * rho) * z1);
                var fixedMean = source["beta", 0] + 1;
                Assert.Equal(fixedMean + a, prediction["first", 0], 11);
                Assert.Equal(fixedMean + a + source["beta", 1] + b, prediction["first", 1], 11);
                Assert.Equal(fixedMean + source["school.intercept.effect", 2], prediction["first", 2], 11);
                Assert.Equal(fixedMean + source["school.intercept.effect", 0], prediction["first", 4], 11);
                for (var j = 0; j < 6; j++)
                {
                    var expected = prediction["first", j] + NormalDistribution.Standard.Sample(noise);
                    Assert.Equal(expected, observed.GetDraw(chain, draw)["first", j], 11);
                }
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CountLinksApplyAfterIndependentCrossedDeviations(bool binomial)
    {
        var token = TestContext.Current.CancellationToken;
        var schools = Schools();
        var sites = GroupIndex.Create(Series.Create([1, 2, 2], name: "site"), [1, 2]);
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var offset = binomial ? Offset.Fixed([1d, 1, 1]) : Offset.LogExposure([2d, 2, 2]);
        var spec = (binomial ? new RegressionSpec(design, Response.Binomial([1, 2, 1], 4), Link.Logit, offset)
            : new RegressionSpec(design, Response.Poisson([2, 2, 1]), Link.Log, offset))
            .WithVarying(schools, design).WithVarying(sites, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 0.5));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(0.3));
        var school = model.GroupEffects("school", spec.Varying[0], prior);
        var site = model.GroupEffects("site", spec.Varying[1], prior);
        var draws = model.SamplePrior(100, 463, token);
        var a = school.ForPrediction<string>(design, ["D", "A", "D"]);
        var b = site.ForPrediction<int>(design, [3, 3, 1]);
        int[] trials = binomial ? [4, 8, 12] : [];
        Assert.Throws<ArgumentException>(() => model.OutcomeWithNewGroups("y", spec, design, beta, [b, a], offset, trials));
        model.OutcomeWithNewGroups("y", spec, design, beta, [a, b], offset, trials);
        var means = model.PredictExpectedResponseWithNewGroups(draws, 78, token);
        var replicated = model.Simulate(draws, 78, token);
        for (var d = 0; d < draws.Draws; d++)
        {
            var rng = InferenceStreams.Create(78, InferenceOperation.NewGroup, 0, d);
            var noise = InferenceStreams.Create(78, InferenceOperation.NewGroupObservation, 0, d);
            var source = draws.GetDraw(0, d);
            var u = NormalDistribution.Standard.Sample(rng) * source["school.intercept.scale", 0];
            var v = NormalDistribution.Standard.Sample(rng) * source["site.intercept.scale", 0];
            for (var i = 0; i < 3; i++)
            {
                var eta = source["beta", 0] + (i == 1 ? source["school.intercept.effect", 0] : u)
                    + (i == 2 ? source["site.intercept.effect", 0] : v) + offset.Values[i];
                var expected = binomial ? trials[i] / (1 + Math.Exp(-eta)) : Math.Exp(eta);
                var mean = means.GetDraw(0, d)["y", i];
                Assert.Equal(expected, mean, 11);
                var count = binomial ? noise.NextBinomial(trials[i], mean / trials[i]) : noise.NextPoisson(mean);
                Assert.Equal(count, replicated.GetDraw(0, d)["y", i]);
            }
        }
    }

    [Theory]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void AppendingAllFittedKeysPreservesObservationStreams(Family family)
    {
        var token = TestContext.Current.CancellationToken;
        var rows = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = (family switch
        {
            Family.Gaussian => new RegressionSpec(rows, Response.Gaussian([1d, 2, 1]), Link.Identity),
            Family.Binomial => new RegressionSpec(rows, Response.Binomial([1, 2, 1], 4), Link.Logit),
            _ => new RegressionSpec(rows, Response.Poisson([1, 2, 1]), Link.Log),
        }).WithVarying(Schools(), rows);
        var model = new Model();
        var beta = model.Coefficients("beta", rows.Schema, new Normal(0, 0.5));
        var school = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(0.3)));
        model.Outcome("score", new Normal(0, 1), 1);
        var source = model.SamplePrior(20, 512, token);
        var before = model.Simulate(source, 751, token);
        int[] trials = family == Family.Binomial ? [4, 4, 4] : [];
        Expr? sd = family == Family.Gaussian ? Expr.FromDouble(1) : null;
        var known = school.ForPrediction<string>(rows, ["A", "B", "C"]);
        model.OutcomeWithNewGroups("known", spec, rows, beta, [known], trials: trials, standardDeviation: sd);
        var means = model.PredictExpectedResponse(source, token);
        var after = model.Simulate(source, 751, token);
        Assert.Equal(before["score"].Draws(0), after["score"].Draws(0));
        for (var i = 0; i < source.Draws; i++)
        {
            var rng = new Philox(((UInt128)9 << 96) | 751, (uint)i);
            var mean = means.GetDraw(0, i)["known", 0];
            var expected = family switch
            {
                Family.Gaussian => mean + NormalDistribution.Standard.Sample(rng),
                Family.Binomial => rng.NextBinomial(4, mean / 4),
                _ => rng.NextPoisson(mean),
            };
            Assert.Equal(expected, after.GetDraw(0, i)["known", 0], 12);
        }

        var mixed = school.ForPrediction<string>(rows, ["A", "B", "D"]);
        model.OutcomeWithNewGroups("mixed", spec, rows, beta, [mixed], trials: trials, standardDeviation: sd);
        var both = model.Simulate(source, 751, token);
        Assert.Equal(before["score"].Draws(0), both["score"].Draws(0));
        Assert.Equal(after["known"].Draws(0), both["known"].Draws(0));
    }

    [Fact]
    public void UpdatedSourcesRetainTheirWeightsAndNewGroupsNeverExpandTheFit()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 1]), Link.Identity).WithVarying(Schools(), design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var prior = model.SamplePrior(40, 314, token);
        var update = prior.BeginUpdate();
        update.RetainAll();
        update.Observe("more", new Normal(update.Fitted("beta"), 1), [2d]);
        var weighted = update.Update(1, 782, cancellationToken: token);
        var keys = u.ForPrediction<string>(design, ["new", "B", "NEW"]);
        model.OutcomeWithNewGroups("future", spec, design, beta, [keys], standardDeviation: 1);
        var means = model.PredictExpectedResponseWithNewGroups(weighted, 321, token);
        var outcomes = model.Simulate(weighted, 321, token);
        Assert.Equal(weighted.Weights(), means.Weights());
        Assert.Equal(weighted.Weights(), outcomes.Weights());
        Assert.Equal(means["future"].Draws(0), means["future"].Draws(2));
        Assert.Equal(3, weighted["school.intercept.effect"].Length);
        Assert.Equal(3, u.Groups.Count);
        Assert.Equal(4, keys.Groups.Count);
    }

    [Fact]
    public void SharedGroupingChecksActualKeysAndFailedDeclarationsLeaveTheStreamAlone()
    {
        var token = TestContext.Current.CancellationToken;
        var groups = Schools();
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("x", [0, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3]), Link.Identity)
            .WithVarying(groups, design).WithVarying(groups, slope);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        var a = model.GroupEffects("first", spec.Varying[0], prior);
        var b = model.GroupEffects("second", spec.Varying[1], prior);
        Assert.Throws<ArgumentException>("keys", () => a.ForPrediction<int>(design, [1, 2, 3]));
        Assert.Throws<ArgumentException>("keys", () => a.ForPrediction<string>(design, ["A", null!, "B"]));
        Assert.Throws<ArgumentException>("keys", () => a.ForPrediction<string>(design, []));
        Assert.Throws<ArgumentException>("keys", () => a.ForPrediction<string>(design, ["A", "B"]));
        Assert.Throws<ArgumentException>("design", () => a.ForPrediction<string>(slope, ["A", "B", "D"]));
        var knownA = a.ForPrediction<string>(design, ["A", "B", "C"]);
        var knownB = b.ForPrediction<string>(slope, ["a", "b", "c"]);
        model.OutcomeWithNewGroups("known", spec, design, beta, [knownA, knownB], standardDeviation: 1);
        var draws = model.SamplePrior(12, 145, token);
        var original = model.PredictExpectedResponse(draws, token);
        var invalid = a.ForPrediction<string>(design, ["D", "D", "A"]);
        var next = b.ForPrediction<string>(slope, ["E", "E", "A"]);
        Assert.Throws<ArgumentException>("varying", () =>
            model.OutcomeWithNewGroups("y", spec, design, beta, [invalid, next], standardDeviation: 1));
        var valid = a.ForPrediction<string>(design, ["e", "E", "A"]);
        model.OutcomeWithNewGroups("y", spec, design, beta, [valid, next], standardDeviation: 1);
        var means = model.PredictExpectedResponseWithNewGroups(draws, 123, token);
        Assert.Equal(original["known"].Draws(0), means["known"].Draws(0));
        var rng = InferenceStreams.Create(123, InferenceOperation.NewGroup, 0, 0);
        var first = draws.GetDraw(0, 0);
        var expected = first["beta", 0] + first["first.intercept.scale", 0] * NormalDistribution.Standard.Sample(rng);
        Assert.Equal(expected, means.GetDraw(0, 0)["y", 0], 12);
        Assert.Throws<OperationCanceledException>(() =>
            model.PredictExpectedResponseWithNewGroups(draws, 123, new CancellationToken(true)));
    }
}
