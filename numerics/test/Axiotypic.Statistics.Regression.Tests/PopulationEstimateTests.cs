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
    [InlineData(-324, 1_000_000_000, PopulationPrediction.ExpectedSuccesses, 5e305)]
    [InlineData(324, 1_000_000_000, PopulationPrediction.ExpectedSuccesses, 5e305)]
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
    [InlineData(1, 1)]
    [InlineData(1e307, 1)]
    [InlineData(1e308, 1)]
    [InlineData(-1e308, 1)]
    [InlineData(1, 40)]
    [InlineData(1e307, 40)]
    [InlineData(1e308, 40)]
    public void TheUnitsOfAPredictorDoNotChangeTheStandardError(double high, int cells)
    {
        // At 1e307 the slope of each cell fits in a double but the sum over 40 cells does not.
        double[] rows = [0, high];
        var formula = Formula.Intercept + Formula.Continuous<double>("t");
        var same = Estimate(formula, rows, [2, 8], [.. Enumerable.Repeat(high, cells)], 20);

        // The model fits both rows exactly. The second has a rate of 0.8 with a variance of 0.16 / 10.
        Assert.Equal(16.0 * cells, same.Estimate, 1e-7 * cells);
        Assert.Equal(20 * cells * Math.Sqrt(0.016), same.StandardError, 1e-7 * cells);

        // The first row has a rate of 0.2 and the same variance. The two sample proportions are independent.
        var both = Estimate(formula, rows, [2, 8], [0, .. Enumerable.Repeat(high, cells)], 20);
        Assert.Equal(4 + 16.0 * cells, both.Estimate, 1e-7 * cells);
        Assert.Equal(20 * Math.Sqrt(0.016 * (1 + (double)cells * cells)), both.StandardError, 1e-7 * cells);
    }

    [Fact]
    public void AnExtremeCellNeedNotOverflowTheStandardError()
    {
        // Without an intercept, equal counts at u and -u give a slope of zero with variance 1 / (20 * 0.25 * u^2). The rate
        // at t is 0.5, and its derivative is t / 4. Ten trials at 1e308 give a derivative of 2.5e308, which is too large
        // for a double. Multiplied by the error of the slope, it fits.
        const double unit = 1e200;
        var formula = Formula.Continuous<double>("t");
        var result = Estimate(formula, [unit, -unit], [5, 5], [1e308], 10);
        Assert.Equal(5, result.Estimate, 1e-9);
        Assert.Equal(1, result.StandardError / 1e108 / (2.5 * Math.Sqrt(0.2)), 1e-9);

        // Cells on opposite sides of zero cancel, even if the sum for one side is too large.
        result = Estimate(formula, [unit, -unit], [5, 5], [1e308, 1e308, -1e308, -1e308, 4 * unit], 10);
        Assert.Equal(25, result.Estimate, 1e-9);
        Assert.Equal(10 * Math.Sqrt(0.2), result.StandardError, 1e-9);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(19, 1)]
    [InlineData(13, 7)]
    [InlineData(3, 17)]
    [InlineData(6, 7, 7)]
    public void SplittingACellDoesNotChangeTheStandardError(params int[] trials)
    {
        // Each row determines one coefficient. The slope of t is zero, so every cell has a rate of 0.8, and the derivatives
        // for t cancel. That leaves 40 trials at a rate with a variance of 0.16 / 10.
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([1e200, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
            [Cell(1e308, 20), .. trials.Select(count => Cell(-1e308, count))]);
        Assert.Equal(32, result.Estimate, 1e-7);
        Assert.Equal(40 * Math.Sqrt(0.016), result.StandardError, 1e-7);

        static PopulationCell Cell(double t, int count) => new(Profile.Empty.With("t", t).With("z", 1d), count);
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

    private static PopulationEstimate Estimate(TermSet formula, double[] rows, int[] successes, double[] cells, int trials)
    {
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create(rows, name: "t"),
            Series.Create(successes, name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        return Estimate(formula, frame, ["t"],
            [.. cells.Select(t => new PopulationCell(Profile.Empty.With("t", t), trials))]);
    }

    private static PopulationEstimate Estimate(TermSet formula, DataFrame frame, string[] predictors, PopulationCell[] cells)
    {
        var target = PopulationTarget.Create("visits", "Census 2025", "visit", PopulationPrediction.ExpectedSuccesses, cells)
            .AllowExtrapolation();
        var plan = AnalysisPlan.Create("visits", Formula.Binomial("successes", "trials").On(formula))
            .WithSample(SampleRule.RequireComplete("cell")).WithPopulation(target);
        var data = StudyData.FromFrame("study", "v1", frame);
        foreach (var predictor in predictors)
        {
            plan = plan.WithUnit(predictor, "1");
            data = data.WithUnit(predictor, "1");
        }

        var population = plan.Bind(data, RunRequest.Original(1)).Population!;
        return GeneralizedLinearModel.FitBinomial(population.Specification, 50, 1e-10).GetFitOrThrow()
            .EstimatePopulation(population);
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
