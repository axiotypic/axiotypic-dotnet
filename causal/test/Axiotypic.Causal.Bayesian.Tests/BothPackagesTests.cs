// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Bayesian;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.Statistics.Bayesian;

// A caller's own namespace, where neither package has priority.
namespace Consumer.WithBothPackages;

public sealed class BothPackagesTests
{
    private static readonly Normal s_prior = new(0, 2);

    private static readonly NutsOptions s_options = new(8128) { Chains = 1, Warmup = 20, Draws = 8 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachWayToFitGivesTheSameLogisticFitResult()
    {
        var comparison = TutoringStudy.Compare();
        LogisticFitResult expected = comparison.FitLogistic(Token);
        Func<CancellationToken, LogisticFitResult> bound = comparison.FitLogistic;
        Func<OutcomeComparison, CancellationToken, LogisticFitResult> unbound = LogisticFitEstimation.FitLogistic;

        // The groups pass at rates of 0.2, 0.4, 0.7 and 0.8, and half of the students are in each stratum.
        Assert.Equal(0.15, expected.Summary[2].Value, 1e-12);
        Assert.Equal(Math.Sqrt(173.0 / 32000), expected.StandardError!.Value, 1e-12);
        foreach (var result in new[] { bound(Token), unbound(comparison, Token), LogisticFitEstimation.FitLogistic(comparison, Token) })
        {
            Assert.Equal(expected.StandardError, result.StandardError);
            Assert.Equal(expected.ToString(), result.ToString());
        }
    }

    [Fact]
    public void EachWayToSampleGivesTheSameLogisticSamplingResult()
    {
        var comparison = TutoringStudy.Compare();
        LogisticSamplingResult expected = comparison.SampleLogistic(s_prior, s_options, Token);
        Func<RealDistribution, NutsOptions, CancellationToken, LogisticSamplingResult> bound = comparison.SampleLogistic;
        Func<OutcomeComparison, RealDistribution, NutsOptions, CancellationToken, LogisticSamplingResult> unbound =
            LogisticEstimation.SampleLogistic;

        double[] draws = expected.Posterior["difference"].Draws();
        Assert.Equal(s_options.Draws, draws.Length);
        foreach (var result in new[]
        {
            bound(s_prior, s_options, Token),
            unbound(comparison, s_prior, s_options, Token),
            LogisticEstimation.SampleLogistic(comparison, s_prior, s_options, Token),
        })
        {
            Assert.Equal(draws, result.Posterior["difference"].Draws());
            Assert.Equal(expected.ToString(), result.ToString());
        }
    }
}
