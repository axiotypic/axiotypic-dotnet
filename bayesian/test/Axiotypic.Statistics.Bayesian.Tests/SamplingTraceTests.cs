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

    // One check needs several buffers of this size, so a smaller count means that no quantity was checked.
    private const int OneQuantity = 2 * 1000 * sizeof(double);

    [Fact]
    public void ReadingTheRowsOfATraceChecksNoQuantity()
    {
        var (model, source) = FourEffects(713);
        var bytes = AllocationCounter.Allocated(() => Unchecked(model, source), static item =>
        {
            var sum = 0d;
            foreach (var quantity in new[] { item.Fit.Quantities[1], item.Response })
            {
                sum += item.Fit.Trace(quantity).Rows.Sum(row => row.Value);
            }

            return sum;
        });
        Assert.InRange(bytes, 0, OneQuantity);
        Assert.True(AllocationCounter.Allocated(() => Unchecked(model, source), static item => item.Fit.Trace(item.Response).Check) > OneQuantity);
    }

    [Fact]
    public void ALaterCheckReusesTheRankDiagnosticsOfTheFit()
    {
        var (_, fit) = FourEffects(713);
        var trace = fit.Trace(fit.Quantities[0]);
        var check = trace.Check;
        Assert.Same(check, trace.Check);
        var bytes = AllocationCounter.Allocated(() => fit, static fit =>
            (fit.Trace(fit.Quantities[1]).Check, fit.Trace(fit.Quantities[2], s_strict).Check, fit.CheckSampling(s_strict)));
        Assert.InRange(bytes, 0, OneQuantity);
    }

    [Fact]
    public void ReadingACheckAgainAllocatesNothing()
    {
        var (_, fit) = FourEffects(713);
        var trace = fit.Trace(fit.Quantities[0]);
        var check = trace.Check;
        var same = true;
        var before = AllocationCounter.Start();
        for (var i = 0; i < 1000; i++)
        {
            same &= ReferenceEquals(check, trace.Check);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(same);
    }

    [Fact]
    public void TheFirstCheckOfAPredictionSharesItsBuffersWithTheFit()
    {
        var (model, source) = FourEffects(713);
        var fitOnly = AllocationCounter.Allocated(() => Unchecked(model, source), static item => item.Fit.CheckSampling());
        var both = AllocationCounter.Allocated(() => Unchecked(model, source), static item => item.Fit.Trace(item.Response).Check);
        Assert.InRange(both - fitOnly, 0, OneQuantity);
    }

    [Fact]
    public void ChecksKeepTheResultsOfEachFitAndSettingApart()
    {
        var (model, first) = FourEffects(713);
        var (otherModel, second) = FourEffects(714);
        var loose = new SamplingCheckOptions(maxRHat: 100, minEssPerChain: 0, minEbfmi: 0, maxDivergencesPerChain: 1000, maxDepthHitsPerChain: 1000);
        var items = new[] { Unchecked(model, first), Unchecked(otherModel, second) };

        // Alternate the fits and the limits, so that a result kept for one would show in the next.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var (fit, response) in items)
            {
                foreach (var quantity in fit.Quantities.Append(response))
                {
                    Assert.Empty(fit.Trace(quantity, loose).Check.Findings);
                    var expected = fit.Quantities.Concat(quantity == response ? [response] : []).SelectMany(Ranks);
                    var found = fit.Trace(quantity, s_strict).Check.Findings.Where(finding => finding.Quantity is not null);
                    Assert.Equal(expected, found.Select(finding => (finding.Quantity, finding.Diagnostic, finding.Value)));
                }

                Assert.Equal(fit.Quantities.SelectMany(Ranks), fit.CheckSampling(s_strict, Token).Findings.Where(finding => finding.Quantity is not null)
                    .Select(finding => (finding.Quantity, finding.Diagnostic, finding.Value)));
            }
        }

        Assert.NotEqual(items[0].Fit.Quantities.SelectMany(Ranks).Select(item => item.Value),
            items[1].Fit.Quantities.SelectMany(Ranks).Select(item => item.Value));

        // The summary computes the same diagnostics from the draws and keeps nothing.
        static IEnumerable<(ElementDraws? Quantity, SamplingDiagnostic Diagnostic, double Value)> Ranks(ElementDraws quantity)
        {
            var summary = quantity.Variable.Summary(quantity.Element, 0.9, Token);
            if (summary.RankNormalizedRHat > s_strict.MaxRHat)
            {
                yield return (quantity, SamplingDiagnostic.RankNormalizedRHat, summary.RankNormalizedRHat);
            }

            yield return (quantity, SamplingDiagnostic.BulkEffectiveSampleSize, summary.BulkEffectiveSampleSize);
            yield return (quantity, SamplingDiagnostic.TailEffectiveSampleSize, summary.TailEffectiveSampleSize);
        }
    }

    [Fact]
    public void ParallelReadersOfATraceGetOneCheck()
    {
        var (model, source) = FourEffects(713);
        var (fit, response) = Unchecked(model, source);
        var trace = fit.Trace(response, s_strict);
        var checks = new SamplingCheck[16];
        Parallel.For(0, checks.Length, new ParallelOptions { CancellationToken = Token }, i => checks[i] = trace.Check);
        Assert.All(checks, check => Assert.Same(trace.Check, check));
        Assert.Contains(trace.Check.Findings, finding => finding.Quantity == response);
    }

    // No run here can reach this effective sample size, so a check has findings for every quantity.
    private static readonly SamplingCheckOptions s_strict = new(maxRHat: 1, minEssPerChain: 1_000_000);

    private static (Model Model, Posterior Fit) FourEffects(ulong seed)
    {
        var model = new Model();
        var effects = model.Parameter("effects", new Normal(0, 1), new Dimension("site", 4));
        model.Observe("y", new Normal(2 * effects + 1, 1), [0d, 1, 2, 3]);
        return (model, model.Sample(new NutsOptions(seed) { Chains = 2, Warmup = 200, Draws = 1000 }, cancellationToken: Token));
    }

    // A new set with the same draws and transitions, for which nothing has been checked yet.
    private static (Posterior Fit, ElementDraws Response) Unchecked(Model model, Posterior source)
    {
        var fit = source.Keep("effects");
        Assert.Equal(4, fit.Quantities.Count);
        return (fit, model.PredictExpectedResponse(fit, Token).Quantities[3]);
    }
}
