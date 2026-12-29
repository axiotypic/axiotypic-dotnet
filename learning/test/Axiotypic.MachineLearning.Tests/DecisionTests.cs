// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class DecisionTests
{
    private static readonly double[] s_labels = [0, 0, 1, 1];
    private static readonly double[] s_probabilities = [0.1, 0.4, 0.35, 0.8];

    [Theory]
    [InlineData(0.5, true, 1, 0, 2, 1, 2.0 / 3, 4)]
    [InlineData(0.35, true, 2, 1, 1, 0, 4.0 / 5, 1)]
    [InlineData(0.35, false, 1, 1, 1, 1, 0.5, 5)]
    public void TheTieChangesOneDecisionAndItsCost(double threshold, bool tieIsPositive, int hits, int alarms,
        int correctNegatives, int misses, double f1, int cost)
    {
        var rule = new LabelRule(threshold: threshold, tieIsPositive: tieIsPositive);
        var table = Metrics.DecisionsFromProbabilities(s_labels, s_probabilities, rule);
        Assert.Equal((hits, alarms, correctNegatives, misses),
            (table.TruePositives, table.FalsePositives, table.TrueNegatives, table.FalseNegatives));
        Assert.Equal(f1, table.F1);
        Assert.Equal(cost, table.TotalCost(falsePositiveCost: 1, falseNegativeCost: 4));
        Assert.Equal(cost / 4.0, table.MeanCost(falsePositiveCost: 1, falseNegativeCost: 4));
    }

    [Fact]
    public void TheEventCanBeZeroAndTheOtherLabelCanBeSeven()
    {
        double[] labels = [7, 7, 0, 0];
        double[] predicted = [7, 0, 0, 0];
        var rule = new LabelRule(positiveLabel: 0, negativeLabel: 7, threshold: 0.35);
        var direct = Metrics.DecisionsFromLabels(labels, predicted, rule);
        var fromScores = Metrics.DecisionsFromProbabilities(labels, s_probabilities, rule);
        foreach (var table in new[] { direct, fromScores })
        {
            Assert.Equal((2, 1, 1, 0),
                (table.TruePositives, table.FalsePositives, table.TrueNegatives, table.FalseNegatives));
            Assert.Equal(4, table.RowCount);
            Assert.Equal(4, table.TotalWeight);
            Assert.Equal(0.75, table.Accuracy);
            Assert.Equal(1, table.Sensitivity);
            Assert.Equal(1, table.Recall);
            Assert.Equal(0.5, table.Specificity);
            Assert.Equal(2.0 / 3, table.Precision);
            Assert.Equal(0.75, table.BalancedAccuracy);
            Assert.Equal(0.8, table.F1);
        }
    }

    [Fact]
    public void AZeroDenominatorAffectsOnlyTheRatesThatUseIt()
    {
        var rule = new LabelRule();
        var none = Metrics.DecisionsFromLabels(s_labels, [0, 0, 0, 0], rule);
        Assert.True(double.IsNaN(none.Precision));
        Assert.Equal(0, none.Sensitivity);
        Assert.Equal(0, none.F1);
        Assert.Equal(0.5, none.BalancedAccuracy);

        var negatives = Metrics.DecisionsFromLabels([0, 0], [0, 0], rule);
        Assert.True(double.IsNaN(negatives.Recall));
        Assert.True(double.IsNaN(negatives.BalancedAccuracy));
        Assert.True(double.IsNaN(negatives.F1));
        Assert.Equal(1, negatives.Specificity);
        Assert.Equal(1, negatives.Accuracy);

        var positives = Metrics.DecisionsFromProbabilities([1, 0], [1, 0], rule, [0.25, 0]);
        Assert.True(double.IsNaN(positives.Specificity));
        Assert.True(double.IsNaN(positives.BalancedAccuracy));
        Assert.Equal(1, positives.TrueNegatives);
        Assert.Equal(0, positives.TrueNegativeWeight);
        Assert.Equal(1, positives.F1);
    }

    [Fact]
    public void IntegerWeightsGiveTheRatesAndCostsOfRepeatedRows()
    {
        var rule = new LabelRule();
        double[] weights = [2, 3, 4, 5, 0];
        double[] labels = [0, 0, 1, 1, 1];
        var direct = Metrics.DecisionsFromLabels(labels, [0, 1, 0, 1, 0], rule, weights);
        var fromScores = Metrics.DecisionsFromProbabilities(labels, [0.1, 0.5, 0.3, 0.9, 0], rule, weights);
        var repeated = Metrics.DecisionsFromLabels(
            [0, 0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1, 1],
            [0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 1, 1, 1, 1], rule);
        foreach (var table in new[] { direct, fromScores })
        {
            Assert.Equal(5, table.RowCount);
            Assert.Equal(2, table.FalseNegatives);
            Assert.Equal(14, table.TotalWeight);
            Assert.Equal((5.0, 3.0, 2.0, 4.0),
                (table.TruePositiveWeight, table.FalsePositiveWeight, table.TrueNegativeWeight, table.FalseNegativeWeight));
            Assert.Equal(repeated.Accuracy, table.Accuracy);
            Assert.Equal(repeated.Recall, table.Recall);
            Assert.Equal(repeated.Precision, table.Precision);
            Assert.Equal(repeated.Specificity, table.Specificity);
            Assert.Equal(repeated.BalancedAccuracy, table.BalancedAccuracy);
            Assert.Equal(repeated.F1, table.F1);
            Assert.Equal(19, table.TotalCost(1, 4));
            Assert.Equal(19.0 / 14, table.MeanCost(1, 4));
            Assert.Equal(repeated.MeanCost(1, 4), table.MeanCost(1, 4));
        }
    }

    [Fact]
    public void AnOverflowingTotalDoesNotEraseARareEventOrOverflowTheMean()
    {
        var rule = new LabelRule();
        const double large = double.MaxValue;
        const double tiny = double.Epsilon;
        var table = Metrics.DecisionsFromLabels([0, 0, 1, 1], [1, 1, 0, 1], rule, [large, large, tiny, tiny]);
        Assert.Equal(double.PositiveInfinity, table.FalsePositiveWeight);
        Assert.Equal(0.5, table.Sensitivity);
        Assert.Equal(0.25, table.BalancedAccuracy);
        Assert.Equal(tiny, table.TotalCost(0, 1));
        Assert.Equal(double.PositiveInfinity, table.TotalCost(large, 0));
        Assert.Equal(large, table.MeanCost(large, 0));

        var extremes = Metrics.DecisionsFromLabels([0, 1], [0, 0], rule, [large, tiny]);
        Assert.Equal(tiny, extremes.MeanCost(0, large));
        var equal = Metrics.DecisionsFromLabels(s_labels, [0, 1, 0, 1], rule, [large, large, large, large]);
        Assert.Equal(0.5, equal.Accuracy);
        Assert.Equal(0.5, equal.F1);
        Assert.Equal(1.25, equal.MeanCost(1, 4));
    }

    [Fact]
    public void EachRowKeepsItsWeightNextToAMuchLargerOne()
    {
        const double large = 9007199254740992; // At 2^53 the next double is two units away.
        var rule = new LabelRule();
        var table = Metrics.DecisionsFromLabels([0, 0, 0], [1, 1, 1], rule, [large, 1, 1]);
        Assert.Equal(large + 2, table.FalsePositiveWeight);
        Assert.Equal(large + 2, table.TotalCost(1, 0));
        Assert.Equal(1, table.MeanCost(1, 0));
    }

    [Fact]
    public void EqualBalancedAccuraciesKeepTheFirstPlan()
    {
        // The columns give log odds for two plans. Of two events and six negatives, the first
        // detects one event and rejects two negatives. The second detects none and rejects five.
        double[] labels = [1, 1, 0, 0, 0, 0, 0, 0];
        var features = Tensor.Create(new double[]
        {
             1, -1,
            -1, -1,
            -1, -1,
            -1, -1,
             1, -1,
             1, -1,
             1, -1,
             1,  1,
        }, [8, 2]);
        var scores = new ValidationScores(ValidationScore.BalancedAccuracy(new LabelRule()));
        var result = Validation.SelectBest(scores, [new ColumnPlan(0), new ColumnPlan(1)], features, labels,
            Splits.FromAssignments([0, 1, 0, 1, 0, 1, 0, 1]), cancellationToken: TestContext.Current.CancellationToken);

        // (1/2 + 2/6) / 2 and (0/2 + 5/6) / 2 are both 5/12.
        Assert.Equal(0, result.BestIndex);
        Assert.All(result.Scores, score => Assert.Equal(5.0 / 12, score.PooledScore));
    }

    [Fact]
    public void RepeatedFractionalWeightsAccumulateWithoutAllocating()
    {
        var cell = new ConfusionMatrix.Cell();
        var before = AllocationCounter.Start();
        for (var i = 0; i < 1_000_000; i++)
        {
            cell.Add(0.1);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(100_000, cell.Weight.GetSum());
    }

    [Fact]
    public void AThirdWeightScaleCanBreakAHalfwayTie()
    {
        const double large = 9007199254740992;
        // Adding one puts the total halfway between large and large + 2. Even the smallest
        // positive weight then changes the correctly rounded sum.
        var table = Metrics.DecisionsFromLabels([0, 0, 0], [1, 1, 1], new LabelRule(), [large, 1, double.Epsilon]);
        Assert.Equal(large + 2, table.FalsePositiveWeight);
    }

    [Fact]
    public void AThresholdAtEitherEndpointCanIncludeOrExcludeItsTies()
    {
        double[] probabilities = [0, 0, 1, 1];
        var all = Metrics.DecisionsFromProbabilities(s_labels, probabilities, new LabelRule(threshold: 0));
        var none = Metrics.DecisionsFromProbabilities(s_labels, probabilities, new LabelRule(threshold: 1, tieIsPositive: false));
        Assert.Equal((2, 2), (all.TruePositives, all.FalsePositives));
        Assert.Equal((2, 2), (none.TrueNegatives, none.FalseNegatives));
        Assert.Equal(1, Metrics.DecisionsFromProbabilities(s_labels, probabilities,
            new LabelRule(threshold: 0, tieIsPositive: false)).Accuracy);
        Assert.Equal(1, Metrics.DecisionsFromProbabilities(s_labels, probabilities, new LabelRule(threshold: 1)).Accuracy);
    }

    [Fact]
    public void InvalidInputsAreRejectedEvenOnRowsWithZeroWeight()
    {
        var rule = new LabelRule();
        Assert.Throws<ArgumentNullException>("rule", () => Metrics.DecisionsFromLabels([0], [0], null!));
        Assert.Throws<ArgumentException>("labels", () => Metrics.DecisionsFromLabels([], [], rule));
        Assert.Throws<ArgumentException>("predictedLabels", () => Metrics.DecisionsFromLabels([1], [], rule));
        Assert.Throws<ArgumentException>("probabilities", () => Metrics.DecisionsFromProbabilities([1], [], rule));
        Assert.Throws<ArgumentException>("labels", () => Metrics.DecisionsFromProbabilities([0, 2], [0, 1], rule, [1, 0]));
        Assert.Throws<ArgumentException>("predictedLabels", () =>
            Metrics.DecisionsFromLabels([0, 1], [0, double.NaN], rule, [1, 0]));
        Assert.Throws<ArgumentException>("weights", () => Metrics.DecisionsFromLabels([1], [1], rule, []));
        Assert.Throws<ArgumentException>("weights", () => Metrics.DecisionsFromProbabilities([1], [1], rule, [0]));
        var table = Metrics.DecisionsFromLabels([0], [0], rule);
        Assert.Equal(0, table.MeanCost(0, 0));
        foreach (var invalid in new[] { -0.1, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentException>("weights", () => Metrics.DecisionsFromLabels([1], [0], rule, [invalid]));
            Assert.Throws<ArgumentOutOfRangeException>("falseNegativeCost", () => table.TotalCost(0, invalid));
            Assert.Throws<ArgumentOutOfRangeException>("falsePositiveCost", () => table.MeanCost(invalid, 0));
            Assert.Throws<ArgumentOutOfRangeException>("falseNegativeCost", () => ValidationScore.MeanCost(rule, 1, invalid));
            Assert.Throws<ArgumentOutOfRangeException>("falsePositiveCost", () => ValidationScore.TotalCost(rule, invalid, 1));
        }

        foreach (var invalid in new[] { -0.1, 1.1, double.NaN, double.PositiveInfinity })
        {
            var failure = Assert.Throws<ArgumentException>("probabilities", () =>
                Metrics.DecisionsFromProbabilities([0, 1], [0, invalid], rule, [1, 0]));
            Assert.Contains("row 1", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TwoRulesScoreTheSameProbabilitiesWithoutChangingLogLoss()
    {
        var rule = new LabelRule(0, 7);
        var strict = new LabelRule(0, 7, tieIsPositive: false);
        var plan = Classifiers.PositiveShare(rule);
        double[] labels = [7, 0, 7, 0, 7, 0, 7, 0];
        var x = Tensor.Create(new double[8], [8, 1]);
        var split = Splits.KFold(2, shuffle: false);
        var options = new FitOptions { Seed = 19, MaxDegreeOfParallelism = 2 };
        var token = TestContext.Current.CancellationToken;
        var onlyLoss = Validation.CrossValidate(new ValidationScores(ValidationScore.LogLoss), plan, x, labels,
            split, options, token);
        var scores = new ValidationScores(ValidationScore.F1(rule), ValidationScore.F1(strict, "strict"),
            ValidationScore.LogLoss, ValidationScore.Precision(strict), ValidationScore.BalancedAccuracy(rule),
            ValidationScore.Accuracy(rule), ValidationScore.Sensitivity(rule), ValidationScore.Specificity(rule),
            ValidationScore.TotalCost(strict, 1, 4), ValidationScore.MeanCost(rule, 1, 4))
        {
            IncludeTrainingScores = true,
        };
        Assert.Equal(BestScore.Largest, scores.Primary.Best);
        Assert.Equal(BestScore.Smallest, scores.All[^1].Best);
        Assert.Equal(rule, scores.Primary.DecisionRule);
        Assert.Null(ValidationScore.LogLoss.DecisionRule);
        var result = Validation.CrossValidate(scores, plan, x, labels, split, options, token);
        Assert.Equal(onlyLoss.Predictions, result.Predictions);
        Assert.Equal(onlyLoss.PooledScore, result.Metrics[2].PooledScore.Value);
        Assert.Equal(2.0 / 3, result.PooledScore);
        Assert.Equal(0, result.Metrics[1].PooledScore.Value);
        Assert.Contains("predicted positive", result.Metrics[3].PooledScore.UndefinedReason, StringComparison.Ordinal);
        Assert.Equal(0.5, result.Metrics[4].PooledScore.Value);
        Assert.Equal(0.5, result.Metrics[5].PooledScore.Value);
        Assert.Equal(1, result.Metrics[6].PooledScore.Value);
        Assert.Equal(0, result.Metrics[7].PooledScore.Value);
        Assert.Equal(16, result.Metrics[8].PooledScore.Value);
        Assert.Equal(0.5, result.Metrics[9].PooledScore.Value);

        var weighted = scores.WithWeights([1, 2, 1, 2, 1, 2, 1, 2], WeightUse.ScoreOnly);
        var nested = Validation.EvaluateSelection(weighted, [plan], x, labels, split,
            _ => Splits.KFold(2, shuffle: false), options, token);
        Assert.Equal(result.Predictions, nested.Outer.Predictions);
        Assert.Equal(0.8, nested.Outer.PooledScore);
        Assert.Equal(32, nested.Outer.Metrics[8].PooledScore.Value);
        Assert.Equal(1.0 / 3, nested.Outer.Metrics[9].PooledScore.Value);
        foreach (var choice in nested.Selections)
        {
            var report = Assert.Single(choice.Scores);
            Assert.Equal(0.8, report.PooledScore);
            Assert.All(report.Metrics[0].TrainingScores, score => Assert.Equal(0.8, score.Value));
        }
    }

    [Fact]
    public void ADecisionScoreMustUseTheClassifiersLabels()
    {
        var rule = new LabelRule();
        var plan = Classifiers.PositiveShare(rule);
        var x = Tensor.Create(new double[4], [4, 1]);
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var token = TestContext.Current.CancellationToken;
        var reversed = new ValidationScores(ValidationScore.LogLoss, ValidationScore.F1(new LabelRule(0, 1)));
        Assert.Throws<ArgumentException>("scores", () =>
            Validation.CrossValidate(reversed, plan, x, s_labels, split, cancellationToken: token));
        Assert.Throws<ArgumentException>("scores", () =>
            Validation.SelectBest(reversed, [plan], x, s_labels, split, cancellationToken: token));
        Assert.Throws<ArgumentException>("scores", () =>
            Validation.EvaluateSelection(reversed, [plan], x, s_labels, split,
                _ => throw new InvalidOperationException(), cancellationToken: token));
        var decision = new ValidationScores(ValidationScore.F1(rule));
        Assert.Throws<ArgumentException>("scores", () =>
            Validation.CrossValidate(decision, Regressors.Mean(), x, s_labels, split, cancellationToken: token));
    }

    [Fact]
    public void AnUndefinedPrimaryDecisionScoreNamesTheMeasureAndFold()
    {
        var rule = new LabelRule(threshold: 1);
        var x = Tensor.Create(new double[4], [4, 1]);
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(new ValidationScores(ValidationScore.Precision(rule)), [Classifiers.PositiveShare(rule)],
                x, s_labels, Splits.FromAssignments([0, 1, 0, 1]), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Precision", error.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DecisionsWithoutRowsNameTheLabels()
    {
        _ = Assert.Throws<ArgumentException>("labels", () => Metrics.DecisionsFromLabels([], [], new LabelRule(), []));
        _ = Assert.Throws<ArgumentException>("labels", () => Metrics.DecisionsFromProbabilities([], [], new LabelRule(), []));
        _ = Assert.Throws<ArgumentException>("weights", () => Metrics.DecisionsFromLabels([1], [1], new LabelRule(), []));
    }

    private sealed class ColumnPlan(int column) : BinaryClassifier<ColumnModel>
    {
        protected override ColumnModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken) => new(column, LabelRule);
    }

    private sealed class ColumnModel(int column, LabelRule rule) : BinaryClassificationModel(2, rule)
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = features[row, column];
            }
        }
    }
}
