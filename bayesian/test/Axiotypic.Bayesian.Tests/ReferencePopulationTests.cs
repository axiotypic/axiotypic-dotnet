// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Samples;
using Axiotypic.Numerics.Integration;

namespace Axiotypic.Bayesian;

/// <summary>Checks the population averages of the C# QuickStart. The F# tests check the F# version.</summary>
public sealed class ReferencePopulationTests
{
    // The draws have rates (0.2, 0.8) and (0.8, 0.2), with weights 3 and 1. The expected values are worked by hand.
    // For counts 1 and 3, (0.2 + 3 * 0.8) / 4 = 0.65, (0.8 + 3 * 0.2) / 4 = 0.35 and (3 * 0.65 + 0.35) / 4 = 0.575.
    [Theory]
    [InlineData(1, 3, 0.65, 0.35, 0.575)]
    [InlineData(3, 1, 0.35, 0.65, 0.425)]
    [InlineData(1, 1, 0.5, 0.5, 0.5)]
    [InlineData(0, 7, 0.8, 0.2, 0.65)]
    [InlineData(int.MaxValue, int.MaxValue, 0.5, 0.5, 0.5)]
    public void CellCountsWeightWithinADrawAndDrawWeightsAcross(int a, int b, double first, double second, double mean)
    {
        var draws = ReferencePopulation.TwoDraws([(0, a), (1, b)]);

        Assert.Equal([0.75, 0.25], draws.Weights(), (x, y) => Math.Abs(x - y) < 1e-12);
        Assert.Equal([first, second], draws["average"].Draws(), (x, y) => Math.Abs(x - y) < 1e-12);
        Assert.Equal(mean, draws["average"].Summary().Mean, 1e-12);
    }

    [Fact]
    public void ANegativeNumberIsRefused()
    {
        var counts = Assert.Throws<ArgumentOutOfRangeException>(() => ReferencePopulation.TwoDraws([(0, 5), (1, -1)]));
        var group = Assert.Throws<ArgumentOutOfRangeException>(() => ReferencePopulation.TwoDraws([(-1, 5)]));

        Assert.Equal("population", counts.ParamName);
        Assert.Equal("population", group.ParamName);
    }

