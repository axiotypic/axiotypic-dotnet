// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class ResampleMoveTests
{
    [Fact]
    public void ResampledCopiesShareOneMassAcrossBatchesExpansionsAndMoves()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        var prior = model.SamplePrior(4000, 42, token);
        var batch = prior.BeginUpdate();
        batch.Observe("initial", new Normal(batch.Retain("c"), 0.2), [3.5]);
        var initial = batch.Update(cancellationToken: token);
        Assert.True(initial.UpdateDiagnostics.RefitRecommended);
        var selected = initial.Resample(18, token).Keep("c");
        var next = selected.BeginUpdate();
        next.Observe("more", new Normal(next.Retain("c"), 0.2), [3.5]);
        var second = next.Update(cancellationToken: token);
        var values = second["c"].Draws();
        var weights = second.Weights();
        var masses = Enumerable.Range(0, values.Length).GroupBy(i => values[i])
            .Select(g => g.Sum(i => weights[i])).ToArray();
        Assert.Equal(selected.ResamplingDiagnostics.DistinctAncestors, masses.Length);
        Assert.Equal(1 / masses.Sum(x => x * x), second.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, 9);
        Assert.Equal(masses.Max(), second.UpdateDiagnostics.WeightCheck.MaximumWeight, 10);
        Assert.True(second.UpdateDiagnostics.RefitRecommended);
        var again = second.Resample(73, token);
        Assert.Equal(again["c"].Draws().Distinct().Count(), again.ResamplingDiagnostics.DistinctAncestors);

        var group = again.BeginUpdate();
        group.Retain("c");
        group.Parameter("noise", new Normal(0, 1));
        var expanded = group.Update(4, cancellationToken: token);
        Assert.True(expanded.UpdateDiagnostics.RefitRecommended);
        Assert.True(expanded.UpdateDiagnostics.WeightCheck.EffectiveSampleSize <= again.ResamplingDiagnostics.DistinctAncestors);
        var moved = group.ResampleAndMove(expanded, 1, 0.3, cancellationToken: token);
        Assert.Equal(moved["c"].Draws().Distinct().Count(), moved.MoveDiagnostics!.DistinctParents);
    }

    [Fact]
    public void OneSurvivorStillWarnsAfterRepeatedSelectionAndReweighting()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(200, 85, token);
        var cut = prior.Reweight(d => d.Draw == 5 ? 0 : double.NegativeInfinity, cancellationToken: token);
        var next = cut.Resample(33, token).Reweight(_ => 0, cancellationToken: token);
        Assert.True(next.UpdateDiagnostics.RefitRecommended);
        Assert.Equal(1, next.UpdateDiagnostics.WeightCheck.EffectiveSampleSize);
        Assert.True(next.UpdateDiagnostics.EarlierWeightFailure);
        Assert.Equal(1, next.UpdateDiagnostics.WeightCheck.MaximumWeight);
        Assert.Equal(1, next.Resample(17, token).ResamplingDiagnostics.DistinctAncestors);
    }

    [Fact]
    public void MovesSkipUnrepresentableConditionalStartsWithoutChangingTheWeightedDraws()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("rate", new HalfNormal(1));
        var batch = model.SamplePrior(500, 49, token).BeginUpdate();
        var rate = batch.Retain("rate");
        var midpoint = batch.Parameter("midpoint", new Normal(700, 200));
        // A finite likelihood can hide overflow in an intermediate of a hand-written logistic curve.
        var curve = 1 / (1 + Functions.Exp(rate * (midpoint - 1)));
        batch.Observe("y", new Normal(curve, 0.1), [0.02]);
        var updated = batch.Update(cancellationToken: token);
        var before = updated.Weights();
        var moved = batch.ResampleAndMove(updated, 1, 0.1, maxDepth: 2, cancellationToken: token);
        Assert.Equal(before, updated.Weights());
        var invalid = Enumerable.Range(0, updated.Draws).Where(index =>
        {
            var row = updated.GetDraw(0, index);
            return !double.IsFinite(Math.Exp(row["rate"] * (row["midpoint"] - 1)));
        }).ToArray();
        var diagnostics = Assert.IsType<MoveDiagnostics>(moved.MoveDiagnostics);
        Assert.NotEmpty(invalid);
        Assert.Equal(invalid.Length, diagnostics.RejectedStarts);
        var logs = Enumerable.Range(0, updated.Draws).Select(i => updated.RawLogWeights()[0, i]).ToArray();
        Assert.Equal(invalid.Sum(i => Math.Exp(logs[i])) / logs.Sum(Math.Exp), diagnostics.RejectedMass, 11);
        foreach (var index in moved.Ancestors)
        {
            var row = updated.GetDraw(0, index);
            Assert.True(double.IsFinite(Math.Exp(row["rate"] * (row["midpoint"] - 1))));
        }
    }

    [Fact]
    public void NoValidConditionalStartReportsTheFirstRejectedRow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var batch = model.SamplePrior(50, 51, token).BeginUpdate();
        var x = batch.Parameter("e", new Normal(800, 1));
        batch.AddLogLikelihood(1 / (1 + Functions.Exp(x)));
        var updated = batch.Update(cancellationToken: token);
        var error = Assert.Throws<InvalidOperationException>(() =>
            batch.ResampleAndMove(updated, 2, 0.1, cancellationToken: token));
        Assert.Contains("chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GlobalSelectionCopiesWholeRowsAndStartsTheNextBatchAtEqualWeights()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scale = model.Parameter("s", new HalfNormal(1));
        var pair = model.Parameter("pair", new Normal(0, 1), new Dimension("group", 2));
        model.Deterministic("total", scale + Functions.Sum(pair));
        var fit = model.Sample(new NutsOptions(31) { Chains = 2, Warmup = 150, Draws = 4 }, cancellationToken: token);
        // Only the second chain survives, with exact total counts 2 + 2 + 4.
        var weighted = fit.Reweight(d => d.Chain == 0 || d.Draw == 1 ? double.NegativeInfinity
            : d.Draw == 3 ? Math.Log(2) : 0, cancellationToken: token);
        var resampled = weighted.Resample(73, token);
        Assert.Equal([4, 4, 6, 6, 7, 7, 7, 7], resampled.Ancestors);
        Assert.Equal(3, resampled.ResamplingDiagnostics.DistinctAncestors);
        Assert.Null(resampled.MoveDiagnostics);
        Assert.Same(fit, resampled.OriginalFit);
        Assert.Same(weighted.UpdateDiagnostics, resampled.UpdateDiagnostics);
        Assert.Same(fit["pair"].Dimension, resampled["pair"].Dimension);
        Assert.All(resampled.Weights(), value => Assert.Equal(0.125, value));
        Assert.Equal(resampled["total"].Draws(), model.PredictExpectedResponse(resampled, token)["total"].Draws());
        for (var i = 0; i < resampled.Ancestors.Count; i++)
        {
            var parent = fit.GetDraw(1, resampled.Ancestors[i] % 4);
            var copy = resampled.GetDraw(i / 4, i % 4);
            Assert.Equal(parent["s"], copy["s"]);
            Assert.Equal(parent["pair", 0], copy["pair", 0]);
            Assert.Equal(parent["pair", 1], copy["pair", 1]);
        }

        var next = resampled.Keep("s").Reweight(_ => 0, cancellationToken: token);
        Assert.Equal(2u, next.UpdateCount);
        Assert.Equal(0, next.RawLogWeights()[0, 0]);
        Assert.Equal(resampled.Weights(), next.Weights());
        Assert.Same(fit, next.OriginalFit);
        Assert.True(double.IsNaN(next["s"].Summary(0, 0.9, token).EffectiveSampleSize));
        var summary = resampled["s"].Summary(0, 0.9, token);
        Assert.True(double.IsNaN(summary.RHat));
        Assert.True(double.IsNaN(summary.RankNormalizedRHat));
        Assert.True(double.IsNaN(summary.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(summary.TailEffectiveSampleSize));
        Assert.Equal(double.NegativeInfinity, weighted.RawLogWeights()[0, 0]);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void FailedWeightsRecoverTheGaussianEffectAndPopulationUnderTheJointTarget()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var center = model.Parameter("c", new Normal(0, 1));
        var prior = model.SamplePrior(2500, 42, token);
        var group = prior.BeginUpdate();
        var c = group.Retain("c");
        var effect = group.Parameter("e", new Normal(c, 1));
        group.Deterministic("difference", effect - c);
        const double y = 2.5;
        const double sd = 0.001;
        group.Observe("y", new Normal(effect, sd), [y]);
        group.Outcome("next", new Normal(effect, 1), 1);
        var weighted = group.Update(2, 710, cancellationToken: token);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        var moved = group.ResampleAndMove(weighted, 16, 0.00085, cancellationToken: token);
        Assert.Equal(weighted.Resample(cancellationToken: token).Ancestors, moved.Ancestors);
        Assert.Equal(prior.Draws, moved.Draws);
        Assert.Equal(16, moved.MoveCount);
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
        Assert.Null(moved.OriginalFit);
        var diagnostics = Assert.IsType<MoveDiagnostics>(moved.MoveDiagnostics);
        Assert.Equal(40_000, diagnostics.Transitions);
        Assert.Equal(0, diagnostics.Divergences);
        Assert.InRange(diagnostics.MeanAcceptance, 0.75, 1);
        Assert.InRange(diagnostics.ParentAcceptanceRate, 0.1, 0.8);
        Assert.True(diagnostics.DistinctParents > moved.ResamplingDiagnostics.DistinctAncestors);
        Assert.All(moved.Weights(), w => Assert.Equal(1.0 / prior.Draws, w));
        Assert.True(double.IsNaN(moved["e"].Summary(0, 0.9, token).EffectiveSampleSize));

        // Var(e) = 2 before observing y. Conditioning the bivariate normal gives
        // E[e|y] = 2y/(2+s²), E[c|y] = y/(2+s²) and Var(c|y) = 1 - 1/(2+s²).
        var precision = 1 / (2 + sd * sd);
        var eSummary = moved["e"].Summary(0, 0.9, token);
        var cSummary = moved["c"].Summary(0, 0.9, token);
        Assert.InRange(Math.Abs(eSummary.Mean - 2 * y * precision), 0, 0.00012);
        Assert.InRange(Math.Abs(eSummary.StandardDeviation - sd * Math.Sqrt(2 * precision)), 0, 0.0001);
        Assert.InRange(Math.Abs(cSummary.Mean - y * precision), 0, 0.09);
        Assert.InRange(Math.Abs(cSummary.StandardDeviation - Math.Sqrt(1 - precision)), 0, 0.07);
        var parents = prior["c"].Draws().ToHashSet();
        for (var i = 0; i < moved.Draws; i++)
        {
            var row = moved.GetDraw(0, i);
            Assert.Contains(row["c"], parents);
            Assert.Equal(row["e"] - row["c"], row["difference"]);
        }

        var prediction = group.PredictExpectedResponse(moved, token);
        Assert.Equal(moved["e"].Draws(), prediction["next"].Draws());
        var simulated = group.Simulate(moved, 81, token);
        Assert.InRange(simulated["next"].Summary(0, 0.9, token).StandardDeviation, 0.93, 1.07);
        Assert.True(double.IsNaN(simulated["next"].Summary(0, 0.9, token).RHat));
        var next = moved.Keep("e", "c").BeginUpdate();
        next.RetainAll();
        next.AddLogLikelihood(-0.5 * next.Fitted("e"));
        var again = next.Update(cancellationToken: token);
        Assert.Equal(16, again.MoveCount);
        Assert.Equal(2u, again.UpdateCount);
        Assert.Equal(-0.5 * moved.GetDraw(0, 0)["e"], again.RawLogWeights()[0, 0]);

        // A full model can explore population values outside the finite source.
        var fullEffect = model.Parameter("e", new Normal(center, 1));
        model.Observe("y", new Normal(fullEffect, sd), [y]);
        var full = model.Sample(new NutsOptions(711) { Chains = 2, Draws = 1200, Warmup = 600 }, cancellationToken: token);
        Assert.InRange(Math.Abs(full["c"].Summary(0, 0.9, token).Mean - cSummary.Mean), 0, 0.12);
        Assert.InRange(Math.Abs(full["e"].Summary(0, 0.9, token).Mean - eSummary.Mean), 0, 0.00015);
    }

    [Fact]
    public void SmoothingForEstimationCannotChangeTheResamplingDistribution()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(125, 14, token);
        double Ratio(JointDraw d) => -0.82 * Math.Log((d.Draw + 0.5) / prior.Draws);
        var smoothed = prior.Reweight(Ratio, cancellationToken: token);
        var raw = prior.Reweight(Ratio, smooth: false, cancellationToken: token);
        Assert.NotEqual(raw.Weights()[0], smoothed.Weights()[0]);
        var selected = smoothed.Resample(37, token);
        Assert.Equal(raw.Resample(37, token).Ancestors, selected.Ancestors);
        var counts = new int[prior.Draws];
        foreach (var index in selected.Ancestors)
        {
            counts[index]++;
        }

        var weights = raw.Weights();
        for (var i = 0; i < prior.Draws; i++)
        {
            // With a single random offset each count rounds either up or down.
            Assert.True(Math.Abs(counts[i] - weights[i] * prior.Draws) < 1);
        }
    }

    [Fact]
    public void FixedInputsRequireFiniteValuesButNoContinuousGradient()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Deterministic("small", Expr.Constant(1e-310));
        var group = model.SamplePrior(100, 55, token).BeginUpdate();
        group.Parameter("e", new Normal(0, 1));
        // log(small) is a finite constant in the conditional target. Its derivative
        // overflows only in a coordinate held fixed throughout every trajectory.
        group.AddLogLikelihood(Functions.Log(group.Fitted("small")));
        var updated = group.Update(cancellationToken: token);
        var moved = group.ResampleAndMove(updated, 2, 0.3, cancellationToken: token);
        Assert.Equal(1, moved.MoveDiagnostics!.ParentAcceptanceRate);
        Assert.NotEqual(updated["e"].Draws(), moved["e"].Draws());
    }

    [Fact]
    public void MovesRejectStaleOrForeignDrawsInvalidControlsAndCancellation()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(100, 71, token);
        var group = prior.BeginUpdate();
        group.RetainAll();
        var initial = group.Update(cancellationToken: token);
        Assert.Throws<InvalidOperationException>(() => group.ResampleAndMove(initial, 1, 0.1, cancellationToken: token));
        var effect = group.Parameter("e", new Normal(0, 1));
        var updated = group.Update(cancellationToken: token);
        var other = prior.Reweight(_ => 0, cancellationToken: token);
        Assert.Throws<ArgumentException>(() => group.ResampleAndMove(other, 1, 0.1, cancellationToken: token));
        Assert.Throws<ArgumentException>(() => group.ResampleAndMove(updated.Keep("x"), 1, 0.1, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.ResampleAndMove(updated, 0, 0.1, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.ResampleAndMove(updated, 1, double.NaN, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.ResampleAndMove(updated, 1, 0.1, maxDepth: 0, cancellationToken: token));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => updated.Resample(cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => group.ResampleAndMove(updated, 1, 0.1, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => group.Simulate(updated, 12, canceled));
        group.Observe("extra", new Normal(effect, 1), [0.2]);
        Assert.Throws<ArgumentException>(() => group.ResampleAndMove(updated, 1, 0.1, cancellationToken: token));
    }

    [Fact]
    public void NewScaleMovesIncludeTheJacobianAndUseTheCurrentFittedDraw()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("s", new HalfNormal(1));
        var cut = model.SamplePrior(2000, 44, token).Reweight(
            d => d["s"] > 1 ? double.NegativeInfinity : 2 * Math.Log(d["s"]), cancellationToken: token);
        var batch = cut.BeginUpdate();
        var scale = batch.Parameter("scale", new HalfNormal(1));
        var input = batch.Retain("s");
        var x = batch.Parameter("x", new Normal(input, 1));
        batch.Deterministic("mean", x + scale);
        batch.Outcome("future", new Normal(x + scale, input), 1);
        var weighted = batch.Update(2, cancellationToken: token);
        var moved = batch.ResampleAndMove(weighted, 4, 0.3, seed: 72, cancellationToken: token);
        var replay = batch.ResampleAndMove(weighted, 4, 0.3, seed: 72, cancellationToken: token);
        Assert.Equal(moved["x"].Draws(), replay["x"].Draws());
        Assert.Equal(moved["s"].Draws(), replay["s"].Draws());
        Assert.Equal(moved.MoveDiagnostics, replay.MoveDiagnostics);
        Assert.InRange(Math.Abs(moved["scale"].Summary(0, 0.9, token).Mean - Math.Sqrt(2 / Math.PI)), 0, 0.05);
        Assert.InRange(Math.Abs(moved["s"].Summary(0, 0.9, token).Mean - cut["s"].Summary(0, 0.9, token).Mean), 0, 0.025);
        Assert.All(moved["s"].Draws(), value => Assert.InRange(value, 0, 1));
        Assert.Equal(moved["mean"].Draws(), batch.PredictExpectedResponse(moved, token)["future"].Draws());
        Assert.Equal(moved["mean"].Draws(), batch.PredictExpectedResponse(moved, token)["mean"].Draws());
    }
}
