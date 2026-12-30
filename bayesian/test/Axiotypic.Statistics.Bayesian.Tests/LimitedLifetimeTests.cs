// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class LimitedLifetimeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RecoveryAndEnrollmentUseDifferentObservationRules()
    {
        var study = new Model();
        var rate = study.Parameter("rate", new Gamma(2, 1));
        ValueRange[] recovery = [ValueRange.Exactly(1.3), ValueRange.Above(2), new ValueRange(0.5, 1)];
        study.Observe("recovery", new Exponential(rate), recovery);
        study.Observe("enrolled", new Truncated(new Exponential(rate), lower: 1), [1.2, 1.7, 3.1]);

        var prior = study.SamplePrior(100, 41, Token);
        var simulated = study.Simulate(prior, 42, Token);
        var fit = study.Sample(new NutsOptions(43) { Chains = 2, Warmup = 100, Draws = 200 }, cancellationToken: Token);
        var scores = study.LogLikelihood(fit, "recovery", Token).Loo(Token);
        Assert.Equal(3, scores.Pointwise.Count);
        Assert.Contains(simulated["recovery"].Draws(1), value => !recovery[1].Contains(value));
        Assert.All(simulated["enrolled"].Draws(0), value => Assert.True(value >= 1));
    }

    [Fact]
    public void ShapeOneIsExponentialForExactCensoredAndSelectedTimes()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        var law = new Weibull(1, 1 / rate);
        model.Observe("time", law, [new ValueRange(0.5), ValueRange.Above(2)]);
        model.Observe("entry", new Truncated(law, 1), [2, 3]);
        ValueRangeTests.CheckGamma(model, 5, 6.5);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Weibull(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Weibull(1, 0));
        Assert.Throws<ArgumentException>(() => law.LogDensities([0.0]));
    }

    [Fact]
    public void WeibullDrawsUseTheSameProbabilitiesAsTheStandaloneDistribution()
    {
        var reference = new WeibullDistribution(2, 3);
        var law = new Weibull(2, 3);
        foreach (var probability in new[] { 0.25, 0.875 })
        {
            var time = reference.Sample(new SequenceSource(probability));
            Assert.Equal(Math.Log(time), law.Draw([2, 3], new SequenceSource(probability)));
        }
    }

    [Theory]
    [InlineData(0.25, 0.0)]
    [InlineData(0.875, double.PositiveInfinity)]
    public void AWeibullLogTimeCanStayFiniteWhenTheTimeRoundsToZeroOrInfinity(double probability, double rounded)
    {
        const double Shape = 0.0001;
        var time = new WeibullDistribution(Shape, 1).Quantile(probability);
        Assert.Equal(rounded, time);
        var logTime = new Weibull(Shape, 1).Draw([Shape, 1], new SequenceSource(probability));
        Assert.Equal(Math.Log(-Math.Log(1 - probability)) / Shape, logTime, 1e-10);
    }

    [Fact]
    public void TheWeibullScaleCanDependOnPredictors()
    {
        var model = new Model();
        var slope = model.Parameter("slope", new Normal(0, 1));
        var scale = Functions.Exp(slope * Expr.Constant([0, 1, 2]));
        var law = new Weibull(2, scale);
        model.Observe("life", law, [ValueRange.Exactly(1), ValueRange.Below(2), ValueRange.Above(3)]);
        var actual = Density.Evaluate(model, 0);
        Assert.Equal(Math.Log(2) - 1 + Math.Log(1 - Math.Exp(-4)) - 9 - (0.5 * Math.Log(2 * Math.PI)), actual[0], 1e-12);
        Assert.Equal(36 - (8 / (Math.Exp(4) - 1)), actual[1], 1e-12);
        var draws = model.SamplePrior(16, 33, Token);
        var means = model.PredictExpectedResponse(draws, Token)["life"];
        Assert.Equal(Math.Sqrt(Math.PI) / 2, means.Draws(0)[0], 1e-12);
        var selected = new Truncated(new Weibull(2, 1), 40, 41);
        model.Outcome("selected", selected, 1);
        var times = model.Simulate(draws, 34, Token)["selected"].Draws();
        Assert.All(times, value => Assert.InRange(value, 40, 41));
        Assert.True(times.Distinct().Count() > 1);
        var error = Assert.Throws<InvalidOperationException>(() => model.PredictExpectedResponse(draws, Token));
        Assert.Contains("selected", error.Message, StringComparison.Ordinal);
        Assert.Contains("Weibull", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AWeibullPriorAndAnIntervalHaveBothInputSlopes()
    {
        var model = new Model();
        var shape = model.FreeParameter("shape");
        var scale = model.FreeParameter("scale");
        var law = new Weibull(shape, scale);
        model.Parameter("time", law);
        model.Observe("range", law, [new ValueRange(1, 2)]);
        var actual = Density.Evaluate(model, 2, 1, 0);
        // H(1)=1 and H(2)=4. The interval probability is exp(-1) - exp(-4).
        Assert.Equal(Math.Log(2) - 1 + Math.Log(Math.Exp(-1) - Math.Exp(-4)), actual[0], 1e-12);
        Assert.Equal(0.5 + (4 * Math.Log(2) / (Math.Exp(3) - 1)), actual[1], 1e-12);
        Assert.Equal(2 - (6 / (Math.Exp(3) - 1)), actual[2], 1e-12);
        Assert.Equal(0, actual[3], 1e-12);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheTrueRateHasUniformRanksAfterCensoringAndSelection()
    {
        const uint Seed = 1689;
        var settings = CalibrationFixture.Short;
        var generator = new Model();
        var law = new Exponential(generator.Parameter("rate", new Gamma(2, 1)));
        generator.Outcome("time", law, 8);
        var prior = generator.SamplePrior(settings.Datasets, Seed, Token);
        var truth = prior["rate"].Draws();
        var data = generator.Simulate(prior, Seed + 1, Token)["time"];
        var times = Enumerable.Range(0, 8).Select(i => data.Draws(i)).ToArray();
        var ranks = new int[settings.Datasets][];
        var divergences = 0;
        for (var i = 0; i < ranks.Length; i++)
        {
            // Simulate entry independently of the truncation implementation. Exponential waiting times
            // after one unit of event-free time have the original distribution.
            var model = new Model();
            var rate = model.Parameter("rate", new Gamma(2, 1));
            var reports = times[..4].Select(row => row[i] >= 2 ? ValueRange.Above(2) : ValueRange.Exactly(row[i])).ToArray();
            model.Observe("time", new Exponential(rate), reports);
            model.Observe("late", new Truncated(new Exponential(rate), 1), times[4..].Select(row => 1 + row[i]).ToArray());
            var fit = model.Sample(new NutsOptions(((ulong)Seed << 32) | (uint)i)
            {
                Chains = 1,
                Warmup = settings.Warmup,
                Draws = 19 * settings.Thinning,
                MaxDegreeOfParallelism = 1,
            }, cancellationToken: Token);
            var draws = fit["rate"].Draws();
            var rank = 0;
            for (var j = settings.Thinning - 1; j < draws.Length; j += settings.Thinning)
            {
                rank += draws[j] < truth[i] ? 1 : 0;
            }

            ranks[i] = [rank];
            divergences += fit.Divergences;
        }

        var result = CalibrationFixture.Summarize("Limited times", ["rate"], settings, Seed, ranks, divergences);
        Assert.True(result.Passes, result.Report);
    }
}
