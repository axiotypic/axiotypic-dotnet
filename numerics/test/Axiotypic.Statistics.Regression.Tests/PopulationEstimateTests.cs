// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

public sealed class PopulationEstimateTests
{
    [Theory]
    [InlineData(PopulationPrediction.ProbabilityPerTrial, 0.65, 0.1)]
    [InlineData(PopulationPrediction.ExpectedSuccesses, 2.6, 0.4)]
    public void TheDeltaMethodUsesTheJointCovariance(PopulationPrediction prediction, double expected, double error)
    {
        var population = Bind(prediction);
        var fit = GeneralizedLinearModel.FitBinomial(population.Specification, 50, 1e-10).GetFitOrThrow();
        var result = fit.EstimatePopulation(population);

        // In this saturated model the two sample proportions are independent. Each has variance 0.16 / 10.
        // With treatment coding the intercept and slope are correlated. The same calculation in coefficient
        // coordinates must still give 0.016 * (1 + 9) / 16 = 0.01 for the variance of the weighted rate.
        Assert.Equal(expected, result.Estimate, 1e-9);
        Assert.Equal(error, result.StandardError, 1e-7);

        // A second study reverses the rows and has four times as many B trials, with the same success rates.
        var other = Bind(prediction, replication: true);
        population.RequireSameTarget(other);
        Assert.Throws<ArgumentException>(() => fit.EstimatePopulation(other));
        var second = GeneralizedLinearModel.FitBinomial(other.Specification, 50, 1e-10).GetFitOrThrow().EstimatePopulation(other);
        Assert.Equal(expected, second.Estimate, 1e-9);
        Assert.Equal(error * Math.Sqrt((1 + 9.0 / 4) / 10), second.StandardError, 1e-7);
    }

    [Theory]
    [InlineData(40, 1, PopulationPrediction.ExpectedSuccesses)]
    [InlineData(-680, 1_000_000_000, PopulationPrediction.ExpectedSuccesses)]
    [InlineData(680, 1, PopulationPrediction.ExpectedSuccesses)]
    [InlineData(680, 1_000_000_000, PopulationPrediction.ProbabilityPerTrial)]
    [InlineData(680, 1_000_000_000, PopulationPrediction.ProbabilityPerTrial, 0.001)]
    [InlineData(680, 1, PopulationPrediction.ProbabilityPerTrial, 1, 256)]
    [InlineData(-676, 1, PopulationPrediction.ProbabilityPerTrial, 0.001, 256)]
    public void TheLessLikelyOutcomeStillDeterminesTheStandardError(int x, int trials, PopulationPrediction prediction,
        double unit = 1, int cells = 1)
    {
        // Changing units or dividing the same population among identical cells cannot change a rate or its error.
        var cell = new PopulationCell(Profile.Empty.With("x", x * unit), trials);
        var target = PopulationTarget.Create("visits", "Census 2025", "visit", prediction,
            [.. Enumerable.Repeat(cell, cells)]).AllowExtrapolation();
        var formula = Formula.Binomial("successes", "trials").On(Formula.Intercept + Formula.Continuous<double>("x"));
        var plan = AnalysisPlan.Create("visits", formula).WithUnit("x", "1")
            .WithSample(SampleRule.RequireComplete("cell")).WithPopulation(target);
        DataFrame rows =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([0d, unit], name: "x"),
            Series.Create([2, 3], name: "successes"),
            Series.Create([4, 4], name: "trials"),
        ];
        var data = StudyData.FromFrame("study", "v1", rows).WithUnit("x", "1");
        var population = plan.Bind(data, RunRequest.Original(1)).Population!;
        var fit = GeneralizedLinearModel.FitBinomial(population.Specification).GetFitOrThrow();
        var result = fit.EstimatePopulation(population);

        // The two independent log odds are 0 and log(3), with variances 1 and 4/3. At x the log odds
        // are (1-x) times the first plus x times the second. The smaller probability rounds away from the
        // larger one, or even to zero itself. The derivative with respect to the slope can still be nonzero.
        var half = Math.Pow(3, -Math.Abs(x) / 2.0);
        var weight = prediction == PopulationPrediction.ExpectedSuccesses ? (double)trials * cells : 1;
        var expected = x < 0 ? weight * half * half : weight;
        var error = weight * half * Math.Sqrt((1 - x) * (1 - x) + 4.0 / 3 * x * x) * half;
        Assert.Equal(expected, result.Estimate, Math.Max(2 * double.Epsilon, expected * 1e-7));
        Assert.Equal(error, result.StandardError, Math.Max(2 * double.Epsilon, error * 1e-7));
    }

    [Theory]
    [InlineData(PopulationGroup.NewGroup)]
    [InlineData(PopulationGroup.AverageOverGroups)]
    public void AFixedFitCannotSupplyFreshIntercepts(PopulationGroup group)
    {
        var population = Bind(PopulationPrediction.ProbabilityPerTrial, group: group);
        var fit = GeneralizedLinearModel.FitBinomial(population.Specification).GetFitOrThrow();
        Assert.Throws<NotSupportedException>(() => fit.EstimatePopulation(population));
    }

    private static BoundPopulation Bind(PopulationPrediction prediction, bool replication = false, PopulationGroup group = PopulationGroup.Fitted)
    {
        var predictor = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B"]);
        var target = PopulationTarget.Create("rate", "Census 2025", "visit", prediction,
            new PopulationCell(Profile.Empty.With("group", "A"), 1), new PopulationCell(Profile.Empty.With("group", "B"), 3, group));
        var plan = AnalysisPlan.Create("visits", Formula.Binomial("successes", "trials").On(Formula.Intercept + predictor))
            .WithSample(SampleRule.RequireComplete("cell")).WithPopulation(target);
        var a = new ReplicationStudy.Cell("a", "A", 12, 2, 10);
        var b = new ReplicationStudy.Cell("b", "B", 12, 8, 10);
        ReplicationStudy.Cell[] rows = replication ? [b with { Trials = 40, Successes = 32 }, a] : [a, b];
        var data = ReplicationStudy.Data(rows, replication ? "replication" : "original", unit: null);
        return plan.Bind(data, RunRequest.Original(1)).Population!;
    }
}
