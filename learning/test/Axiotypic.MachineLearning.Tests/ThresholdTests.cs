// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class ThresholdTests
{
    private static readonly FitOptions s_options = new() { Seed = 71, MaxDegreeOfParallelism = 2 };
    private static readonly double[] s_labels = [0, 0, 1, 1];
    private static readonly double[] s_probabilities = [0.1, 0.4, 0.35, 0.8];
    private static readonly ThresholdSearch s_cost = new(ValidationScore.TotalCost(new LabelRule(), 1, 4));
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FlaggingTheThreeHighestProbabilitiesCostsOne()
    {
        var curve = s_cost.Find(s_labels, s_probabilities);
        Assert.Equal(new LabelRule(threshold: 0.35), curve.LabelRule);
        Assert.Equal(1, curve.BestScore);
        Assert.Equal(3, curve.BestIndex);
        Assert.Equal([8, 4, 5, 1, 2, 2], curve.Points.Select(point => point.Score));
        Assert.Equal([1, 0.8, 0.4, 0.35, 0.1, 0], curve.Points.Select(point => point.Threshold));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryCutoffMatchesADirectCountEvenAfterPermutingTies(bool inclusive)
    {
        double[] labels = [7, 0, 7, 0, 0, 7, 0, 7];
        double[] probabilities = [1, 1, 0.6, 0.6, 0.6, 0.2, 0, 0];
        double[] weights = [0.5, 1, 2, 3, 0.1, 0, 0.2, 4];
        int[] order = [1, 0, 4, 2, 3, 5, 7, 6];
        var rule = new LabelRule(0, 7, 0.9, inclusive);
        var search = new ThresholdSearch(ValidationScore.MeanCost(rule, 3, 5));
        var curve = search.WithWeights(weights).Find(labels, probabilities);
        var other = search.WithWeights(Permute(weights)).Find(Permute(labels), probabilities);
        Assert.Equal(curve.Points, other.Points);
        Assert.Equal(curve.LabelRule, other.LabelRule);
        Assert.Equal(4, curve.Points.Count);
        Assert.Equal((1.0, false), (curve.Points[0].Threshold, curve.Points[0].TieIsPositive));
        Assert.Equal((0.0, true), (curve.Points[^1].Threshold, curve.Points[^1].TieIsPositive));
        Assert.Contains(curve.Points, point => point.Threshold == 0.6 && point.TieIsPositive == inclusive);
        foreach (var point in curve.Points)
        {
            var candidate = new LabelRule(0, 7, point.Threshold, point.TieIsPositive);
            var direct = Metrics.DecisionsFromProbabilities(labels, probabilities, candidate, weights);
            Assert.Equal(direct.MeanCost(3, 5), point.Score);
        }

        double[] Permute(double[] values) => Array.ConvertAll(order, row => values[row]);
    }

    [Fact]
    public void MovingALargeWeightLeavesTheSmallWeightsBelowItIntact()
    {
        double[] weights = [double.MaxValue, double.MaxValue, double.Epsilon, 1];
        double[] labels = [1, 1, 1, 0];
        double[] probabilities = [1, 1, 0, 0];
        var curve = s_cost.WithWeights(weights).Find(labels, probabilities);
        Assert.Equal(double.PositiveInfinity, curve.Points[0].Score);
        Assert.Equal(4 * double.Epsilon, curve.BestScore);
        Assert.Equal(new LabelRule(threshold: 1), curve.LabelRule);
    }

    [Fact]
    public void UndefinedCutoffsCannotWinAndEqualScoresPreferTheFirstRule()
    {
        var precision = new ThresholdSearch(ValidationScore.Precision(new LabelRule()));
        var curve = precision.Find([1, 1, 0], [0.8, 0.6, 0.2]);
        Assert.True(double.IsNaN(curve.Points[0].Score));
        Assert.Equal(1, curve.BestScore);
        Assert.Equal(0.8, curve.LabelRule.Threshold);
        var balanced = new ThresholdSearch(ValidationScore.BalancedAccuracy(new LabelRule()));
        Assert.Throws<InvalidOperationException>(() => balanced.Find([1, 1], [0, 1]));
        Assert.Throws<ArgumentException>("objective", () => new ThresholdSearch(ValidationScore.LogLoss));
        Assert.Throws<ArgumentException>("probabilities", () => precision.WithWeights([1, 0]).Find([1, 0], [1, double.NaN]));
    }

    [Fact]
    public void MoreCutoffsDoNotAddFitsAndTheWinnerIsRefittedOnAllRows()
    {
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        foreach (var probabilities in new[] { s_probabilities, new[] { 0.5, 0.5, 0.5, 0.5 } })
        {
            var plan = new ColumnPlan(0);
            var x = Columns(probabilities, probabilities);
            var selected = Validation.SelectThreshold(plan, x, s_labels, split, s_cost, s_options, Token);
            Assert.Equal(3, plan.Fits);
            Assert.Equal(4, selected.ProbabilityModel.TrainingRows);
            Assert.Equal(probabilities, selected.Probabilities);
            Assert.Equal(s_cost.Find(s_labels, probabilities).LabelRule, selected.LabelRule);
            Assert.Equal(probabilities.Select(p => p >= selected.LabelRule.Threshold ? 1.0 : 0.0), selected.PredictLabels(x));
            using var file = new MemoryStream();
            Assert.Throws<NotSupportedException>(() => selected.Save(file));
            Assert.Equal(0, file.Length);
        }
    }

    [Fact]
    public void TheSameWeightedCostChoosesBothThePlanAndItsCutoff()
    {
        var x = Columns(s_probabilities, [0.4, 0.1, 0.8, 0.35]);
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var first = new ColumnPlan(0);
        var second = new ColumnPlan(1);
        IBinaryClassifier<ColumnModel>[] plans = [first, second];
        var equal = Validation.SelectThreshold(plans, x, s_labels, split, s_cost, s_options, Token);
        Assert.Equal(0, equal.BestIndex);
        Assert.Equal((3, 2), (first.Fits, second.Fits));
        double[] weights = [1, 9, 1, 1];
        var search = s_cost.WithWeights(weights, WeightUse.ScoreOnly);
        weights[1] = 1;
        var result = Validation.SelectThreshold(plans, x, s_labels, split, search, s_options, Token);
        Assert.Equal(1, result.BestIndex);
        Assert.Equal((5, 5), (first.Fits, second.Fits));
        Assert.Equal([4, 1], result.Scores.Select(plan => plan.PooledScore));
        Assert.Equal(0.8, result.Scores[0].Thresholds!.LabelRule.Threshold);
        Assert.Equal(0.35, result.LabelRule.Threshold);
        Assert.Equal([1, 0, 1, 1], result.PredictLabels(x));
    }

    [Fact]
    public void OuterDecisionsUseOnlyTheTrainingRowsAndTheirWeights()
    {
        var rule = new LabelRule(0, 7);
        var x = Tensor.Create(new double[12], [12, 1]);
        double[] y = [7, 7, 0, 7, 0, 0, 7, 7, 0, 7, 0, 0];
        double[] weights = [1, 1, 1, 1, 1, 1, 10, 10, 1, 10, 1, 1];
        var search = new ThresholdSearch(ValidationScore.TotalCost(rule, 1, 4)).WithWeights(weights, WeightUse.ScoreOnly);
        var plan = Classifiers.PositiveShare(rule);
        var split = Splits.KFold(2, shuffle: false);
        var result = Validation.EvaluateThreshold(plan, x, y, split, _ => split, search, s_options, Token);
        Assert.Equal(new LabelRule(0, 7, 1, false), result.Selections[0].LabelRule);
        Assert.Equal(new LabelRule(0, 7, 1.0 / 3), result.Selections[1].LabelRule);
        Assert.All(result.Outer.Predictions, p => Assert.Equal(0.5, p));
        Assert.Equal([7, 7, 7, 7, 7, 7, 0, 0, 0, 0, 0, 0], result.Decisions);
        Assert.Equal([12, 30], result.Outer.FoldScores);
        Assert.Equal(42, result.Outer.PooledScore);
        Assert.Equal(Metrics.DecisionsFromLabels(y, result.Decisions.ToArray(), rule, weights).TotalCost(1, 4),
            result.Outer.PooledScore);

        y[0] = 0;
        var changed = Validation.EvaluateThreshold([plan], x, y, split, _ => split, search,
            s_options with { MaxDegreeOfParallelism = 1 }, Token);
        Assert.Equal(result.Selections[0].LabelRule, changed.Selections[0].LabelRule);
        Assert.Equal(result.Selections[0].Scores[0].Thresholds!.Points, changed.Selections[0].Scores[0].Thresholds!.Points);
        Assert.Equal(result.Outer.Predictions.Take(6), changed.Outer.Predictions.Take(6));
        Assert.Equal(result.Decisions.Take(6), changed.Decisions.Take(6));
        Assert.NotEqual(result.Outer.FoldScores[0], changed.Outer.FoldScores[0]);
    }

    [Fact]
    public void OnlyHeldOutRowsChooseTheCutoffAndOnlyFitWeightsChangeTheRefit()
    {
        var split = Splits.FromAssignments([-1, -1, 0, 0]);
        var x = Tensor.Create(new double[4], [4, 1]);
        double[] y = [0, 1, 0, 1];
        double[] weights = [8, 2, 5, 1];
        var plan = Classifiers.PositiveShare();
        var scored = Validation.SelectThreshold(plan, x, y, split, s_cost.WithWeights(weights, WeightUse.ScoreOnly),
            s_options, Token);
        Assert.Equal(new LabelRule(threshold: 1, tieIsPositive: false), scored.LabelRule);
        Assert.Equal(4, scored.Scores[0].PooledScore);
        Assert.Equal(0.5, scored.ProbabilityModel.PositiveShare);
        Assert.Equal([double.NaN, double.NaN, 0.5, 0.5], scored.Probabilities);

        var fitted = Validation.SelectThreshold(plan, x, y, split, s_cost.WithWeights(weights, WeightUse.FitOnly),
            s_options, Token);
        Assert.Equal(0.2, fitted.LabelRule.Threshold);
        Assert.Equal(1, fitted.Scores[0].PooledScore);
        Assert.Equal(3.0 / 16, fitted.ProbabilityModel.PositiveShare);
    }

    [Fact]
    public void AZeroWeightFoldCanStillContributeToTheFits()
    {
        var x = Tensor.Create(new double[4], [4, 1]);
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var result = Validation.SelectThreshold(Classifiers.PositiveShare(), x, s_labels, split,
            s_cost.WithWeights([0, 1, 0, 1], WeightUse.ScoreOnly), s_options, Token);
        Assert.Equal([double.NaN, 1], result.Scores[0].FoldScores);
        Assert.Equal(1, result.Scores[0].PooledScore);
    }

    [Fact]
    public void SparseAndStandaloneClassifiersKeepTheChosenRule()
    {
        var x = Tensor.Create(new double[8], [8, 1]);
        var sparse = SparseMatrix.FromDense(x.AsReadOnlyTensorSpan());
        double[] y = [0, 1, 0, 1, 0, 1, 0, 1];
        var split = Splits.KFold(2, shuffle: false);
        var rule = new LabelRule(threshold: 0.9);
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.PositiveShare(rule));
        var selected = Validation.SelectThreshold([plan], sparse, y, split, s_cost, s_options, Token);
        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = SparsePipeline.LoadClassifier<PositiveShareClassificationModel>(file);
        Assert.Equal(new LabelRule(), loaded.LabelRule);
        Assert.Equal(selected.PredictLabels(sparse), loaded.PredictLabels(sparse));
        Assert.All(loaded.PredictLabels(sparse), label => Assert.Equal(1, label));

        var nested = Validation.EvaluateThreshold(plan, sparse, y, split, _ => split, s_cost, s_options, Token);
        Assert.Equal(selected.PredictLabels(sparse), nested.Decisions);
        Assert.Equal(4, nested.Outer.PooledScore);

        var logistic = Validation.SelectThreshold(Classifiers.Logistic(0.2, rule), x, y, split, s_cost, s_options, Token);
        using var alone = new MemoryStream();
        logistic.Save(alone);
        alone.Position = 0;
        var model = LogisticClassificationModel.Load(alone);
        Assert.Equal(new LabelRule(), model.LabelRule);
        Assert.Equal(logistic.PredictLabels(x), model.PredictLabels(x));
        Assert.Equal(rule, logistic.ProbabilityModel.LabelRule);
    }

    [Fact]
    public void InvalidSearchesStopBeforeRefitting()
    {
        var plan = new ColumnPlan(0);
        var x = Columns(s_probabilities, s_probabilities);
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var reversed = new ThresholdSearch(ValidationScore.Accuracy(new LabelRule(0, 1)));
        Assert.Throws<ArgumentException>("labels", () => s_cost.Find([0, 7], [0.1, 0.2]));
        Assert.Throws<ArgumentNullException>("plan", () =>
            Validation.SelectThreshold((ColumnPlan)null!, x, s_labels, split, s_cost, s_options, Token));
        Assert.Throws<ArgumentException>("search", () =>
            Validation.SelectThreshold(plan, x, s_labels, split, reversed, s_options, Token));
        Assert.Throws<NotSupportedException>(() =>
            Validation.SelectThreshold(plan, x, s_labels, split, s_cost.WithWeights([1, 1, 1, 1]), s_options, Token));
        Assert.Equal(0, plan.Fits);

        var noWeight = s_cost.WithWeights([0, 1, 0, 1], WeightUse.ScoreOnly);
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectThreshold(plan, x, s_labels, Splits.FromAssignments([0, -1, 0, -1]), noWeight, s_options, Token));
        Assert.Contains("index 0", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, plan.Fits);
    }

    [Fact]
    public void PredictingLabelsPreservesTheProbabilitiesReturnedByTheModel()
    {
        var x = Columns(s_probabilities, s_probabilities);
        var selected = Validation.SelectThreshold(new ColumnPlan(0), x, s_labels,
            Splits.FromAssignments([0, 1, 0, 1]), s_cost, s_options, Token);
        IBinaryClassificationModel model = selected.ProbabilityModel;
        var probabilities = model.PredictProbabilities(x);
        Assert.Equal([0, 1, 1, 1], selected.PredictLabels(x));
        Assert.Equal(s_probabilities, probabilities);
    }

    [Fact]
    public void ComparingCostsDoesNotComputeEveryRateAtEveryCutoff()
    {
        const int rows = 4096;
        double[] labels = [.. Enumerable.Range(0, rows).Select(i => (double)(i % 2))];
        double[] probabilities = [.. Enumerable.Range(0, rows).Select(i => (double)i / rows)];
        var before = AllocationCounter.Start();
        var curve = s_cost.Find(labels, probabilities);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(rows + 1, curve.Points.Count);
        // Include the sorted rows and returned points. A complete table used over 3 KB per cutoff.
        Assert.InRange(allocated, 0, rows * 1024L);
    }

    private static Tensor<double> Columns(double[] first, double[] second) =>
        Tensor.Create(first.Zip(second).SelectMany(pair => new[] { pair.First, pair.Second }).ToArray(), [first.Length, 2]);

    [Fact]
    public void ZeroAndNegativeZeroGiveOneCutoffInEveryOrder()
    {
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 1));
        foreach (var probabilities in new double[][] { [0.5, 0.0, -0.0], [0.5, -0.0, 0.0] })
        {
            Assert.All(search.Find([1, 0, 0], probabilities).Points, point => Assert.False(double.IsNegative(point.Threshold)));
        }
    }

    private sealed class ColumnPlan(int column) : BinaryClassifier<ColumnModel>
    {
        private int _fits;
        internal int Fits => _fits;

        protected override ColumnModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _fits);
            return new ColumnModel(column, LabelRule, targets.Length);
        }
    }

    private sealed class ColumnModel(int column, LabelRule rule, int trainingRows)
        : BinaryClassificationModel(2, rule), IBinaryClassificationModel
    {
        private double[] _probabilities = [];

        internal int TrainingRows => trainingRows;

        double[] IBinaryClassificationModel.PredictProbabilities(Tensor<double> features)
        {
            if (_probabilities.Length != features.Lengths[0])
            {
                _probabilities = new double[features.Lengths[0]];
            }

            PredictProbabilitiesInto(features.AsReadOnlyTensorSpan(), _probabilities);
            return _probabilities;
        }

        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = features[row, column];
            }
        }

        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            throw new NotSupportedException();
    }
}
