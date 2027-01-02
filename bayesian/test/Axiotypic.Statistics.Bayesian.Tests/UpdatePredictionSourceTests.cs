// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class UpdatePredictionSourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void MatchingWeightsAndUpdateCountsCannotSubstituteForApplyingTheBatch()
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(12) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: Token);
        var batch = Observe(fit);
        var sibling = Observe(fit).Update(cancellationToken: Token);
        AssertRejected(batch, fit);
        AssertRejected(batch, fit.Reweight(_ => 0, cancellationToken: Token));
        var updated = batch.Update(cancellationToken: Token);
        Assert.Equal(updated.UpdateCount, sibling.UpdateCount);
        Assert.Equal(updated.Weights(), sibling.Weights());
        AssertRejected(batch, sibling);
        AssertRejected(batch, Observe(sibling).Update(cancellationToken: Token));

        var projection = updated.BeginUpdate();
        projection.Outcome("y", new Normal(projection.Fitted("mu"), 1), 1);
        AssertPredicts(projection, fit);
        AssertPredicts(projection, sibling);
        AssertPredicts(batch, updated);
    }

    [Fact]
    public void EditingTheFirstBatchInvalidatesPredictionsOnThatBatchAlone()
    {
        var prior = Prior(65_536);
        var first = Observe(prior);
        var one = first.Update(smooth: false, cancellationToken: Token);
        AssertMoments(first, one, 0.5, 0.5);

        var second = Observe(one, -2);
        AssertRejected(second, one);
        var sequential = second.Update(smooth: false, cancellationToken: Token);
        AssertMoments(first, sequential, -1d / 3, 1d / 3);
        AssertMoments(second, sequential, -1d / 3, 1d / 3);

        first.Observe("second", new Normal(first.Fitted("mu"), 1), [-2d]);
        AssertRejected(first, one);
        AssertRejected(first, sequential);
        var both = first.Update(smooth: false, cancellationToken: Token);
        Assert.Equal(sequential.Weights(), both.Weights());
        AssertRejected(second, both);
        AssertMoments(second, sequential, -1d / 3, 1d / 3);
        AssertMoments(first, both, -1d / 3, 1d / 3);
        AssertMoments(first, both.Resample(466, Token), -1d / 3, 1d / 3);

        // With unit variances, precision is 1 + n and the mean is sum(y) / (1 + n).
        static void AssertMoments(UpdateModel batch, ParameterDraws source, double mean, double variance)
        {
            var summary = batch.PredictExpectedResponse(source, Token)["y"].Summary();
            Assert.InRange(Math.Abs(summary.Mean - mean), 0, 0.04);
            Assert.InRange(Math.Abs(summary.StandardDeviation * summary.StandardDeviation - variance), 0, 0.04);
            Assert.InRange(Math.Abs(batch.Simulate(source, 467, Token)["y"].Summary().Mean - mean), 0, 0.04);
        }
    }

    [Fact]
    public void PredictionUsesTheSuppliedWeightsEvenWhenAReweightCancelsTheEvidence()
    {
        var prior = Prior();
        var batch = prior.BeginUpdate();
        var mu = batch.Retain("mu");
        batch.Outcome("y", new Normal(mu, 1), 1);
        batch.AddLogLikelihood(2 * mu);
        AssertRejected(batch, prior);
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        var reversed = updated.Reweight(d => -2 * d["mu"], smooth: false, cancellationToken: Token);
        Assert.NotEqual(prior.Weights(), updated.Weights());
        Assert.Equal(prior.Weights(), reversed.Weights());

        var excluded = updated.Reweight(d => d.Draw == 0 ? double.NegativeInfinity : 0, cancellationToken: Token);
        Assert.True(double.IsNaN(batch.PredictExpectedResponse(excluded, Token)["y"].Draws()[0]));
        Assert.True(double.IsNaN(batch.Simulate(excluded, 42, Token)["y"].Draws()[0]));

        var zeros = new ReadOnlyTensorSpan<double>(new double[updated.Draws], [1, updated.Draws]);
        var weighted = updated.ReweightLogRatios(zeros, cancellationToken: Token);
        var selected = weighted.Resample(42, Token);
        var next = selected.BeginUpdate();
        next.RetainAll();
        next.Parameter("extra", new Normal(0, 1));
        var expanded = next.Update(2, cancellationToken: Token);
        ParameterDraws[] sources = [updated, updated.Keep("mu"), reversed, weighted, selected, selected.Keep("mu"),
            expanded, next.ResampleAndMove(expanded, 1, 0.2, cancellationToken: Token)];
        foreach (var source in sources)
        {
            AssertPredicts(batch, source);
        }

        batch.AddLogLikelihood(0);
        foreach (var source in sources)
        {
            AssertRejected(batch, source);
        }

        AssertPredicts(batch, batch.Update(cancellationToken: Token));
    }

    [Fact]
    public void OnlySuccessfulChangesToTheDensityRequireAnotherUpdate()
    {
        var prior = Prior();
        var batch = prior.BeginUpdate();
        var mu = batch.Fitted("mu");
        var effect = batch.Parameter("effect", new Normal(mu, 1));
        var law = new Normal(effect, 1);
        batch.Outcome("y", law, 1);
        Assert.Throws<ArgumentException>("source", () => batch.PredictExpectedResponse(prior, Token));
        var proposals = batch.Update(2, cancellationToken: Token);
        AssertPredicts(batch, proposals, "effect");
        batch.Observe("observed", law, [1d]);
        AssertRejected(batch, proposals);

        var updated = batch.Update(2, 11, cancellationToken: Token);
        var repeated = batch.Update(3, 12, smooth: false, cancellationToken: Token);
        var moved = batch.ResampleAndMove(updated.Keep("effect"), 1, 0.2, cancellationToken: Token);
        var reweighted = updated.Reweight(_ => 0, cancellationToken: Token);
        Assert.Throws<ArgumentException>("updated",
            () => batch.ResampleAndMove(reweighted, 1, 0.2, cancellationToken: Token));

        batch.Outcome("future", law, 1);
        batch.Deterministic("copy", effect);
        batch.RetainAll();
        Assert.Throws<ArgumentException>(() => batch.Observe("observed", law, [2d]));
        foreach (var source in (ParameterDraws[])[updated, repeated, moved, reweighted])
        {
            AssertPredicts(batch, source, "effect");
        }

        // The population mean was needed only to generate the effect. Now only the calculation needs it.
        batch.Deterministic("center", mu);
        Assert.Throws<ArgumentException>("source", () => batch.PredictExpectedResponse(moved, Token));
        Assert.Same(moved, batch.Simulate(moved, 36, Token).Source);
        batch.Observe("another", law, [0d]);
        AssertRejected(batch, moved);
        AssertRejected(batch, updated);
        AssertPredicts(batch, batch.Update(cancellationToken: Token), "effect");
    }

    [Fact]
    public void CountAndRegressionObservationsAlsoInvalidateEarlierDraws()
    {
        var batch = Prior().BeginUpdate();
        var mu = batch.Retain("mu");
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var beta = batch.Coefficients("beta", design.Schema, new Normal(0, 1));
        batch.Outcome("y", new Normal(mu, 1), 1);
        var proposals = batch.Update(cancellationToken: Token);
        batch.Observe("counts", new Poisson(Functions.Exp(mu)), Response.Poisson([1]));
        AssertRejected(batch, proposals);
        var counts = batch.Update(cancellationToken: Token);
        batch.Observe("hits", new Binomial(Functions.Logistic(mu)), Response.Binomial([1], 2));
        AssertRejected(batch, counts);
        var hits = batch.Update(cancellationToken: Token);
        batch.Observe("regression", new RegressionSpec(design, Response.Poisson([2]), Link.Log), beta);
        AssertRejected(batch, hits);
        AssertPredicts(batch, batch.Update(cancellationToken: Token));
    }

    [Fact]
    public void UpdatesOnImportedAndReloadedDrawsStartANewHistory()
    {
        var prior = Prior();
        var updated = Observe(prior).Update(cancellationToken: Token);
        var imported = NetMCImportTests.Import("original");
        foreach (var root in (ParameterDraws[])[Reload(prior), Reload(updated), Reload(updated.Resample(42, Token)),
            imported, Reload(imported)])
        {
            var name = root.Import is null ? "mu" : "p";
            var batch = root.BeginUpdate();
            var law = new Normal(batch.Retain(name), 1);
            batch.Outcome("y", law, 1);
            AssertPredicts(batch, root, name);
            batch.Observe("reading", law, [1d]);
            AssertRejected(batch, root);
            var result = batch.Update(cancellationToken: Token);
            AssertPredicts(batch, result, name);
            var reloaded = Reload(result);
            Assert.Throws<ArgumentException>("source", () => batch.PredictExpectedResponse(reloaded, Token));
            Assert.Throws<ArgumentException>("source", () => batch.Simulate(reloaded, 42, Token));
        }
    }

    [Fact]
    public void ASourceMismatchPrecedesAllocationEvenForAnOutcomeWithNoInputs()
    {
        var prior = Prior();
        var batch = prior.BeginUpdate();
        batch.AddLogLikelihood(0);
        Assert.Throws<InvalidOperationException>(() => batch.PredictExpectedResponse(prior, Token));
        Assert.Throws<InvalidOperationException>(() => batch.Simulate(prior, 42, Token));
        batch.Outcome("large", new Normal(0, 1), int.MaxValue / prior.Draws + 1);
        Assert.Throws<ArgumentNullException>("source", () => batch.PredictExpectedResponse(null!, Token));
        Assert.Throws<ArgumentNullException>("source", () => batch.Simulate(null!, 42, Token));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => batch.PredictExpectedResponse(prior, canceled));
        Assert.Throws<OperationCanceledException>(() => batch.Simulate(prior, 42, canceled));
        AssertRejected(batch, prior);
    }

    [Fact]
    public void MissingInputsAreDetectedBeforeCallingAStatisticOrAllocatingPredictions()
    {
        var prior = Prior();
        var batch = Observe(prior);
        batch.Deterministic("twice", 2 * batch.Fitted("mu"));
        var incomplete = batch.Update(cancellationToken: Token).Keep("twice");

        var calls = 0;
        Assert.Throws<ArgumentException>("source", () => batch.CheckStatistics(incomplete, "y", 42,
            statistic: _ => ++calls, cancellationToken: Token));
        Assert.Equal(0, calls);

        // Allocating this outcome before checking for mu would overflow the number of elements.
        batch.Outcome("large", new Normal(0, 1), int.MaxValue / prior.Draws + 1);
        Assert.Throws<ArgumentException>("source", () => batch.Simulate(incomplete, 42, Token));
        Assert.Throws<ArgumentException>("source", () => batch.PredictExpectedResponse(incomplete, Token));
    }

    private static PriorDraws Prior(int draws = 256)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        return model.SamplePrior(draws, 465, Token);
    }

    private static UpdateModel Observe(ParameterDraws source, double value = 1)
    {
        var batch = source.BeginUpdate();
        batch.Observe("y", new Normal(batch.Retain("mu"), 1), [value]);
        return batch;
    }

    private static void AssertRejected(UpdateModel batch, ParameterDraws draws)
    {
        var error = Assert.Throws<ArgumentException>("source", () => batch.PredictExpectedResponse(draws, Token));
        Assert.Contains("Update", error.Message, StringComparison.Ordinal);
        Assert.Contains("Outcome", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("source", () => batch.Simulate(draws, 42, Token));
    }

    private static void AssertPredicts(UpdateModel batch, ParameterDraws source, string input = "mu")
    {
        var expected = batch.PredictExpectedResponse(source, Token);
        var simulated = batch.Simulate(source, 42, Token);
        foreach (var prediction in new[] { expected, simulated })
        {
            Assert.Same(source, prediction.Source);
            Assert.Equal((source.Chains, source.Draws), (prediction.Chains, prediction.Draws));
            Assert.Equal(source.Weights(), prediction.Weights());
        }

        Assert.Equal(source[input].Draws(), expected["y"].Draws());
        Assert.Equal(simulated["y"].Draws(), batch.Simulate(source, 42, Token)["y"].Draws());
    }
}
