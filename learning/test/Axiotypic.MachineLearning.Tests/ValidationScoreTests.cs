// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class ValidationScoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly LabelRule s_rule = new(positiveLabel: 0, negativeLabel: 7);
    private static readonly double[] s_x = [1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7];
    private static readonly double[] s_y = [7, 0, 7, 7, 0, 0, 7, 7, 0, 7, 0, 0];
    private static readonly ValidationSplit s_split = Splits.KFold(4, shuffle: false);
    private static readonly ValidationScores s_scores = new(ValidationScore.LogLoss, ValidationScore.BrierScore,
        ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision);

    private static Tensor<double> Dense => Tensor.Create(s_x, [12, 1]);
    private static SparseMatrix<double> Sparse => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_x, [12, 1]));

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    public void TwoCandidatesNeedOnlyNineFits(int workers, bool additional)
    {
        var plans = new[] { new CountFits(Classifiers.PositiveShare(s_rule)), new CountFits(Classifiers.Logistic(1, s_rule)) };
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var request = additional ? s_scores : new ValidationScores(ValidationScore.LogLoss);
        var result = Validation.SelectBest(request, plans, Dense, s_y, s_split, options, Token);
        Assert.Equal(9, plans.Sum(plan => plan.Fits));
        Assert.Equal(5, plans[result.BestIndex].Fits);
        Assert.Empty(result.FoldModels);
        Assert.Equal(1, result.BestIndex);
        Assert.IsType<LogisticClassificationModel>(result.Model);

        RegressionMetric[] metrics = [Metrics.LogLoss, Metrics.BrierScore, Metrics.AreaUnderRocCurve, Metrics.AveragePrecision];
        for (var i = 0; i < plans.Length; i++)
        {
            var candidate = result.Scores[i];
            Assert.Empty(candidate.Timings);
            Assert.Equal(request.All, candidate.Metrics.Select(m => m.Score));
            for (var j = 0; j < request.All.Count; j++)
            {
                var reference = Validation.CrossValidate(plans[i].Plan, Dense, s_y, s_split, metrics[j], options, Token);
                CheckScores(reference, candidate.Metrics[j]);
                Assert.Empty(candidate.Metrics[j].TrainingScores);
                if (i == result.BestIndex)
                {
                    Assert.Equal(reference.Predictions, result.Predictions);
                }
            }

            Assert.Equal(candidate.PooledScore, candidate.Metrics[0].ComparedValue);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void RankingMeasuresShareOneRankingForEachSetOfPredictions(int workers)
    {
        var first = new ConcurrentBag<ScoreRanking>();
        var second = new ConcurrentBag<ScoreRanking>();
        var request = new ValidationScores(ValidationScore.LogLoss,
            ValidationScore.FromRanking("area", r => { first.Add(r); return r.AreaUnderRocCurve; }, BestScore.Largest),
            ValidationScore.FromRanking("precision", r => { second.Add(r); return r.AveragePrecision; }, BestScore.Largest))
        {
            IncludeTimings = true,
            IncludeTrainingScores = true,
            KeepModels = true,
        };
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var plan = Classifiers.Logistic(1, s_rule);
        var result = Validation.CrossValidate(request, plan, Sparse, s_y, s_split, options, Token);
        Assert.Equal(9, first.Distinct().Count()); // Four training sets, four test sets and one pooled set.
        Assert.Equal(9, second.Count);
        Assert.All(second, ranking => Assert.Contains(ranking, first));
        Assert.Equal(4, result.FoldModels.Count);
        Assert.Equal(4, result.Timings.Count);
        Assert.All(result.Timings, timing =>
        {
            Assert.True(timing.Fit >= TimeSpan.Zero);
            Assert.True(timing.Prediction >= TimeSpan.Zero);
        });

        for (var fold = 0; fold < 4; fold++)
        {
            int[] train = [.. Enumerable.Range(0, 12).Where(i => i / 3 != fold)];
            var predicted = result.FoldModels[fold].PredictProbabilities(Sparse.SelectRows(train));
            var encoded = s_rule.EncodeTargets(Array.ConvertAll(train, i => s_y[i]));
            var training = result.Metrics[0].TrainingScores[fold];
            Assert.Equal(9, training.SampleCount);
            Assert.Equal(Metrics.LogLoss(encoded, predicted), training.Value);
            Assert.Equal(Metrics.AreaUnderRocCurve(encoded, predicted), result.Metrics[1].TrainingScores[fold].Value);
        }

        Assert.Equal(result.Metrics[1].MeanFoldScore, result.Metrics[1].ComparedValue);
        CheckScores(Validation.CrossValidate(plan, Sparse, s_y, s_split, Metrics.AreaUnderRocCurve, options, Token),
            result.Metrics[1]);
    }

    [Fact]
    public void AnUndefinedAreaDoesNotRemoveAFoldOrChangeTheWinner()
    {
        double[] labels = [7, 7, 7, 0, 0, 0, 7, 7, 0, 7, 0, 0];
        IBinaryClassifier<IBinaryClassificationModel>[] plans =
            [Classifiers.PositiveShare(s_rule), Classifiers.Logistic(1, s_rule)];
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
        var result = Validation.SelectBest(s_scores, plans, Dense, labels, s_split, options, Token);
        var single = Validation.SelectBest(plans, Dense, labels, s_split, Metrics.LogLoss, BestScore.Smallest,
            options: options, cancellationToken: Token);
        Assert.Equal(single.BestIndex, result.BestIndex);
        Assert.Equal(single.Predictions, result.Predictions);
        foreach (var plan in result.Scores)
        {
            var area = plan.Metrics[2];
            Assert.Equal(4, area.FoldScores.Count);
            Assert.Equal(3, area.FoldScores[0].SampleCount);
            Assert.True(double.IsNaN(area.FoldScores[0].Value));
            Assert.Contains("positive and negative", area.FoldScores[0].UndefinedReason, StringComparison.Ordinal);
            Assert.True(double.IsNaN(area.ComparedValue));
            Assert.True(double.IsFinite(area.PooledScore.Value));
            Assert.Null(area.FoldScores[2].UndefinedReason);
            Assert.Equal(1.0, plan.Metrics[3].FoldScores[1].Value);
            Assert.Contains("positive row", plan.Metrics[3].FoldScores[0].UndefinedReason, StringComparison.Ordinal);
        }

        var primary = new ValidationScores(ValidationScore.AreaUnderRocCurve, ValidationScore.LogLoss);
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(primary, plans, Dense, labels, s_split, options, Token));
        Assert.Contains("plan at index 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("AreaUnderRocCurve", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HoldoutCountsOnlyTheRowsItScores()
    {
        var request = new ValidationScores(ValidationScore.MeanAbsoluteError,
            new ValidationScore("undefined", (_, _) => double.NaN, BestScore.Largest))
        {
            IncludeTrainingScores = true,
            KeepModels = true,
        };
        var split = Splits.FromAssignments([0, 0, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1]);
        var result = Validation.CrossValidate(request, Regressors.Mean(), Dense, s_y, split, cancellationToken: Token);
        Assert.Single(result.FoldModels);
        Assert.True(double.IsNaN(result.Predictions[2]));
        Assert.All(result.Metrics, score =>
        {
            Assert.Equal(2, score.PooledScore.SampleCount);
            Assert.Equal(2, Assert.Single(score.FoldScores).SampleCount);
            Assert.Equal(10, Assert.Single(score.TrainingScores).SampleCount);
        });
        Assert.Equal("The metric returned NaN.", result.Metrics[1].PooledScore.UndefinedReason);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void NestedSearchKeepsTheSamePrimaryRuleAtBothLevels(int workers)
    {
        var request = new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore,
            ValidationScore.AreaUnderRocCurve)
        {
            IncludeTrainingScores = true,
            IncludeTimings = true,
            KeepModels = true,
        };
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var plans = new[] { Classifiers.Logistic(0.1, s_rule), Classifiers.Logistic(10, s_rule) };
        var named = Validation.EvaluateSelection(request, plans, Dense, s_y, s_split, Inner, options, Token);
        var single = Validation.EvaluateSelection(plans, Dense, s_y, s_split, Inner, Metrics.LogLoss,
            BestScore.Smallest, options: options, cancellationToken: Token);
        CheckScores(single.Outer, named.Outer.Metrics[0]);
        Assert.Equal(single.Outer.Predictions, named.Outer.Predictions);
        Assert.Equal(4, named.Outer.FoldModels.Count);
        Assert.Equal(4, named.Outer.Timings.Count);
        for (var fold = 0; fold < 4; fold++)
        {
            var choice = named.Selections[fold];
            Assert.Equal(single.Selections[fold].BestIndex, choice.BestIndex);
            Assert.Equal(single.Selections[fold].Seed, choice.Seed);
            int[] train = [.. Enumerable.Range(0, 12).Except(choice.TestRows)];
            var local = Validation.SelectBest(request, plans, Tensor.Create(Array.ConvertAll(train, i => s_x[i]), [9, 1]),
                Array.ConvertAll(train, i => s_y[i]), Inner(train), new FitOptions { Seed = choice.Seed }, Token);
            Assert.Equal(local.BestIndex, choice.BestIndex);
            Assert.Equal(2, local.FoldModels.Count);
            for (var i = 0; i < plans.Length; i++)
            {
                Assert.Equal(2, choice.Scores[i].Timings.Count);
                Assert.Equal(request.All, choice.Scores[i].Metrics.Select(score => score.Score));
                for (var j = 0; j < request.All.Count; j++)
                {
                    var metric = choice.Scores[i].Metrics[j];
                    Assert.Equal(local.Scores[i].Metrics[j].PooledScore.Value, metric.PooledScore.Value);
                    Assert.Equal(2, metric.TrainingScores.Count);
                }
            }
        }

        static ValidationSplit Inner(IReadOnlyList<int> rows) =>
            Splits.StratifiedKFold(2, rows.Select(row => s_y[row]).ToArray());
    }

    [Fact]
    public void SparseRegressorsReuseTheWinnerAndKeepTheOuterModelsOnlyOnRequest()
    {
        var plans = new[] { Regressors.SparseRidge(1), Regressors.SparseRidge(10) };
        var primary = new ValidationScore("negative error", (y, p) => -Metrics.RootMeanSquaredError(y, p),
            BestScore.Largest);
        var request = new ValidationScores(primary, ValidationScore.MeanAbsoluteError)
        {
            IncludeTrainingScores = true,
            IncludeTimings = true,
            KeepModels = true,
        };
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
        var selected = Validation.SelectBest(request, plans, Sparse, s_y, s_split, options, Token);
        var single = Validation.SelectBest(plans, Sparse, s_y, s_split, Metrics.RootMeanSquaredError,
            BestScore.Smallest, options: options, cancellationToken: Token);
        Assert.Equal(single.BestIndex, selected.BestIndex);
        Assert.Equal(single.Predictions, selected.Predictions);
        var report = Validation.CrossValidate(request, plans[selected.BestIndex], Sparse, s_y, s_split, options, Token);
        Assert.Equal(report.Predictions, selected.Predictions);
        Assert.Equal(4, selected.FoldModels.Count);
        Assert.All(report.Metrics[0].TrainingScores, value => Assert.Equal(9, value.SampleCount));
        var nested = Validation.EvaluateSelection(request, plans, Sparse, s_y, s_split, _ => Splits.KFold(2),
            options, Token);
        Assert.Equal(4, nested.Outer.FoldModels.Count);
        foreach (var (fold, choice) in nested.Selections.Index())
        {
            var x = Sparse.SelectRows([.. choice.TestRows]);
            Assert.Equal(nested.Outer.FoldModels[fold].Predict(x), choice.TestRows.Select(i => nested.Outer.Predictions[i]));
            Assert.Equal(selected.FoldModels[fold].Predict(x), choice.TestRows.Select(i => selected.Predictions[i]));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnOuterTrainingScoreFailureNamesTheFoldAndChosenPlan(int workers)
    {
        // Only the outer training score sees all nine rows. The inner holdout scores fewer rows even when pooled.
        var extra = new ValidationScore("check", (targets, _) => targets.Length == 9
            ? throw new ArithmeticException("Training score failed.") : 0, BestScore.Smallest);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError, extra) { IncludeTrainingScores = true };
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection(scores,
            [Regressors.Mean()], Dense, s_y, s_split, _ => Splits.Holdout(0.5), options, Token));

        Assert.Contains("training", error.Message, StringComparison.Ordinal);
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 0", error.Message, StringComparison.Ordinal);
        Assert.IsType<ArithmeticException>(error.InnerException);
    }

    [Fact]
    public void AnUndefinedPrimaryTrainingScoreDoesNotDisqualifyAPlan()
    {
        var primary = new ValidationScore("error", (targets, predictions) => targets.Length == 9
            ? double.NaN : Metrics.MeanAbsoluteError(targets, predictions), BestScore.Smallest);
        var scores = new ValidationScores(primary) { IncludeTrainingScores = true };
        var result = Validation.SelectBest(scores, [Regressors.Mean()], Dense, s_y, s_split, cancellationToken: Token);

        var metric = Assert.Single(Assert.Single(result.Scores).Metrics);
        Assert.True(double.IsFinite(metric.ComparedValue));
        Assert.Equal(4, metric.TrainingScores.Count);
        Assert.All(metric.TrainingScores, score => Assert.NotNull(score.UndefinedReason));
    }

    [Fact]
    public void SparseClassifiersKeepTheEventAndThePrimaryScoreInNestedEvaluation()
    {
        var plan = Classifiers.PositiveShare(s_rule);
        var options = new FitOptions { Seed = 42 };
        var selection = Validation.SelectBest(s_scores, [plan], Sparse, s_y, s_split, options, Token);
        var result = Validation.EvaluateSelection(s_scores, [plan], Sparse, s_y, s_split,
            rows => Splits.StratifiedKFold(2, rows.Select(i => s_y[i]).ToArray()), options, Token);
        Assert.Equal(selection.Predictions, result.Outer.Predictions);
        Assert.Empty(result.Outer.FoldModels);
        Assert.Empty(result.Outer.Timings);
        Assert.Equal(5.0 / 9, result.Outer.Predictions[0]);
        foreach (var (i, score) in result.Outer.Metrics.Index())
        {
            Assert.Equal(selection.Scores[0].Metrics[i].PooledScore.Value, score.PooledScore.Value);
            Assert.Equal(s_scores.All[i], score.Score);
        }
    }

    [Fact]
    public void CancellationBetweenMeasuresStopsBeforeTheNextMeasure()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var called = false;
        var scores = new ValidationScores(new ValidationScore("cancel", (_, _) =>
        {
            source.Cancel();
            return 0;
        }, BestScore.Smallest), new ValidationScore("next", (_, _) =>
        {
            called = true;
            return 1;
        }, BestScore.Largest));
        Assert.Throws<OperationCanceledException>(() => Validation.SelectBest(scores, [Regressors.Mean()], Dense,
            s_y, s_split, cancellationToken: source.Token));
        Assert.False(called);
    }

    [Fact]
    public void NamesAndInputsAreCheckedBeforeFitting()
    {
        Assert.Throws<ArgumentException>(() => new ValidationScores(ValidationScore.LogLoss, ValidationScore.LogLoss));
        Assert.Throws<ArgumentException>(() => new ValidationScore(" ", Metrics.LogLoss, BestScore.Smallest));
        Assert.Throws<ArgumentException>("scores", () => Validation.SelectBest(s_scores, [Regressors.Mean()],
            Dense, s_y, s_split, cancellationToken: Token));
        var extra = new[] { ValidationScore.MeanAbsoluteError };
        var scores = new ValidationScores(ValidationScore.RSquared, extra);
        extra[0] = ValidationScore.LogLoss;
        Assert.Same(ValidationScore.MeanAbsoluteError, scores.All[1]);
        Assert.Throws<NotSupportedException>(() => ((IList<ValidationScore>)scores.All)[0] = ValidationScore.LogLoss);
    }

    private static void CheckScores(CrossValidationResult expected, MetricScores actual)
    {
        Assert.Equal(expected.PooledScore, actual.PooledScore.Value);
        Assert.Equal(expected.MeanFoldScore, actual.MeanFoldScore);
        Assert.Equal(expected.FoldScores, actual.FoldScores.Select(fold => fold.Value));
        Assert.Equal(12, actual.PooledScore.SampleCount);
        Assert.All(actual.FoldScores, fold => Assert.Equal(3, fold.SampleCount));
    }

    private sealed class CountFits(IBinaryClassifier<IBinaryClassificationModel> plan)
        : IBinaryClassifier<IBinaryClassificationModel>
    {
        private int _fits;

        internal IBinaryClassifier<IBinaryClassificationModel> Plan => plan;

        internal int Fits => _fits;

        public LabelRule LabelRule => plan.LabelRule;

        public IBinaryClassificationModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            return plan.Fit(features, targets, options, cancellationToken);
        }
    }
}
