// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class SurvivalCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheObservedCurveAllowsForPeopleWhoLeftAndSimulatedCurvesHaveNone()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        ValueRange[] times =
        [
            ValueRange.Exactly(1), ValueRange.Above(2), ValueRange.Exactly(3), ValueRange.Above(4), ValueRange.Exactly(5),
        ];
        model.Observe("time", new Exponential(rate), times);
        model.Outcome("other", new Normal(0, 1), 2);
        var fit = model.Sample(new NutsOptions(20) { Chains = 2, Warmup = 60, Draws = 40 }, cancellationToken: Token);
        foreach (var source in new ParameterDraws[] { model.SamplePrior(50, 11, Token), fit })
        {
            var check = model.CheckSurvival(source, "time", 19, Token);
            Assert.Equal("time", check.Name);
            Assert.Equal([1, 3, 5], check.Observed.Times);
            Assert.Equal([5, 3, 1], check.Observed.AtRisk);
            Assert.Equal(8.0 / 15.0, check.Observed.SurvivalProbability(4), 1e-13);

            var reference = model.Simulate(source, 19, Token)["time"];
            Assert.Equal(19UL, check.Simulations.Seed);
            Assert.Same(source, check.Simulations.Source);
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    Assert.True(check.HasSimulation(chain, draw));
                    var curve = check.GetSimulated(chain, draw);
                    var row = Enumerable.Range(0, 5).Select(i => reference.ByChain(i)[chain][draw]).Order().ToArray();
                    Assert.Equal(row, curve.Times);
                    Assert.Equal([5, 4, 3, 2, 1], curve.AtRisk);
                    for (var i = 0; i < 5; i++)
                    {
                        Assert.Equal((4 - i) / 5.0, curve.Probabilities[i], 1e-15);
                    }
                }
            }
        }
    }

    [Fact]
    public void SimulatedCurvesAverageToTheSurvivalProbabilityOfTheModel()
    {
        // With the rate known, a simulated share past t is a mean of 40 independent draws with probability exp(-t / 10).
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        var times = Enumerable.Range(1, 40).Select(i => i % 4 == 0 ? ValueRange.Above(i) : ValueRange.Exactly(i)).ToArray();
        model.Observe("time", new Exponential(0.1), times);
        var check = model.CheckSurvival(model.SamplePrior(2000, 1787, Token), "time", 1788, Token);
        foreach (var time in new[] { 2.0, 7.0, 20.0 })
        {
            var expected = Math.Exp(-time / 10);
            var mean = Enumerable.Range(0, 2000).Average(draw => check.GetSimulated(0, draw).SurvivalProbability(time));
            Assert.Equal(expected, mean, 5 * Math.Sqrt(expected * (1 - expected) / (40 * 2000)));
        }
    }

    [Fact]
    public void ExactTimesNeedNoRanges()
    {
        var model = new Model();
        var scale = model.Parameter("scale", new LogNormal(0, 1));
        model.Observe("time", new Weibull(2, scale), [3.0, 1.0, 1.0, 2.0]);
        var check = model.Compile().CheckSurvival(model.SamplePrior(5, 1, Token), "time", 2, Token);
        Assert.Equal([1, 2, 3], check.Observed.Times);
        Assert.Equal([2, 1, 1], check.Observed.Events);
    }

    [Fact]
    public void DrawsWithoutWeightHaveNoCurve()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        model.Observe("time", new Exponential(rate), [ValueRange.Exactly(1), ValueRange.Above(2)]);
        var fit = model.Sample(new NutsOptions(20) { Chains = 1, Warmup = 60, Draws = 60 }, cancellationToken: Token);
        var weighted = fit.Reweight(row => row.Draw == 0 ? double.NegativeInfinity : 0, smooth: false, cancellationToken: Token);
        var check = model.CheckSurvival(weighted, "time", 3, Token);
        Assert.False(check.HasSimulation(0, 0));
        Assert.True(check.HasSimulation(0, 1));
        Assert.Throws<InvalidOperationException>(() => check.GetSimulated(0, 0));
        Assert.Equal(2, check.GetSimulated(0, 1).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => check.GetSimulated(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => check.GetSimulated(0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => check.HasSimulation(-1, 0));
    }

    [Fact]
    public void EventsBetweenTwoVisitsAreRefusedByName()
    {
        var between = Refusal(new Exponential(1), [ValueRange.Exactly(1), new ValueRange(0.5, 1.5)]);
        Assert.Contains("row 1 of 'time'", between, StringComparison.Ordinal);
        Assert.Contains("between 0.5 and 1.5", between, StringComparison.Ordinal);
        var before = Refusal(new Exponential(1), [ValueRange.Below(0.5)]);
        Assert.Contains("row 0 of 'time'", before, StringComparison.Ordinal);
        Assert.Contains("at or before 0.5", before, StringComparison.Ordinal);
    }

    [Fact]
    public void ResponsesThatAreNotTimesAreRefusedByName()
    {
        Assert.Contains("row 1 of 'time' is negative",
            Refusal(new Normal(0, 1), [ValueRange.Above(1), ValueRange.Exactly(-1)]), StringComparison.Ordinal);
        Assert.Contains("simulated a negative time for 'time'",
            Refusal(new Normal(0, 1), [ValueRange.Above(1), ValueRange.Exactly(1)]), StringComparison.Ordinal);

        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Observe("count", new Poisson(1.0), Axiotypic.Statistics.Modeling.Response.Poisson([1, 2]));
        model.Outcome("future", new Exponential(1), 2);
        var prior = model.SamplePrior(5, 1, Token);
        Assert.Contains("'count'", Assert.Throws<InvalidOperationException>(
            () => model.CheckSurvival(prior, "count", 2, Token)).Message, StringComparison.Ordinal);
        Assert.Contains("'future'", Assert.Throws<InvalidOperationException>(
            () => model.CheckSurvival(prior, "future", 2, Token)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LateEntryIsRefusedButACommonLimitIsNot()
    {
        var entry = Truncated.ByRow(new Exponential(1), lower: [0.5, 1]);
        Assert.Contains("limits of 'time' differ", Refusal(entry, [ValueRange.Exactly(2), ValueRange.Above(3)]),
            StringComparison.Ordinal);

        var model = Create(new Truncated(new Exponential(1), lower: 1), [ValueRange.Exactly(2), ValueRange.Above(3)]);
        var check = model.CheckSurvival(model.SamplePrior(20, 1, Token), "time", 2, Token);
        Assert.Equal(1.0, check.GetSimulated(0, 0).SurvivalProbability(0.999));
    }

    private static Model Create(RealDistribution distribution, ValueRange[] times)
    {
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Observe("time", distribution, times);
        return model;
    }

    private static string Refusal(RealDistribution distribution, ValueRange[] times)
    {
        var model = Create(distribution, times);
        var prior = model.SamplePrior(50, 1, Token);
        return Assert.Throws<InvalidOperationException>(() => model.CheckSurvival(prior, "time", 2, Token)).Message;
    }
}