    [Fact]
    public void APopulationWithNoTrialsIsRefused()
    {
        Assert.Equal("population", Assert.Throws<ArgumentException>(() => ReferencePopulation.TwoDraws([(0, 0), (1, 0)])).ParamName);
        Assert.Equal("population", Assert.Throws<ArgumentException>(() => ReferencePopulation.TwoDraws([])).ParamName);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    public void AGroupThatWasNotFittedNeedsARate(int trials)
    {
        var refused = Assert.Throws<ArgumentException>(() => ReferencePopulation.TwoDraws([(0, 1), (2, trials)]));

        Assert.Equal("population", refused.ParamName);
        Assert.Contains("did not fit group 2", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnfittedCellsNeedOneExplicitRatePerDraw()
    {
        var fitted = Expr.Constant([0.2, 0.8]);
        var ambiguous = Expr.Constant([0.1, 0.9]);
        Assert.Throws<ArgumentException>("newGroupRate", () =>
            ReferencePopulation.RatePerTrial(fitted, [(2, 10), (3, 20)], ambiguous));
    }

    [Fact]
    public void ANewGroupUsesTheIntegratedOrSharedRateFromTheSameDraw()
    {
        var model = new Model();
        model.Deterministic("average", 1);
        model.Deterministic("spread", 1);
        var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", 2));
        model.Deterministic("rate", Functions.Logistic(1 + deviation));
        var prior = model.SamplePrior(50, 173, TestContext.Current.CancellationToken);
        var prediction = GroupPrediction.Predict(prior);
        var next = prediction.BeginUpdate();
        var rate = ReferencePopulation.RatePerTrial(next.Fitted("rate"), [(1, 20), (2, 50), (3, 10)], next.Fitted("populationRate"));
        next.Deterministic("average", rate);
        var shared = ReferencePopulation.RatePerTrial(next.Fitted("rate"), [(1, 20), (2, 60)], next.Fitted("newRate"));
        next.Deterministic("shared", shared);
        var result = next.Update(cancellationToken: TestContext.Current.CancellationToken);
        var averages = result["average"].Draws();
        var oneGroup = result["shared"].Draws();

        // Groups 2 and 3 are new. Integrate over their deviation with a separate rule on the whole real line.
        var integral = Integrate.GaussKronrod(z => Logistic(1 + z) * Math.Exp(-0.5 * z * z) / Math.Sqrt(2 * Math.PI),
            double.NegativeInfinity, double.PositiveInfinity);
        Assert.True(integral.Converged);
        var deviations = prior["deviation"].Draws(1);
        var fresh = prediction["newDeviation"].Draws();
        for (var i = 0; i < averages.Length; i++)
        {
            var fitted = 20 * Logistic(1 + deviations[i]);
            Assert.Equal((fitted + (60 * integral.Value)) / 80, averages[i], 1e-10);
            Assert.Equal((fitted + (60 * Logistic(1 + fresh[i]))) / 80, oneGroup[i], 1e-12);
        }

        // Setting the deviation to zero instead would be wrong by 0.034 for a new group.
        Assert.True(Logistic(1) - integral.Value > 0.03);
    }

    [Fact]
    public void EachAverageIsTheAverageOfTheRatesOfItsTrials()
    {
        // The study and the plan of QuickStart. These rules hold for any draws, so prior draws will do.
        int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
        (int Group, int Trials)[] study = [.. trials.Index()];
        (int Group, int Trials)[] plan = [(2, 60), (4, 40), (8, 100)];
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 1.5));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", trials.Length));
        model.Deterministic("rate", Functions.Logistic(average + (spread * deviation)));
        var prediction = GroupPrediction.Predict(model.SamplePrior(1000, 173, TestContext.Current.CancellationToken));
        var next = prediction.BeginUpdate();
        var fitted = next.Fitted("rate");
        next.Deterministic("studyRate", ReferencePopulation.RatePerTrial(fitted, study));
        var planRate = ReferencePopulation.RatePerTrial(fitted, plan, next.Fitted("populationRate"));
        next.Deterministic("planRate", planRate);
        next.Deterministic("planCount", 200 * planRate);
        var shared = ReferencePopulation.RatePerTrial(fitted, plan, next.Fitted("newRate"));
        next.Deterministic("oneGroupRate", shared);
        next.Deterministic("oneGroupCount", 200 * shared);
        var result = next.Update(cancellationToken: TestContext.Current.CancellationToken);

        var rates = prediction["rate"].Summaries();
        Assert.Equal(trials.Select((n, group) => n / 296.0 * rates[group].Mean).Sum(), result["studyRate"].Summary().Mean, 1e-12);
        var planned = (0.3 * rates[2].Mean) + (0.2 * rates[4].Mean);
        Assert.Equal(planned + (0.5 * prediction["populationRate"].Summary().Mean), result["planRate"].Summary().Mean, 1e-12);
        Assert.Equal(planned + (0.5 * prediction["newRate"].Summary().Mean), result["oneGroupRate"].Summary().Mean, 1e-12);
        foreach (var name in new[] { "plan", "oneGroup" })
        {
            var rate = result[name + "Rate"].Summary();
            var count = result[name + "Count"].Summary();
            Assert.Equal(200 * rate.Mean, count.Mean, 1e-10);
            Assert.Equal(200 * rate.StandardDeviation, count.StandardDeviation, 1e-10);
            Assert.Equal(200 * rate.Lower, count.Lower, 1e-10);
            Assert.Equal(200 * rate.Upper, count.Upper, 1e-10);
        }
    }

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));
}
