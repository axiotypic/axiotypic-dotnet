// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

public sealed class WeightedSelectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly double[] s_x = [6, 1, 9, 3, 5, 2, 8, 7, 4, 10, 12, 11];
    private static readonly double[] s_y = [3, 0, 1, 2, 4, 6, 1, 7, 3, 9, 7, 5];
    private static readonly double[] s_labels = [7, 0, 7, 0, 0, 7, 7, 0, 0, 7, 7, 0];
    private static readonly double[] s_weights = [3, 1, 2, 6, 1, 4, 8, 2, 3, 1, 5, 7];
    private static readonly LabelRule s_rule = new(positiveLabel: 0, negativeLabel: 7);
    private static readonly int[] s_folds = [1, 2, 0, 1, 0, 2, 0, 2, 1, 2, 1, 0];
    private static readonly ValidationSplit s_split = Splits.FromAssignments(s_folds);
    private static readonly FitOptions s_options = new() { Seed = 47, MaxDegreeOfParallelism = 3 };
    private static readonly ValidationScores s_scores = new(ValidationScore.RootMeanSquaredError,
        ValidationScore.FromMetrics("absolute", Metrics.MeanAbsoluteError, Metrics.MeanAbsoluteError, BestScore.Smallest))
    {
        KeepModels = true,
        IncludeTrainingScores = true,
    };

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);
    private static SparseMatrix<double> Sparse => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_x, [12, 1]));
    private static double[] Take(double[] values, int[] rows) => Array.ConvertAll(rows, i => values[i]);

    [Theory]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    [InlineData(WeightUse.FitAndScore)]
    public void EachSearchAndRefitMatchesTheSourceRows(WeightUse use)
    {
        var plans = new[] { Ridge(0.25), Ridge(10) };
        var request = s_scores.WithWeights(s_weights, use);
        var selected = Validation.SelectBest(request, plans, Column(s_x), s_y, s_split, s_options, Token);
        Assert.Equal(s_folds, selected.FoldAssignments);
        int[] all = [.. Enumerable.Range(0, s_y.Length)];
        var expected = Compare(all, s_folds, selected.Scores);
        Assert.Equal(expected, selected.BestIndex);
        var final = Fit(expected, all);
        Assert.Equal(final.Standardizer.Means[0], selected.Model.Standardizer.Means[0]);
        Assert.Equal(final.Predict(Column(s_x)), selected.Model.Predict(Column(s_x)));

        int[] inner = [1, 0, 0, 1, 0, 1, 1, 0];
        var nested = Validation.EvaluateSelection(request, plans, Column(s_x), s_y, s_split,
            _ => Splits.FromAssignments(inner), s_options, Token);
        Assert.Equal(s_folds, nested.Outer.FoldAssignments);
        for (var fold = 0; fold < 3; fold++)
        {
            int[] test = [.. all.Where(i => s_folds[i] == fold)];
            int[] train = [.. all.Where(i => s_folds[i] != fold)];
            var choice = nested.Selections[fold];
            var winner = Compare(train, inner, choice.Scores);
            Assert.Equal(winner, choice.BestIndex);
            var refit = Fit(winner, train);
            var predictions = refit.Predict(Column(Take(s_x, test)));
            Assert.Equal(predictions, test.Select(i => nested.Outer.Predictions[i]));
            Assert.Equal(refit.Standardizer.Means[0], nested.Outer.FoldModels[fold].Standardizer.Means[0]);
            Assert.Equal(Score(test, predictions), nested.Outer.FoldScores[fold]);
            Assert.Equal(Score(train, refit.Predict(Column(Take(s_x, train)))),
                nested.Outer.Metrics[0].TrainingScores[fold].Value);
        }

        Assert.Equal(Score(all, [.. nested.Outer.Predictions]), nested.Outer.PooledScore);

        static RegressionPipeline<RidgeRegressionModel> Ridge(double penalty) =>
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty));

        FittedPipeline<RidgeRegressionModel> Fit(int plan, int[] rows) => use == WeightUse.ScoreOnly
            ? plans[plan].Fit(Column(Take(s_x, rows)), Take(s_y, rows), s_options, Token)
            : plans[plan].FitWeighted(Column(Take(s_x, rows)), Take(s_y, rows), Take(s_weights, rows), s_options, Token);

        double Score(int[] rows, double[] predictions) => use == WeightUse.FitOnly
            ? Metrics.RootMeanSquaredError(Take(s_y, rows), predictions)
            : Metrics.RootMeanSquaredError(Take(s_y, rows), predictions, Take(s_weights, rows));

        int Compare(int[] rows, int[] folds, IReadOnlyList<PlanScores> candidates)
        {
            var errors = new double[plans.Length];
            for (var plan = 0; plan < plans.Length; plan++)
            {
                var predictions = new double[s_x.Length];
                for (var fold = 0; fold <= folds.Max(); fold++)
                {
                    int[] train = [.. rows.Where((_, i) => folds[i] != fold)];
                    int[] test = [.. rows.Where((_, i) => folds[i] == fold)];
                    var model = Fit(plan, train);
                    var held = model.Predict(Column(Take(s_x, test)));
                    for (var i = 0; i < test.Length; i++)
                    {
                        predictions[test[i]] = held[i];
                    }

                    Assert.Equal(Score(test, held), candidates[plan].FoldScores[fold]);
                    Assert.Equal(Score(train, model.Predict(Column(Take(s_x, train)))),
                        candidates[plan].Metrics[0].TrainingScores[fold].Value);
                }

                var pooled = Take(predictions, rows);
                errors[plan] = Score(rows, pooled);
                Assert.Equal(errors[plan], candidates[plan].PooledScore);
                var absolute = use == WeightUse.FitOnly ? Metrics.MeanAbsoluteError(Take(s_y, rows), pooled)
                    : Metrics.MeanAbsoluteError(Take(s_y, rows), pooled, Take(s_weights, rows));
                Assert.Equal(absolute, candidates[plan].Metrics[1].PooledScore.Value);
            }

            return errors[0] <= errors[1] ? 0 : 1;
        }
    }

    [Fact]
    public void ScoringWeightsCanChangeTheWinnerWithoutChangingItsFit()
    {
        IRegressor<IRegressionModel>[] plans = [Regressors.Mean(), Regressors.Ridge(0.5)];
        var x = Column([0, 1, 0, 1]);
        double[] y = [0, 4, 0, 2];
        var split = Splits.FromAssignments([-1, -1, 0, 0]);
        double[] weights = [1, 1, 1, 7];
        var scores = s_scores.WithWeights(weights, WeightUse.ScoreOnly);
        Array.Clear(weights);
        var usual = Validation.SelectBest(s_scores, plans, x, y, split, s_options, Token);
        var weighted = Validation.SelectBest(scores, plans, x, y, split, s_options, Token);
        Assert.Equal(1, usual.BestIndex);
        Assert.Equal(0, weighted.BestIndex);
        Assert.Equal(Math.Sqrt(0.5), weighted.Scores[0].PooledScore, 1e-12);
        Assert.Equal(1.5, Assert.IsType<MeanRegressionModel>(weighted.Model).Mean);
        Assert.Equal(2, weighted.Scores[0].Metrics[0].PooledScore.SampleCount);
    }

    [Fact]
    public void AFixedPartitionWithIntegerWeightsMatchesRepeatedRows()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1));
        double[] x = [1, 2, 3, 5, 8, 10, 12, 14];
        double[] y = [1, 5, 4, 6, 7, 2, 5, 9];
        double[] weights = [2, 1, 0, 3, 1, 0, 2, 1];
        int[] assignment = [-1, 0, -1, 0, -1, 0, -1, 0];
        int[] repeated = [0, 0, 1, 3, 3, 3, 4, 6, 6, 7];
        var reference = Validation.CrossValidate(s_scores, plan, Column(Take(x, repeated)), Take(y, repeated),
            Splits.FromAssignments(Array.ConvertAll(repeated, i => assignment[i])), s_options, Token);
        var scored = Run();
        Assert.Equal(Math.Pow(reference.PooledScore, 2), Math.Pow(scored.PooledScore, 2), 1e-12);
        Assert.Equal(reference.FoldModels[0].Standardizer.Means[0], scored.FoldModels[0].Standardizer.Means[0], 1e-12);
        x[2] = 2000;
        y[5] = -1000;
        Assert.Equal(scored.PooledScore, Run().PooledScore);

        CrossValidationResult<FittedPipeline<RidgeRegressionModel>> Run() =>
            Validation.CrossValidate(s_scores.WithWeights(weights), plan, Column(x), y, Splits.FromAssignments(assignment),
                s_options, Token);
    }

    [Theory]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    [InlineData(WeightUse.FitAndScore)]
    public void ClassifiersUseTheSameEventForFittingScoringAndRanking(WeightUse use)
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1, s_rule));
        var request = new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore,
            ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision)
        {
            KeepModels = true,
        };
        var weights = (double[])s_weights.Clone();
        weights[4] = 0;
        var x = Column(s_x);
        var selected = Validation.SelectBest(request.WithWeights(weights, use), [plan], x, s_labels, s_split, s_options, Token);
        var single = Validation.CrossValidateWeighted(plan, x, s_labels, weights, s_split, Metrics.LogLoss, use, s_options, Token);
        Assert.Equal(single.Predictions, selected.Predictions);
        Assert.Equal(single.FoldScores, selected.Scores[0].FoldScores);
        var final = use == WeightUse.ScoreOnly ? plan.Fit(x, s_labels, s_options, Token)
            : plan.FitWeighted(x, s_labels, weights, s_options, Token);
        Assert.Equal(final.Standardizer.Means[0], selected.Model.Standardizer.Means[0]);
        Assert.Equal(final.PredictProbabilities(x), selected.Model.PredictProbabilities(x));

        var labels = s_rule.EncodeTargets(s_labels);
        double[] predicted = [.. selected.Predictions];
        var ranking = use == WeightUse.FitOnly ? Metrics.Rank(labels, predicted) : Metrics.Rank(labels, predicted, weights);
        var metrics = selected.Scores[0].Metrics;
        Assert.Equal(single.PooledScore, metrics[0].PooledScore.Value);
        Assert.Equal(use == WeightUse.FitOnly ? Metrics.BrierScore(labels, predicted)
            : Metrics.BrierScore(labels, predicted, weights), metrics[1].PooledScore.Value);
        Assert.Equal(ranking.AreaUnderRocCurve, metrics[2].PooledScore.Value);
        Assert.Equal(ranking.AveragePrecision, metrics[3].PooledScore.Value);
    }

    [Fact]
    public void ExplicitUnitWeightsStillAllowAFractionalShare()
    {
        var request = new ValidationScores(ValidationScore.LogLoss,
            ValidationScore.FromRanking("share", ranking => ranking.TopShare(0.3).Weight, BestScore.Largest));
        double[] ones = [.. s_weights.Select(_ => 1.0)];
        var plan = Classifiers.PositiveShare(s_rule);
        var plain = Run(request);
        Assert.Equal(4, plain);
        Assert.Equal(plain, Run(request.WithWeights(ones, WeightUse.FitOnly)));
        Assert.Equal(0.3 * 12, Run(request.WithWeights(ones, WeightUse.ScoreOnly)));
        Assert.Equal(0.3 * 12, Run(request.WithWeights(ones)));

        double Run(ValidationScores scores) =>
            Validation.CrossValidate(scores, plan, Sparse, s_labels, s_split, s_options, Token).Metrics[1].PooledScore.Value;
    }

    [Theory]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    [InlineData(WeightUse.FitAndScore)]
    public void NestedSparseClassifiersMatchManualDenseSearches(WeightUse use)
    {
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.AveragePrecision)
        {
            KeepModels = true,
        };
        var plan = Classifiers.PositiveShare(s_rule);
        var result = Validation.EvaluateSelection(scores.WithWeights(s_weights, use), [plan], Sparse, s_labels, s_split,
            Inner, s_options, Token);
        foreach (var (fold, choice) in result.Selections.Index())
        {
            int[] train = [.. Enumerable.Range(0, 12).Except(choice.TestRows)];
            var manual = Validation.SelectBest(scores.WithWeights(Take(s_weights, train), use), [plan], Column(Take(s_x, train)),
                Take(s_labels, train), Inner(train), new FitOptions { Seed = choice.Seed }, Token);
            Assert.Equal(manual.Scores[0].FoldScores, choice.Scores[0].FoldScores);
            Assert.Equal(manual.Scores[0].Metrics[1].PooledScore.Value, choice.Scores[0].Metrics[1].PooledScore.Value);
            var x = Sparse.SelectRows([.. choice.TestRows]);
            var predicted = manual.Model.PredictProbabilities(x);
            Assert.Equal(predicted, result.Outer.FoldModels[fold].PredictProbabilities(x));
            Assert.Equal(predicted, choice.TestRows.Select(i => result.Outer.Predictions[i]));
        }

        static ValidationSplit Inner(IReadOnlyList<int> rows) =>
            Splits.StratifiedKFold(2, rows.Select(row => s_labels[row]).ToArray());
    }

    [Fact]
    public void UnsupportedStepsAreRejectedBeforeAnyCandidateRuns()
    {
        var first = new CountFits();
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(new Unweighted());
        IRegressor<IRegressionModel>[] candidates = [first, pipeline];
        var weights = s_scores.WithWeights(s_weights);
        var x = Column(s_x);
        var error = Assert.Throws<NotSupportedException>(() =>
            Validation.SelectBest(weights, candidates, x, s_y, s_split, s_options, Token));
        Assert.Contains(nameof(Unweighted), error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Validation.EvaluateSelection(weights, candidates, x, s_y, s_split,
            _ => throw new InvalidOperationException(), s_options, Token));
        Assert.Equal(0, first.Fits);

        var scoreOnly = s_scores.WithWeights(s_weights, WeightUse.ScoreOnly);
        var result = Validation.SelectBest(scoreOnly, candidates, x, s_y, s_split, s_options, Token);
        Assert.Equal(0, result.BestIndex);
        Assert.Equal(4, first.Fits);
        var sparse = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.PositiveShare(s_rule));
        var unsupported = Assert.Throws<NotSupportedException>(() => Validation.CrossValidate(weights, sparse, Sparse,
            s_labels, s_split, s_options, Token));
        Assert.Contains(nameof(SparseScaler), unsupported.Message, StringComparison.Ordinal);
        var report = Validation.CrossValidate(scoreOnly, sparse, Sparse, s_labels, s_split, s_options, Token);
        Assert.Equal(Metrics.RootMeanSquaredError(s_rule.EncodeTargets(s_labels), [.. report.Predictions], s_weights),
            report.PooledScore);
    }

    [Fact]
    public void SparseRegressorsCanOptInToWeightedFits()
    {
        var plan = new SparseMean();
        var scores = s_scores.WithWeights(s_weights);
        var selected = Validation.SelectBest(scores, [plan], Sparse, s_y, s_split, s_options, Token);
        var dense = Validation.SelectBest(scores, [Regressors.Mean()], Column(s_x), s_y, s_split, s_options, Token);
        Assert.Equal(dense.Predictions, selected.Predictions);
        Assert.Equal(dense.Scores[0].FoldScores, selected.Scores[0].FoldScores);
        Assert.Equal(dense.Model.Mean, selected.Model.Value);
        var ridge = Regressors.SparseRidge(1);
        Assert.Throws<NotSupportedException>(() =>
            Validation.SelectBest(scores, [ridge], Sparse, s_y, s_split, s_options, Token));
        var scored = Validation.EvaluateSelection(s_scores.WithWeights(s_weights, WeightUse.ScoreOnly), [ridge], Sparse,
            s_y, s_split, _ => Splits.KFold(2), s_options, Token);
        Assert.Equal(Metrics.RootMeanSquaredError(s_y, [.. scored.Outer.Predictions], s_weights), scored.Outer.PooledScore);
    }

    [Fact]
    public void ZeroWeightHasDifferentConsequencesInTrainingAndTesting()
    {
        var plan = new CountFits();
        var x = Column(s_x);
        double[] weights = [.. s_folds.Select(f => f == 1 ? 1.0 : 0.0)];
        var error = Assert.Throws<ArgumentException>("weights", () =>
            Validation.SelectBest(s_scores.WithWeights(weights), [plan], x, s_y, s_split, s_options, Token));
        Assert.Contains("fold 1", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);

        var scoreOnly = s_scores.WithWeights(weights, WeightUse.ScoreOnly);
        var report = Validation.CrossValidate(scoreOnly, plan, x, s_y, s_split, s_options, Token);
        Assert.True(double.IsNaN(report.MeanFoldScore));
        Assert.True(double.IsFinite(report.PooledScore));
        Assert.All(report.Metrics, metric =>
        {
            Assert.Contains("weight 0", metric.FoldScores[0].UndefinedReason, StringComparison.Ordinal);
            Assert.Contains("weight 0", metric.TrainingScores[1].UndefinedReason, StringComparison.Ordinal);
        });
        var failed = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(scoreOnly, [plan], x, s_y, s_split, s_options, Token));
        Assert.Contains("plan at index 0", failed.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", failed.Message, StringComparison.Ordinal);
        Assert.Contains("RootMeanSquaredError", failed.Message, StringComparison.Ordinal);
        Assert.Contains("weight 0", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInnerTrainingFoldCanLoseItsLastPositiveWeight()
    {
        // Outer folds 1 and 2 each have one positive weight. Both of these rows are in inner fold 0.
        var weights = new double[12];
        weights[0] = weights[1] = 1;
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection(
            s_scores.WithWeights(weights, WeightUse.FitOnly), [Regressors.Mean()], Column(s_x), s_y, s_split,
            _ => Splits.KFold(2, shuffle: false), s_options, Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("training row of fold 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("weights", Assert.IsType<ArgumentException>(error.InnerException).ParamName);
    }

    [Fact]
    public void ClassifiersNeedBothLabelsWithPositiveWeightOnlyWhenFittingWithWeights()
    {
        var plan = Classifiers.PositiveShare(s_rule);
        double[] weights = [.. s_labels.Select(y => y == 7 ? 1.0 : 0.0)];
        weights[1] = 1;
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.AreaUnderRocCurve);
        var failure = Assert.Throws<ArgumentException>("weights", () => Validation.SelectBest(scores.WithWeights(weights),
            [plan], Sparse, s_labels, s_split, s_options, Token));
        Assert.Contains("fold 2", failure.Message, StringComparison.Ordinal);
        var result = Validation.SelectBest(scores.WithWeights(weights, WeightUse.ScoreOnly), [plan], Sparse,
            s_labels, s_split, s_options, Token);
        Assert.True(double.IsFinite(result.Scores[0].PooledScore));
        Assert.True(double.IsNaN(result.Scores[0].Metrics[1].MeanFoldScore));
    }

    [Fact]
    public void ZeroWeightsCanRemoveTheOnlyPositiveRowFromAScore()
    {
        var plan = Classifiers.PositiveShare();
        var x = Column([1, 2, 3, 4]);
        double[] y = [0, 1, 0, 1];
        double[] weights = [1, 1, 1, 0];
        var split = Splits.FromAssignments([-1, -1, 0, 0]);
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.AreaUnderRocCurve,
            ValidationScore.AveragePrecision, ValidationScore.RSquared);
        var result = Validation.SelectBest(scores.WithWeights(weights, WeightUse.ScoreOnly), [plan], x, y, split,
            s_options, Token);
        foreach (var score in result.Scores[0].Metrics.Skip(1))
        {
            Assert.True(double.IsNaN(score.PooledScore.Value));
            Assert.Contains("weight", score.PooledScore.UndefinedReason, StringComparison.Ordinal);
        }

        var primary = new ValidationScores(ValidationScore.AreaUnderRocCurve).WithWeights(weights, WeightUse.ScoreOnly);
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(primary, [plan], x, y, split, s_options, Token));
        Assert.Contains("weight", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATieCountsAsHalfAPairEvenWhenTheWeightRatioUnderflows()
    {
        var scores = new ValidationScores(ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision)
            .WithWeights([1, 1, 1e300, 1e-100], WeightUse.ScoreOnly);
        var result = Validation.SelectBest(scores, [Classifiers.PositiveShare()], Column([1, 2, 3, 4]),
            [0, 1, 0, 1], Splits.FromAssignments([-1, -1, 0, 0]), s_options, Token);
        Assert.Equal(0.5, result.Scores[0].PooledScore);
        Assert.Equal(0, result.Scores[0].Metrics[1].PooledScore.Value);
    }

    [Fact]
    public void BadWeightsAndUnsupportedScoresFailBeforeTheSearch()
    {
        foreach (var bad in (double[])[double.NaN, -1, double.NegativeInfinity, double.PositiveInfinity])
        {
            var error = Assert.Throws<ArgumentException>("weights", () => s_scores.WithWeights([1, bad]));
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>("weights", () => s_scores.WithWeights([0, 0]));
        Assert.Throws<ArgumentException>("weights", () => s_scores.WithWeights([]));
        Assert.Throws<ArgumentOutOfRangeException>("weightUse", () => s_scores.WithWeights(s_weights, (WeightUse)99));
        var plan = new CountFits();
        Assert.Throws<ArgumentException>("weights", () => Validation.SelectBest(s_scores.WithWeights([1, 2]),
            [plan], Column(s_x), s_y, s_split, s_options, Token));
        Assert.Equal(0, plan.Fits);
        var extra = new ValidationScore("custom", Metrics.MeanAbsoluteError, BestScore.Smallest);
        var scores = new ValidationScores(ValidationScore.RSquared, extra);
        Assert.False(extra.AcceptsWeights);
        Assert.Contains("custom", Assert.Throws<NotSupportedException>(() =>
            scores.WithWeights(s_weights)).Message, StringComparison.Ordinal);
        Assert.Same(extra, scores.WithWeights(s_weights, WeightUse.FitOnly).All[1]);
    }

    private sealed class CountFits : IWeightedRegressor<MeanRegressionModel>
    {
        private int _fits;
        internal int Fits => _fits;

        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            return Regressors.Mean().Fit(features, targets, options, cancellationToken);
        }

        public MeanRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            return Regressors.Mean().FitWeighted(features, targets, weights, options, cancellationToken);
        }
    }

    private sealed class Unweighted : IRegressor<MeanRegressionModel>
    {
        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => Regressors.Mean().Fit(features, targets, options, cancellationToken);
    }

    private sealed class SparseMean : IWeightedSparseRegressor<Constant>
    {
        public Constant Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
            FitOptions? options = null, CancellationToken cancellationToken = default) =>
            new(Stats.Mean(targets));

        public Constant FitWeighted(SparseMatrix<double> features, ReadOnlySpan<double> targets, ReadOnlySpan<double> weights,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            double sum = 0, total = 0;
            for (var i = 0; i < targets.Length; i++)
            {
                sum += targets[i] * weights[i];
                total += weights[i];
            }

            return new Constant(sum / total);
        }
    }

    private sealed class Constant(double value) : ISparseRegressionModel
    {
        public int FeatureCount => 1;
        internal double Value => value;

        public double[] Predict(SparseMatrix<double> features) => [.. Enumerable.Repeat(value, features.RowCount)];

        public void PredictInto(SparseMatrix<double> features, Span<double> destination) => destination.Fill(value);
    }
}
