// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class GlobeTests
{
    [Fact]
    public void SixOfNineUpdatesTheWaterProbabilityAndThePredictiveCounts()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        model.Observe("water", new Binomial(p), Response.Binomial([6], 9));

        var prior = model.SamplePrior(20_000, 1, token);
        var before = model.Simulate(prior, 2, token)["water"].Draws();
        var options = new NutsOptions(3) { Chains = 4, Draws = 2000, TargetAcceptance = 0.9 };
        var fit = model.Sample(options, cancellationToken: token);
        var summary = fit["p"].Summary();
        var expected = model.PredictExpectedResponse(fit, token)["water"].Draws();
        var after = model.Simulate(fit, 4, token)["water"].Draws();

        // Beta(1, 1) and nine trials give equal probability to the ten possible counts.
        for (var k = 0; k <= 9; k++)
        {
            Assert.InRange(Math.Abs(before.Count(value => value == k) / (double)before.Length - 0.1), 0, 0.012);
        }

        // At log odds zero the likelihood is 84/512 and the logit coordinate contributes a Jacobian of 1/4.
        var gradient = new double[1];
        Assert.Equal(Math.Log(84d / 2048), model.Compile().Evaluate([0], gradient), 1e-12);
        Assert.Equal(1.5, gradient[0], 1e-12);
        var terms = model.LogLikelihood(fit, "water", token).AsTensorSpan();
        var probability = fit["p"].Draws();
        for (var i = 0; i < probability.Length; i++)
        {
            var value = probability[i];
            var logMass = Math.Log(84) + (6 * Math.Log(value)) + (3 * Math.Log(1 - value));
            Assert.Equal(logMass, terms[i / fit.Draws, i % fit.Draws, 0], 1e-10);
            Assert.Equal(9 * value, expected[i], 1e-12);
            Assert.InRange(after[i], 0d, 9d);
            Assert.Equal(Math.Floor(after[i]), after[i]);
        }

        Assert.Equal(0, fit.Divergences);
        Assert.InRange(summary.RankNormalizedRHat, 0.95, 1.05);
        Assert.True(summary.BulkEffectiveSampleSize > 400);

        // The posterior is Beta(7, 4). Replication adds binomial variation at each draw.
        Assert.InRange(Math.Abs(summary.Mean - (7d / 11)), 0, 0.02);
        Assert.InRange(Math.Abs(expected.Average() - (63d / 11)), 0, 0.2);
        Assert.InRange(Math.Abs(after.Average() - (63d / 11)), 0, 0.2);
        Assert.InRange(Math.Abs(SpanPrimitives.Variance<double>(expected) - (189d / 121)), 0, 0.25);
        Assert.InRange(Math.Abs(SpanPrimitives.Variance<double>(after) - (420d / 121)), 0, 0.35);
    }
}
