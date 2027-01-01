// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PosteriorUpdateTests
{
    [Fact]
    [Trait("Tier", "Slow")]
    public void SequentialBinomialBatchesAgreeWithConjugacyAndFullRefit()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        RegressionSpec Batch(int y) => new(design, Response.Binomial([y], 10), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var eta = beta.Values;
        // Cancel the normal kernel. Beta(2,2) on p includes the logit Jacobian on eta.
        model.AddLogDensity(0.5 * eta * eta + 2 * (Functions.LogLogistic(eta) + Functions.Log1mLogistic(eta)));
        model.Deterministic("p", Functions.Logistic(eta));
        model.Outcome("future", Batch(3), design, beta, trials: [20]);
        var settings = new NutsOptions(710) { Chains = 4, Draws = 5000, Warmup = 400 };
        var fit = model.Sample(settings, cancellationToken: token);
        UpdatedPosterior Add(ParameterDraws source, int hits)
        {
            var batch = source.BeginUpdate();
            batch.RetainAll();
            batch.Observe("data", Batch(hits), batch.FittedCoefficients("beta"));
            return batch.Update(drawsEach: 10, cancellationToken: token);
        }

        var first = Add(fit, 3);
        var second = Add(first, 7);
        Assert.Same(fit, second.OriginalFit);
        Assert.Equal(fit.Draws, second.Draws);
        Assert.Equal(2u, second.UpdateCount);
        Assert.Same(design.Schema, second["beta"].Schema);
        Assert.InRange(Math.Abs(first["p"].Summary(0, 0.9, token).Mean - 5.0 / 14), 0, 0.01);
        var summary = second["p"].Summary(0, 0.9, token);
        Assert.InRange(Math.Abs(summary.Mean - 0.5), 0, 0.01);
        Assert.InRange(Math.Abs(summary.StandardDeviation - 0.1), 0, 0.005);
        Assert.True(double.IsNaN(summary.RHat));
        Assert.True(double.IsNaN(summary.RankNormalizedRHat));
        Assert.True(double.IsNaN(summary.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(summary.TailEffectiveSampleSize));
        Assert.True(summary.EffectiveSampleSize > 100);
        Assert.True(summary.MonteCarloStandardError > 0);
        Assert.True(second.UpdateDiagnostics.WeightCheck.Passed);
        Assert.InRange(second.Probability(row => row["p"] > 0.5), 0.47, 0.53);
        Assert.Equal(second["p"].Probability(p => p > 0.5), second.Probability(row => row["p"] > 0.5));
        var together = fit.BeginUpdate();
        together.RetainAll();
        var terms = together.FittedCoefficients("beta");
        together.Observe("first", Batch(3), terms);
        together.Observe("second", Batch(7), terms);
        var joint = together.Update(cancellationToken: token);
        var combined = joint.RawLogWeights();
        var sequential = second.RawLogWeights();
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                Assert.Equal(combined[c, d], sequential[c, d]);
            }
        }

        Assert.Equal(joint.Weights(), second.Weights());

        var expected = model.PredictExpectedResponse(second, token);
        var replicated = model.Simulate(second, 33, token);
        Assert.Equal(second.Weights(), expected.Weights());
        Assert.Equal(second.Weights(), replicated.Weights());
        Assert.InRange(Math.Abs(Math.Pow(expected["future"].Summary(0, 0.9, token).StandardDeviation, 2) - 4), 0, 0.25);
        Assert.InRange(Math.Abs(Math.Pow(replicated["future"].Summary(0, 0.9, token).StandardDeviation, 2) - 8.8), 0, 0.55);
        model.Observe("first", Batch(3), beta);
        model.Observe("second", Batch(7), beta);
        var refit = model.Sample(settings, cancellationToken: token);
        Assert.InRange(Math.Abs(summary.Mean - refit["p"].Summary(0, 0.9, token).Mean), 0, 0.01);
        Assert.InRange(Math.Abs(summary.StandardDeviation - refit["p"].Summary(0, 0.9, token).StandardDeviation), 0, 0.005);
    }

    [Theory]
    [InlineData(49)]
    [InlineData(10_000)]
    public void AnEventContainingEveryEquallyWeightedDrawHasProbabilityOne(int count)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        // Even a perfect sum of 49 copies of the rounded 1/49 falls short of one.
        var draws = model.SamplePrior(count, 13, token).Reweight(_ => 0, cancellationToken: token);

        Assert.Equal(1, draws.Probability(_ => true));
        Assert.Equal(1, draws["x"].Probability(_ => true));
    }

    [Fact]
    public void WeightedEventsVisitEachPositiveWeightOnceInDrawOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("pair", 2));
        var fit = model.Sample(new NutsOptions(17) { Chains = 2, Warmup = 20, Draws = 128 }, cancellationToken: token);
        var draws = fit.Reweight(d => d.Draw % 2 == 0 ? 0 : double.NegativeInfinity,
            smooth: false, cancellationToken: token);
        var expected = fit["x"].Draws(1).Where((_, i) => i % 2 == 0).ToArray();
        foreach (var hits in new[] { 0, 1, 7, 8, 9, 100, 128 })
        {
            var visited = new List<double>();
            var probability = draws["x"].Probability(Match, 1);
            Assert.Equal(expected, visited);
            Assert.Equal(hits / 128.0, probability);
            visited.Clear();
            Assert.Equal(probability, draws.Probability(d => Match(d["x", 1])));
            Assert.Equal(expected, visited);

            bool Match(double value)
            {
                visited.Add(value);
                return visited.Count <= hits;
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(68)]
    public void WeightedEventsKeepSmallMatchesAcrossTheFirstMiss(int miss)
    {
        // The eight small matches together add one step at 0.5. With 128 draws,
        // the fourth match switches to masked addition.
        var weights = new double[128];
        var small = Math.ScaleB(1, -56);
        Array.Fill(weights, small, 0, 5);
        Array.Fill(weights, small, 64, 5);
        weights[0] = 0.5;
        weights[miss] = 1 - Math.BitIncrement(0.5);
        var variable = new VariableDraws(2, 64, "x", 1, null, null, false);
        variable.Store(miss / 64, miss % 64, [1], ParameterTransform.Identity);
        var weighted = variable.WithEstimation(weights, RowOrder.Steps);

        Assert.Equal(Math.BitIncrement(0.5), weighted.Probability(value => value == 0));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(128)]
    [InlineData(512)]
    public void EventMassPreservesSmallWeightsAcrossTheSwitch(int draws)
    {
        // Each small match is an eighth of a step at 0.5. Together they contribute one step.
        var mass = new EventMass(draws);
        mass.Add(0.5, true);
        for (var i = 0; i < 8; i++)
        {
            mass.Add(Math.ScaleB(1, -56), true);
        }

        mass.Add(1 - Math.BitIncrement(0.5), false);
        Assert.Equal(Math.BitIncrement(0.5), mass.Probability);
    }

    [Fact]
    public void SummaryAndQuantileKeepTheOriginalDrawWeights()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var draws = model.SamplePrior(32, 19, token).Reweight(d => d.Draw % 3 == 0 ? double.NegativeInfinity : d["x"],
            smooth: false, cancellationToken: token);
        var weights = draws.Weights();
        var variable = draws["x"];
        var first = variable.Summary(0, 0.9, token);
        var lower = variable.Quantile((1 - 0.9) / 2);
        Assert.Equal(first.Lower, lower);
        Assert.Equal(first, variable.Summary(0, 0.9, token));
        Assert.Equal(weights, draws.Weights());
    }

    [Fact]
    public void TensorRatiosPreserveChainOrderAndAllowWeightsToRecoverAfterUnderflow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(4) { Chains = 2, Draws = 4, Warmup = 100 }, cancellationToken: token);
        var oldValues = fit["x"].Draws();
        var buffer = new double[12];
        var ratios = new TensorSpan<double>(buffer, [2, 4], [1, 3]);
        ratios[0, 2] = -1200;
        ratios[1, 0] = double.NegativeInfinity;
        var first = fit.ReweightLogRatios(ratios, cancellationToken: token);
        ratios[0, 2] = 1;
        Assert.Equal(-1200, first.RawLogWeights()[0, 2]);
        Assert.Equal(0, first.Weights()[2]);
        Assert.True(first.UpdateDiagnostics.RefitRecommended);
        var second = first.Keep("x").Reweight(d => d.Chain == 0 && d.Draw == 2 ? 1200 + Math.Log(2) : 0,
            smooth: false, cancellationToken: token);
        Assert.Equal(0.25, second.Weights()[2], 12);
        Assert.Equal(0, second.Weights()[4]);
        Assert.Equal(1, second.Weights().Sum(), 12);
        Assert.Equal(oldValues, second["x"].Draws());
        Assert.All(fit.Weights(), w => Assert.Equal(0.125, w));
        var copy = new TensorSpan<double>(buffer, [2, 4], [1, 3]);
        second.CopyWeightsTo(copy);
        Assert.Equal(second.Weights()[2], copy[0, 2]);
        Assert.Equal(0, copy[1, 0]);
        var retained = oldValues.Where((_, i) => i != 4).Append(oldValues[2]).Order().ToArray();
        var stats = second["x"].Summary(0, 0.9, token);
        Assert.Equal(retained.Average(), stats.Mean, 12);
        Assert.Equal(Math.Sqrt(retained.Average(x => Math.Pow(x - stats.Mean, 2))), stats.StandardDeviation, 12);
        Assert.Equal(retained[0], second["x"].Quantile(0));
        Assert.Equal(retained[^1], second["x"].Quantile(1));
        Assert.Equal(retained[3], second["x"].Quantile(0.45));
        Assert.Equal(0.25, second.Probability(d => d.Chain == 0 && d.Draw == 2), 12);
        Assert.Equal(6.4, second.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, 11);
    }

    [Fact]
    public void ExtraProposalsCannotImproveTheWeightCheckByCopyingSourceDraws()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var batch = model.SamplePrior(100, 2, token).BeginUpdate();
        batch.AddLogLikelihood(1.6 * batch.Retain("x"));
        batch.Parameter("noise", new Normal(0, 1));
        var single = batch.Update(cancellationToken: token);
        var expanded = batch.Update(50, cancellationToken: token);
        var expected = single.UpdateDiagnostics.WeightCheck;
        Assert.True(single.UpdateDiagnostics.RefitRecommended);
        Assert.Equal(0.5, expected.Threshold);
        Assert.Equal(expected, expanded.UpdateDiagnostics.WeightCheck);
        Assert.Equal(100, expanded.UpdateDiagnostics.OriginalDraws);
        var weights = expanded.Weights();
        var original = single.Weights();
        for (var i = 0; i < single.Draws; i++)
        {
            Assert.Equal(original[i], weights.AsSpan(i * 50, 50).ToArray().Sum(), 13);
        }

        var next = expanded.Keep("x").Reweight(_ => 0, cancellationToken: token).BeginUpdate();
        next.Retain("x");
        next.Parameter("more", new Normal(0, 1));
        Assert.Equal(expected, next.Update(2, cancellationToken: token).UpdateDiagnostics.WeightCheck);
    }

    [Fact]
    public void UnequalSiblingCountsPreserveRawMassAcrossChainsAndLargeLogOffsets()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(4) { Chains = 2, Draws = 4, Warmup = 100 }, cancellationToken: token);
        var batch = fit.BeginUpdate();
        batch.RetainAll();
        batch.Parameter("noise", new Normal(0, 1));
        var expanded = batch.Update(2, cancellationToken: token);
        // One surviving proposal per original draw in chain zero and two in chain one.
        var result = expanded.Reweight(d => d.Chain == 0 && d.Draw % 2 == 0 ? double.NegativeInfinity : 1e100,
            smooth: false, cancellationToken: token);
        var check = result.UpdateDiagnostics.WeightCheck;
        Assert.Equal(4, result.UpdateDiagnostics.OriginalDraws);
        Assert.Equal(1.0 / 3, result.Probability(d => d.Chain == 0), 12);
        Assert.Equal(2.0 / 12, check.MaximumWeight, 12);
        Assert.Equal(144.0 / (4 + 4 * 4), check.EffectiveSampleSize, 12);
    }

    [Fact]
    public void ConditionalEffectMatchesItsConjugatePosterior()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        var batch = model.SamplePrior(10_000, 314, token).BeginUpdate();
        var effect = batch.Parameter("e", new Normal(batch.Fitted("c"), 1));
        batch.Observe("y", new Normal(effect, 1), [1.5]);
        var result = batch.Update(8, cancellationToken: token);
        var summary = result["e"].Summary(0, 0.9, token);
        // Marginally e ~ N(0, 2) in variance notation. One observation adds unit precision.
        Assert.InRange(Math.Abs(summary.Mean - 1), 0, 0.025);
        Assert.InRange(Math.Abs(Math.Pow(summary.StandardDeviation, 2) - 2.0 / 3), 0, 0.025);
        Assert.InRange(result.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, 1, 10_000);
    }

    [Fact]
    public void ExclusionsSurviveFurtherEvidenceExpansionAndPrediction()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var parameter = model.Parameter("x", new Normal(0, 1));
        model.Outcome("future", new Normal(parameter, 1), 1);
        var prior = model.SamplePrior(200, 2, token);
        var cut = prior.Reweight(d => d["x"] > 0 ? 0 : double.NegativeInfinity, cancellationToken: token);
        var direct = cut.Reweight(d =>
        {
            Assert.True(d["x"] > 0);
            return Math.Log(d["x"]);
        }, cancellationToken: token);
        var increments = Array.ConvertAll(prior["x"].Draws(), Math.Log);
        var ratios = new ReadOnlyTensorSpan<double>(increments, [1, prior.Draws]);
        var tensor = cut.ReweightLogRatios(ratios, cancellationToken: token);
        Assert.Equal(direct.Weights(), tensor.Weights());

        var batch = cut.BeginUpdate();
        var x = batch.Retain("x");
        batch.Parameter("z", new Normal(0, x));
        batch.Parameter("scale", new HalfNormal(1));
        batch.Deterministic("lx", Functions.Log(x));
        batch.AddLogLikelihood(Functions.Log(x));
        var result = batch.Update(cancellationToken: token);
        Assert.Equal(direct.Weights(), result.Weights());
        var next = result.BeginUpdate();
        next.RetainAll();
        next.Parameter("extra", new Normal(0, next.Fitted("scale")));
        var expanded = next.Update(2, cancellationToken: token);
        var simulation = model.Simulate(expanded, 42, token);
        var weights = expanded.Weights();
        for (var i = 0; i < expanded.Draws; i++)
        {
            var draw = expanded.GetDraw(0, i);
            var excluded = draw["x"] <= 0;
            Assert.Equal(excluded, double.IsNegativeInfinity(expanded.RawLogWeights()[0, i]));
            Assert.Equal(excluded, weights[i] == 0);
            Assert.Equal(excluded, double.IsNaN(draw["z"]));
            Assert.Equal(excluded, double.IsNaN(draw["scale"]));
            Assert.Equal(excluded, double.IsNaN(draw["lx"]));
            Assert.Equal(excluded, double.IsNaN(simulation.GetDraw(0, i)["future"]));
        }

        Assert.True(double.IsFinite(expanded["z"].Summary(0, 0.9, token).Mean));
        Assert.True(double.IsFinite(expanded["lx"].Quantile(0)));
        Assert.Equal(1, expanded.Probability(d => CheckFinite(d["z"])), 12);
        Assert.Equal(1, expanded["z"].Probability(CheckFinite), 12);

        static bool CheckFinite(double value)
        {
            Assert.True(double.IsFinite(value));
            return true;
        }
    }

    [Fact]
    public void ASharedMaximumAcrossTheWholeTailDoesNotRequireARefit()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(20_000, 1, token);
        var cut = prior.Reweight(d => d["x"] > -1 ? 0 : double.NegativeInfinity, cancellationToken: token);
        Assert.True(cut.UpdateDiagnostics.WeightCheck.HasTiedMaximum);
        Assert.True(double.IsNaN(cut.UpdateDiagnostics.WeightCheck.ParetoK));
        Assert.False(cut.UpdateDiagnostics.RefitRecommended);
        Assert.False(cut.UpdateDiagnostics.WeightCheck.Smoothed);
        Assert.InRange(cut.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, 16_000, 17_500);
    }

    [Fact]
    public void ATiedMaximumNeedsAtLeastFiveTailPlacesToAvoidARefit()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        // Six equal maxima cover the five tail draws and the cutoff at 29 draws. At 24 the tail is too short.
        var shortRun = model.SamplePrior(24, 1, token).Reweight(d => d.Draw < 6 ? 0 : -1, cancellationToken: token);
        var longerRun = model.SamplePrior(29, 1, token).Reweight(d => d.Draw < 6 ? 0 : -1, cancellationToken: token);

        Assert.False(shortRun.UpdateDiagnostics.WeightCheck.HasTiedMaximum);
        Assert.True(shortRun.UpdateDiagnostics.RefitRecommended);
        Assert.True(longerRun.UpdateDiagnostics.WeightCheck.HasTiedMaximum);
        Assert.False(longerRun.UpdateDiagnostics.RefitRecommended);
    }

    [Fact]
    public void WeightedQuantilesIncludeTheMassAtAnExactBoundary()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var result = model.SamplePrior(10, 2, token).Reweight(_ => 0, cancellationToken: token);
        var ordered = result["x"].Draws().Order().ToArray();
        for (var i = 1; i <= ordered.Length; i++)
        {
            Assert.Equal(ordered[i - 1], result["x"].Quantile(i / 10.0));
        }
    }

    [Fact]
    public void SmoothingDoesNotFeedBackIntoTheNextUpdate()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(900, 87, token);
        // The draws of the joint prior are independent, so their relative efficiency is one.
        var reference = ParetoSmoothingReference.Find(prior.Draws, 0.82, 1);
        var logLikelihood = reference.Numbers("logLikelihood");
        double Ratio(JointDraw d) => -logLikelihood[d.Draw];
        var weighted = prior.Reweight(Ratio, cancellationToken: token);
        var raw = prior.Reweight(Ratio, smooth: false, cancellationToken: token);
        Assert.True(weighted.UpdateDiagnostics.WeightCheck.Smoothed);
        Assert.Equal(reference.Number("paretoK"), weighted.UpdateDiagnostics.WeightCheck.ParetoK, 5e-11);
        Assert.False(raw.UpdateDiagnostics.WeightCheck.Smoothed);
        Assert.NotEqual(raw.Weights()[0], weighted.Weights()[0]);
        Assert.Null(weighted.OriginalFit);
        var restored = weighted.Reweight(d => -Ratio(d), cancellationToken: token);
        Assert.All(restored.Weights(), w => Assert.Equal(1.0 / 900, w, 15));
        Assert.Equal(double.NegativeInfinity, restored.UpdateDiagnostics.WeightCheck.ParetoK);
        Assert.False(restored.UpdateDiagnostics.RefitRecommended);
        var failed = prior.Reweight(d => d.Draw == 0 ? 0 : double.NegativeInfinity, cancellationToken: token);
        Assert.True(failed.UpdateDiagnostics.RefitRecommended);
        Assert.Equal(1, failed.UpdateDiagnostics.WeightCheck.MaximumWeight);
        var collapsed = failed["x"].Summary(0, 0.9, token);
        Assert.Equal(1, collapsed.EffectiveSampleSize);
        Assert.True(double.IsNaN(collapsed.StandardDeviation));
        Assert.True(double.IsNaN(collapsed.MonteCarloStandardError));
    }

    [Fact]
    public void NewConditionalParametersUseIndependentReproducibleStreamsAndParentWeights()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(1));
        model.Outcome("future", new Normal(0, scale), 1);
        var prior = model.SamplePrior(200, 17, token);
        var first = prior.Reweight(d => -d["scale"], cancellationToken: token);
        var update = first.BeginUpdate();
        var oldScale = update.Retain("scale");
        var dimension = new Dimension("groups", 2);
        var group = update.Parameter("effect", new Normal(0, oldScale), dimension);
        var mean = update.Deterministic("mu", Functions.Sum(group));
        update.Observe("new", new Normal(mean, 1), [0.5]);
        var a = update.Update(3, 454, cancellationToken: token);
        var b = update.Update(3, 454, cancellationToken: token);
        Assert.Equal(200, a.UpdateDiagnostics.InputDraws);
        Assert.Equal(600, a.UpdateDiagnostics.OutputDraws);
        Assert.Equal(454UL, a.UpdateDiagnostics.Seed);
        Assert.Same(dimension, a["effect"].Dimension);
        Assert.Equal(a["effect"].Draws(1), b["effect"].Draws(1));
        Assert.Equal(a.Weights(), b.Weights());
        Assert.NotEqual(a["effect"].Draws(0)[0], a["effect"].Draws(0)[1]);
        for (var d = 0; d < a.Draws; d++)
        {
            var draw = a.GetDraw(0, d);
            Assert.Equal(first.GetDraw(0, d / 3)["scale"], draw["scale"]);
            Assert.Equal(draw["effect", 0] + draw["effect", 1], draw["mu"]);
            var expected = first.RawLogWeights()[0, d / 3] - 0.5 * (Math.Log(2 * Math.PI) + Math.Pow(draw["mu"] - 0.5, 2));
            Assert.Equal(expected, a.RawLogWeights()[0, d], 11);
        }

        var next = a.BeginUpdate();
        var saved = next.Retain("scale");
        next.Parameter("other", new Normal(0, saved), dimension);
        var third = next.Update(seed: 454, cancellationToken: token);
        Assert.NotEqual(a["effect"].Draws(0)[0], third["other"].Draws(0)[0]);
        Assert.Equal(a.Weights(), third.Weights());
        Assert.Equal(a.Weights(), model.Simulate(a, 24, token).Weights());
        Assert.Equal(2u, a.UpdateCount);
    }

    [Fact]
    public void NormalizedTailAndEffectiveSampleSizeMatchArviZ()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(125, 14, token);
        var reference = ParetoSmoothingReference.Find(prior.Draws, 0.82, 1);
        var logLikelihood = reference.Numbers("logLikelihood");
        var weighted = prior.Reweight(d => -logLikelihood[d.Draw], cancellationToken: token);
        var weights = weighted.Weights();
        var check = weighted.UpdateDiagnostics.WeightCheck;
        Assert.True(check.Smoothed);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        Assert.Equal(reference.Number("paretoK"), check.ParetoK, 5e-12);
        Assert.Equal(reference.Number("effectiveSampleSize"), check.EffectiveSampleSize, 5e-11);
        var expected = reference.Numbers("weights");
        Assert.Equal(expected.Length, weights.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], weights[i], 5e-13);
        }
    }

    [Fact]
    public void PoissonAndGaussianBatchesKeepOriginalCoefficientLabelsAndOffsets()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2]).Build();
        model.Coefficients("beta", design.Schema, new Normal(0, 0.5));
        var prior = model.SamplePrior(50, 19, token);
        var batch = prior.BeginUpdate();
        batch.Retain("beta");
        var coefficients = batch.FittedCoefficients("beta");
        var poisson = new RegressionSpec(design, Response.Poisson([0, 2]), Link.Log, Offset.LogExposure([1d, 3]));
        var gaussian = new RegressionSpec(design, Response.Gaussian([0, 1]), Link.Identity, Offset.Fixed([1d, -1]));
        batch.Observe("visits", poisson, coefficients);
        batch.Observe("scores", gaussian, coefficients, 1);
        var result = batch.Update(cancellationToken: token);
        Assert.Equal("beta[x]", result["beta"].Summary(1, 0.9, token).Name);
        var log = result.RawLogWeights();
        for (var i = 0; i < prior.Draws; i++)
        {
            var draw = prior.GetDraw(0, i);
            var a = draw["beta", 0] + draw["beta", 1];
            var b = a + draw["beta", 1];
            var expected = -Math.Exp(a) + 2 * (Math.Log(3) + b) - 3 * Math.Exp(b) - Math.Log(2)
                - Math.Log(2 * Math.PI) - 0.5 * (Math.Pow(a + 1, 2) + Math.Pow(b - 2, 2));
            Assert.Equal(expected, log[0, i], 10);
        }
    }

    [Fact]
    public void FiniteLogLikelihoodsCannotExcludeDrawsByOverflowingWithinOneBatch()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("p", new Uniform(0, 1));
        var prior = model.SamplePrior(32, 45, token);
        var update = prior.BeginUpdate();
        var term = -double.MaxValue * update.Retain("p");
        update.AddLogLikelihood(term);
        update.AddLogLikelihood(term);

        // Only the draws above one half overflow. Silently dropping them would leave a usable posterior.
        Assert.InRange(prior["p"].Probability(p => p > 0.5), 1.0 / prior.Draws, 1 - 1.0 / prior.Draws);
        Assert.Throws<ArithmeticException>(() => update.Update(cancellationToken: token));
    }

    [Fact]
    public void OverflowInALikelihoodIsNotAnImpossibleObservation()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(8, 17, token);
        var update = prior.BeginUpdate();
        update.Retain("x");
        // Each log density is about −1.125 × 10^308. Only the sum over the two rows overflows.
        update.Observe("y", new Normal(0, 1), [1.5e154, 1.5e154]);
        Assert.Throws<ArithmeticException>(() => update.Update(cancellationToken: token));
    }

    [Fact]
    public void ReweightingRejectsInvalidEvidenceAndForeignExpressions()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(30, 45, token);
        Assert.Throws<ArithmeticException>(() => prior.Reweight(_ => double.NaN, cancellationToken: token));
        Assert.Throws<ArithmeticException>(() => prior.Reweight(_ => double.PositiveInfinity, cancellationToken: token));
        Assert.Throws<InvalidOperationException>(() => prior.Reweight(_ => double.NegativeInfinity, cancellationToken: token));
        Assert.Throws<ArgumentException>(() =>
            prior.ReweightLogRatios(new ReadOnlyTensorSpan<double>(new double[30], [30, 1]), cancellationToken: token));
        var update = prior.BeginUpdate();
        Assert.Throws<ArgumentException>(() => update.AddLogLikelihood(x));
        Assert.Throws<ArgumentException>(() => update.Parameter("x", new Normal(0, 1)));
        Assert.Throws<InvalidOperationException>(() => update.Update(cancellationToken: token));
        var value = update.Retain("x");
        update.AddLogLikelihood(-0.5 * value * value);
        var direct = prior.Reweight(d => -0.5 * d["x"] * d["x"], cancellationToken: token);
        Assert.Equal(direct.Weights(), update.Update(cancellationToken: token).Weights());
        Assert.Throws<ArgumentOutOfRangeException>(() => update.Update(0, cancellationToken: token));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => update.Update(cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => prior.Reweight(_ => 0, cancellationToken: canceled));
    }
}
