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

    // The ordinary sum gives the error for the first two distances, and the exact sum gives it for the others.
    public static MatrixTheoryData<double, int[], PopulationPrediction> SplitCells => new(
        [1e3, 1e6, 1e9, 1e14, 1e16, 1e18, 1e20, 1e100, 1e308], [[20], [19, 1], [13, 7], [3, 17], [6, 7, 7]],
        Enum.GetValues<PopulationPrediction>());

    [Theory]
    [MemberData(nameof(SplitCells))]
    public void SplittingACellDoesNotChangeTheStandardError(double far, int[] split, PopulationPrediction prediction)
    {
        // Each row determines one coefficient. The slope of t is zero, so every cell has a rate of 0.8, and the derivatives
        // for t cancel. That leaves 40 trials at a rate with a variance of 0.16 / 10.
        var unit = far > 1e150 ? 1e200 : 1; // A plan refuses a cell more than about 1e154 times outside the data.
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([unit, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
            [Cell(far, 20), .. split.Select(count => Cell(-far, count))], prediction);
        var trials = prediction == PopulationPrediction.ExpectedSuccesses ? 40 : 1;
        Assert.Equal(0.8 * trials, result.Estimate, 1e-9 * trials);
        Assert.Equal(Math.Sqrt(0.016) * trials, result.StandardError, 1e-9 * trials);

        static PopulationCell Cell(double t, int count) => new(Profile.Empty.With("t", t).With("z", 1d), count);
    }

    [Theory]
    [InlineData(PopulationPrediction.ExpectedSuccesses, 2)]
    [InlineData(PopulationPrediction.ExpectedSuccesses, 1, 1)]
    [InlineData(PopulationPrediction.ProbabilityPerTrial, 2)]
    [InlineData(PopulationPrediction.ProbabilityPerTrial, 1, 1)]
    public void TermsTooSmallForADoubleStillCancel(PopulationPrediction prediction, params int[] split)
    {
        // The slope of t is zero and the log odds are log(4) per unit of z, so at z = -160 the probability is 4^-160. The terms
        // for t are then a few times the smallest double. They cancel, but rounding each one can leave a difference that the
        // large error of the slope, near 1e300, would magnify. The derivatives for z remain.
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([1e-300, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
            [Cell(1.5e-227, 2), .. split.Select(count => Cell(-1.5e-227, count))], prediction);
        var successes = (prediction == PopulationPrediction.ExpectedSuccesses ? 4 : 1) * Math.ScaleB(1, -320);
        Assert.Equal(1, result.Estimate / successes, 1e-7);
        Assert.Equal(1, result.StandardError / (successes * 160 * Math.Sqrt(1 / 1.6)), 1e-7);

        static PopulationCell Cell(double t, int count) => new(Profile.Empty.With("t", t).With("z", -160d), count);
    }

    [Theory]
    [InlineData(2_000_000_000)]
    [InlineData(1_000_000_000, 1_000_000_000)]
    public void ATermKeepsItsDigitsWhenAnIntermediateProductIsSubnormal(params int[] split)
    {
        // Every cell has a rate of 0.5, and the slope of t has a variance of 0.4 / 1e-600. Half of an odd multiple of
        // the smallest double loses a bit, which is a relative error of 1e-7 here. The trials of the single cell
        // then make its term normal again, so the term alone does not show the loss.
        const double t = 10_000_001 * double.Epsilon;
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([1e-300, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
            [.. split.Select(count => new PopulationCell(Profile.Empty.With("t", t).With("z", 0d), count))]);
        Assert.Equal(1, result.StandardError / (t / 1e-300 * 500_000_000 * Math.Sqrt(0.4)), 1e-9);
    }

    [Fact]
    public void TheRoundingErrorsOfManyDistantCellsDoNotAddUp()
    {
        // The slope is zero and has a variance of 0.4 / 0.3^2, so every cell has a rate of 0.5. The groups at 3e5 and -3e5 have
        // the same number of trials and cancel, which leaves one trial at t = 7000. These terms are just small enough for the
        // ordinary sum. Without compensation, its relative error is about 7e-9.
        const double far = 3e5;
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([0.3, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
        [
            .. Enumerable.Repeat(Cell(far, 7), 1000),
            .. Enumerable.Range(0, 1000).Select(i => Cell(-far, i % 2 == 0 ? 13 : 1)),
            Cell(7000, 1),
        ], PopulationPrediction.ProbabilityPerTrial);
        var error = 7000 * 0.25 * Math.Sqrt(0.4) / 0.3 / 14001;
        Assert.Equal(1, result.StandardError / error, 1e-9);

        static PopulationCell Cell(double t, int count) => new(Profile.Empty.With("t", t).With("z", 0d), count);
    }

    [Fact]
    public void UnlikelyOutcomesFarFromTheDataCancel()
    {
        // The log odds are 0 for t and log(4) per unit of z, with variances of 0.4 and 1 / 1.6. At z = -520 the probability is
        // 4^-520, which is too small for the ordinary sum. The derivatives for t cancel, which leaves those for z.
        DataFrame frame =
        [
            Series.Create(["a", "b"], name: "cell"),
            Series.Create([1d, 0d], name: "t"),
            Series.Create([0d, 1d], name: "z"),
            Series.Create([5, 8], name: "successes"),
            Series.Create([10, 10], name: "trials"),
        ];
        var result = Estimate(Formula.Continuous<double>("t") + Formula.Continuous<double>("z"), frame, ["t", "z"],
            [Cell(1e20, 1_000_000_000), Cell(-1e20, 300_000_001), Cell(-1e20, 699_999_999)]);
        var successes = 2e9 * Math.ScaleB(1, -1040);
        Assert.Equal(1, result.Estimate / successes, 1e-7);
        Assert.Equal(1, result.StandardError / (successes * 520 * Math.Sqrt(1 / 1.6)), 1e-7);

        static PopulationCell Cell(double t, int count) => new(Profile.Empty.With("t", t).With("z", -520d), count);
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

    private static PopulationEstimate Estimate(TermSet formula, DataFrame frame, string[] predictors, PopulationCell[] cells,
        PopulationPrediction prediction = PopulationPrediction.ExpectedSuccesses)
    {
        var target = PopulationTarget.Create("visits", "Census 2025", "visit", prediction, cells).AllowExtrapolation();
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
