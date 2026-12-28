// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Samples;

namespace Axiotypic.Statistics.Bayesian;

public sealed class MediationTests
{
    [Fact]
    public void OneMediatorDrawGivesTheExpectedChangesVarianceAndCovariance()
    {
        // Give the sampler a prior to draw from, but hold all five coefficients constant.
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Deterministic("a", 1);
        model.Deterministic("b", 2);
        model.Deterministic("c", -1);
        model.Deterministic("d", 0.5);
        model.Deterministic("e", -1.5);
        var fit = model.SamplePrior(20_000, 10, TestContext.Current.CancellationToken);
        var low = Scenario.Simulate(fit, 0, seed: 11);
        var high = Scenario.Simulate(fit, 1, seed: 11);
        var fixedLow = Scenario.Simulate(fit, 0, seed: 11, fixedM: 3);
        var fixedHigh = Scenario.Simulate(fit, 1, seed: 11, fixedM: 3);

        // Shared errors cancel. The two changes are 0.5 - 1.5 * 2 and 0.5.
        Assert.Equal(-2.5, high.Average(r => r.D) - low.Average(r => r.D), 1e-12);
        Assert.Equal(0.5, fixedHigh.Average(r => r.D) - fixedLow.Average(r => r.D), 1e-12);

        // At A = 0, M - 1 = errorM and D + 2.5 = -1.5 * errorM + errorD.
        // Allow six standard errors. For Gaussian products these margins are about
        // 6 * sqrt(2 * 2.5^2 / n) and 6 * sqrt((2.5 + 1.5^2) / n), respectively.
        var meanM = low.Average(r => r.M);
        var meanD = low.Average(r => r.D);
        Assert.Equal(1, meanM, 0.043);
        Assert.Equal(-2.5, meanD, 0.068);
        var variance = low.Average(r => (r.D - meanD) * (r.D - meanD));
        var covariance = low.Average(r => (r.M - meanM) * (r.D - meanD));
        Assert.Equal(2.5, variance, 0.15);
        Assert.Equal(-1.5, covariance, 0.093);
    }

    [Fact]
    public void PairedScenariosKeepEachWeightedDrawAndLeaveTheEvidenceAlone()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1));
        var b = model.Parameter("b", new Normal(0, 1));
        var c = model.Parameter("c", new Normal(0, 1));
        var d = model.Parameter("d", new Normal(0, 1));
        var e = model.Parameter("e", new Normal(0, 1));
        model.Observe("M", new Normal(a + b, 1), [2d]);
        model.Observe("D", new Normal(c + d + (2 * e), 0.5), [3d]);
        var fit = model.Sample(new NutsOptions(12) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: token);
        var beforeM = model.LogLikelihood(fit, "M", token).AsTensorSpan();
        var beforeD = model.LogLikelihood(fit, "D", token).AsTensorSpan();
        var source = fit.Reweight(p => p.Draw == 0 ? double.NegativeInfinity : 0.2 * p["b"],
            smooth: false, cancellationToken: token);
        var weights = source.Weights();
        var low = Scenario.Simulate(source, 0, seed: 13);
        var high = Scenario.Simulate(source, 1, seed: 13);
        var held = Scenario.Simulate(source, 1, seed: 13, fixedM: -2);
        Assert.Equal(low, Scenario.Simulate(source, 0, seed: 13));
        Assert.NotEqual(low[1].M, Scenario.Simulate(source, 0, seed: 14)[1].M);

        Assert.Equal(weights, source.Weights());
        Assert.Equal(weights, low.Select(row => row.Weight));
        Assert.Equal(weights, held.Select(row => row.Weight));
        Assert.Equal(0u, fit.UpdateCount);
        Assert.Equal(1u, source.UpdateCount);
        var afterM = model.LogLikelihood(fit, "M", token).AsTensorSpan();
        var afterD = model.LogLikelihood(fit, "D", token).AsTensorSpan();
        var change = 0d;
        for (var i = 0; i < weights.Length; i++)
        {
            var p = source.GetDraw(i / fit.Draws, i % fit.Draws);
            Assert.Equal(p, low[i].Source);
            Assert.Equal(p, high[i].Source);
            Assert.Equal(p, held[i].Source);
            Assert.Equal(p["b"], high[i].M - low[i].M, 1e-12);
            Assert.Equal(p["d"] + (p["e"] * p["b"]), high[i].D - low[i].D, 1e-12);
            change += weights[i] * (p["d"] + (p["e"] * p["b"]));
            Assert.Equal(-2, held[i].M);
            Assert.Equal(p["e"] * (-2 - high[i].M), held[i].D - high[i].D, 1e-12);
            Assert.Equal(beforeM[p.Chain, p.Draw, 0], afterM[p.Chain, p.Draw, 0]);
            Assert.Equal(beforeD[p.Chain, p.Draw, 0], afterD[p.Chain, p.Draw, 0]);
        }

        Assert.Equal(change, Scenario.MeanD(high) - Scenario.MeanD(low), 1e-12);
    }
}
