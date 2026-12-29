// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using MetropolisTrial;

namespace Axiotypic.Statistics.Bayesian;

public sealed class MetropolisTrialTests
{
    private const ulong Seed = 82401;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Tier", "Slow")]
    public void BothSamplersRecoverTheAnalyticNormalPosterior()
    {
        var walk = Trial.Normal.Sample(Seed, Token);
        var nuts = Trial.Nuts(Seed, Token);
        foreach (var fit in new[] { walk, nuts })
        {
            var estimate = CheckMixing(fit.First);
            Assert.Equal(0.75, estimate.Mean, 0.02);
            Assert.Equal(0.25, estimate.Variance, 0.02);
        }

        Assert.Equal(0, nuts.Divergences);
        Assert.Equal(0, nuts.DepthHits);
    }

    [Fact]
    public void AJointProposalPreservesCorrelationAndBothMarginals()
    {
        var fit = Trial.Correlated.Sample(Seed, Token);
        Assert.Equal(0.9, fit.Correlation(), 0.02);
        foreach (var values in new[] { fit.First, fit.Second! })
        {
            var estimate = CheckMixing(values);
            Assert.Equal(0, estimate.Mean, 0.06);
            Assert.Equal(1, estimate.Variance, 0.06);
        }
    }

    [Fact]
    public void LogOddsRecoverTheOriginalBetaMoments()
    {
        var estimate = CheckMixing(Trial.Bounded.Sample(Seed, Token).Probabilities());
        Assert.Equal(2.0 / 7, estimate.Mean, 0.005);
        Assert.Equal(5.0 / 196, estimate.Variance, 0.002);
    }

    [Fact]
    public void TinyAndExcessiveStepsBothLoseEffectiveDraws()
    {
        var small = Trial.Small.Sample(Seed, Token);
        var normal = Trial.Normal.Sample(Seed, Token);
        var large = Trial.Large.Sample(Seed, Token);
        // At stationarity acceptance is twice the probability of moving closer to the mean.
        // The current standardized deviation divided by the normal increment is standard Cauchy.
        Assert.Equal(2 / Math.PI * Math.Atan(1 / Trial.Small.Scale), small.Acceptance, 0.007);
        Assert.Equal(2 / Math.PI * Math.Atan(1 / Trial.Normal.Scale), normal.Acceptance, 0.007);
        Assert.Equal(2 / Math.PI * Math.Atan(1 / Trial.Large.Scale), large.Acceptance, 0.007);
        var bulk = ChainDiagnostics.BulkEffectiveSampleSize(normal.First);
        Assert.True(ChainDiagnostics.BulkEffectiveSampleSize(small.First) < bulk / 2);
        Assert.True(ChainDiagnostics.BulkEffectiveSampleSize(large.First) < bulk / 2);
    }

    [Fact]
    public void DispersedStartsRevealChainsTrappedInOppositeModes()
    {
        var fit = Trial.Separated.Sample(Seed, Token);
        var estimate = Estimate.From(fit.First);
        Assert.InRange(estimate.Mean, -0.1, 0.1);
        Assert.True(estimate.Ranks.RankNormalizedRHat > 1.1);
        Assert.True(estimate.Ranks.BulkEffectiveSampleSize < 100);
        Assert.All(fit.First.Take(2), row => Assert.True(row.Max() < 0));
        Assert.All(fit.First.Skip(2), row => Assert.True(row.Min() > 0));
    }

    [Fact]
    public void InvalidTrajectoriesHaveNoMassAndTheRateMatchesQuadrature()
    {
        Assert.Equal(double.NegativeInfinity, Targets.Depletion([1.1]));
        Assert.Equal(double.NegativeInfinity, Targets.Depletion([-0.1]));
        Assert.True(double.IsFinite(Targets.Depletion([1.0])));
        var reference = Integrate(4096);
        var coarse = Integrate(2048);
        Assert.Equal(coarse.Mean, reference.Mean, 1e-12);
        Assert.Equal(coarse.Variance, reference.Variance, 1e-12);
        var fit = Trial.Simulator.Sample(Seed, Token);
        Assert.True(fit.Outside > 0);
        Assert.All(fit.First, row => Assert.True(row.Min() >= 0 && row.Max() <= 1));
        var estimate = CheckMixing(fit.First);
        Assert.Equal(reference.Mean, estimate.Mean, 0.002);
        Assert.Equal(reference.Variance, estimate.Variance, 0.00025);
    }

    // Direct polynomials for the three readings. The first step restricts the feasible rate to [0, 1].
    // Integrate uniform prior mass on this interval without invoking the sampler or the simulator.
    private static (double Mean, double Variance) Integrate(int intervals)
    {
        double mass = 0, first = 0, second = 0;
        for (var i = 0; i < intervals; i++)
        {
            var k = (i + 0.5) / intervals;
            var a = 1 - k;
            var b = 1 - 2 * k + 2 * k * k - k * k * k;
            var c = b * (1 - k * b);
            var weight = Math.Exp(-50 * (Math.Pow(a - 0.65, 2) + Math.Pow(b - 0.52, 2) + Math.Pow(c - 0.42, 2)));
            mass += weight;
            first += k * weight;
            second += k * k * weight;
        }

        var mean = first / mass;
        return (mean, second / mass - mean * mean);
    }

    private static Estimate CheckMixing(double[][] values)
    {
        Assert.Equal(4, values.Length);
        Assert.All(values, row => Assert.Equal(50000, row.Length));
        var result = Estimate.From(values);
        Assert.True(result.Ranks.RankNormalizedRHat < 1.01);
        Assert.True(result.Ranks.BulkEffectiveSampleSize > 400);
        Assert.True(result.Ranks.TailEffectiveSampleSize > 400);
        return result;
    }
}
