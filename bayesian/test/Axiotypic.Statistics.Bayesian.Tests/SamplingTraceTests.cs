// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SamplingTraceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheShiftedPredictionHasOneDivergentTransition()
    {
        var fit = NetMCImportTests.Import("shifted");
        var batch = fit.BeginUpdate();
        batch.Outcome("next", new Normal(2 * batch.Fitted("level") + 1, 1), 1);
        var next = batch.PredictExpectedResponse(fit, Token).Quantities.Single();
        var trace = fit.Trace(next);
        Assert.Same(fit, trace.Source);
        Assert.Same(next, trace.Quantity);
        Assert.Equal(16, trace.Rows.Count());
        var row = Assert.Single(trace.Rows, item => item.Diverged);
        Assert.Equal((1, 3), (row.Chain, row.Draw));
        Assert.Equal(row, trace[1, 3]);
        Assert.Equal(29, row.Value);
        Assert.Equal(-14, row.LogDensity);
        Assert.Equal(3, row.Depth);
        Assert.Equal(9, row.LeapfrogSteps);
        Assert.All(trace.Rows, item =>
        {
            Assert.Null(item.Termination);
            Assert.Null(item.Energy);
            Assert.Equal(2 * fit.GetDraw(item.Chain, item.Draw)["level"] + 1, item.Value);
        });

        Assert.False(trace.Check.Passed);
        var shift = Assert.Single(trace.Check.Findings, f =>
            f.Diagnostic == SamplingDiagnostic.RankNormalizedRHat && f.Quantity == next);
        Assert.Equal(next.Variable.Summary(0, 0.9, Token).RankNormalizedRHat, shift.Value);
        Assert.True(shift.Value > shift.Limit);
        Assert.Contains(trace.Check.Findings, f => f.Diagnostic == SamplingDiagnostic.Divergences && f.Chain == 1);
        Assert.Contains(trace.Check.Findings, f => f.Quantity == fit.Quantities[0]);
        Assert.Equal([SamplingDiagnostic.MaximumDepthHits, SamplingDiagnostic.Ebfmi],
            trace.Check.Unavailable.Select(f => f.Diagnostic));
        var relaxed = fit.Trace(next, new SamplingCheckOptions(maxRHat: 100, minEssPerChain: 0, maxDivergencesPerChain: 1));
        Assert.Empty(relaxed.Check.Findings);
        Assert.False(relaxed.Check.Passed);
        Assert.True(relaxed[1, 3].Diverged);
    }

    [Fact]
    public void OnlyTheOriginalTimeOrderAndSourceCanBeTraced()
    {
        var fit = NetMCImportTests.Import("shifted");
        var other = NetMCImportTests.Import("shifted");
        var batch = other.BeginUpdate();
        batch.Outcome("next", new Normal(batch.Fitted("level"), 1), 1);
        Assert.Throws<ArgumentNullException>(() => fit.Trace(null!));
        Assert.Throws<ArgumentException>("quantity", () => fit.Trace(other.Quantities[0]));
        Assert.Throws<ArgumentException>("quantity", () => fit.Trace(fit.Keep("level").Quantities[0]));
        Assert.Throws<ArgumentException>("quantity", () => fit.Trace(batch.PredictExpectedResponse(other, Token).Quantities[0]));
        Assert.Throws<ArgumentException>("quantity", () => other.Trace(batch.Simulate(other, 3, Token).Quantities[0]));

        var weighted = fit.Reweight(_ => 0, smooth: false, cancellationToken: Token);
        var selected = weighted.Resample(74, Token);
        Assert.Contains("weights", Assert.Throws<InvalidOperationException>(() => weighted.Trace(weighted.Quantities[0])).Message,
            StringComparison.Ordinal);
        Assert.Contains("selection", Assert.Throws<InvalidOperationException>(() => selected.Trace(selected.Quantities[0])).Message,
            StringComparison.Ordinal);
        var priorModel = new Model();
        priorModel.Parameter("level", new Normal(0, 1));
        var prior = priorModel.SamplePrior(16, 713, Token);
        Assert.Throws<InvalidOperationException>(() => prior.Trace(prior.Quantities[0]));
    }

    [Fact]
    public void MeanPrecisionNeedsAFiniteErrorInTheSameUnits()
    {
        var estimate = new ElementSummary("rate", 0.5, 0.25, 0, 1, 100, 1);
        Assert.True(estimate.MeetsMeanTolerance(0.025));
        Assert.False(estimate.MeetsMeanTolerance(0.024));
        Assert.False((estimate with { EffectiveSampleSize = double.NaN }).MeetsMeanTolerance(1));
        Assert.False((estimate with { EffectiveSampleSize = 0 }).MeetsMeanTolerance(double.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => estimate.MeetsMeanTolerance(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => estimate.MeetsMeanTolerance(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => estimate.MeetsMeanTolerance(double.PositiveInfinity));
    }

    [Fact]
    public void RetainedRowsMatchTheNativeRecordsAndSelectedElement()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Deterministic("effect", 2 * mu);
        model.Outcome("y", new Normal(Functions.Concat(mu, 2 * mu + 1), 1), 2);
        var fit = model.Sample(new NutsOptions(713) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        var effect = fit.Trace(fit.Quantities.Single(q => q.Name == "effect"));
        var expected = model.PredictExpectedResponse(fit, Token);
        var trace = fit.Trace(expected.Quantities.Single(q => q.Variable.Name == "y" && q.Element == 1));
        var index = 0;
        foreach (var row in trace.Rows)
        {
            Assert.Equal((index / 20, index % 20), (row.Chain, row.Draw));
            var transition = fit.Statistics(row.Chain)[row.Draw];
            Assert.Equal(effect[row.Chain, row.Draw].Value + 1, row.Value);
            Assert.Equal(transition.LogDensity, row.LogDensity);
            Assert.Equal(transition.Energy, row.Energy);
            Assert.Equal(transition.Depth, row.Depth);
            Assert.Equal(transition.LeapfrogSteps, row.LeapfrogSteps);
            Assert.Equal(transition.Termination, row.Termination);
            Assert.Equal(transition.Termination == NutsTermination.Divergence, row.Diverged);
            index++;
        }

        Assert.Equal(40, index);
        Assert.Throws<ArgumentOutOfRangeException>("chain", () => trace[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("chain", () => trace[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("draw", () => trace[0, -1]);
        Assert.Throws<ArgumentOutOfRangeException>("draw", () => trace[0, 20]);
    }
}
