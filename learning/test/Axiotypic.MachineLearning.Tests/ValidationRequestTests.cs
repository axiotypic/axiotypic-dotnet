// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Checks the ways to ask for scores and fold models. ValidationRequestTests.fs has the same checks in F#.</summary>
public sealed class ValidationRequestTests
{
    private const string DefaultName = nameof(Metrics.RootMeanSquaredError);

    private static readonly double[] s_hours = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly double[] s_marks = [3, 1, 4, 1, 5, 9, 2, 6];
    private static readonly double[] s_passed = [0, 1, 0, 1, 0, 1, 1, 0];
    private static readonly string[] s_notes = ["red", "blue", "red blue", "blue", "red", "red red", "blue", "red blue"];
    private static readonly double[] s_weights = [1, 2, 0, 1, 3, 1, 0, 2];

    private static readonly Tensor<double> s_dense = Tensor.Create(s_hours, [8, 1]);
    private static readonly SparseMatrix<double> s_sparse =
        SparseMatrix.FromCompressedRows<double>(8, 1, [0, 1, 2, 3, 4, 5, 6, 7, 8], [0, 0, 0, 0, 0, 0, 0, 0], s_hours);

    // Row 7 is for training only.
    private static readonly ValidationSplit s_split = Splits.FromAssignments([0, 0, 1, 1, 2, 2, 2, -1]);
    private static readonly FitOptions s_options = new() { Seed = 42 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TextRegressionPipeline<SparseRidgeRegressionModel> TextPlan =>
        TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(1));

    [Fact]
    public void ADefaultReportNamesItsMeasureAndADelegateStaysUnnamed()
    {
        var (ridge, sparseRidge, classifier) = (Regressors.Ridge(1), Regressors.SparseRidge(1), Classifiers.Logistic(1));
        RegressionMetric metric = Metrics.RootMeanSquaredError;
        Check(Validation.CrossValidate(ridge, s_dense, s_marks, s_split, s_options, Token),
            Validation.CrossValidate(ridge, s_dense, s_marks, s_split, metric, s_options, Token));
        Check(Validation.CrossValidate(sparseRidge, s_sparse, s_marks, s_split, s_options, Token),
            Validation.CrossValidate(sparseRidge, s_sparse, s_marks, s_split, metric, s_options, Token));
        Check(Validation.CrossValidate(TextPlan, s_notes, s_marks, s_split, s_options, Token),
            Validation.CrossValidate(TextPlan, s_notes, s_marks, s_split, metric, s_options, Token));
        Check(Validation.CrossValidate(classifier, s_dense, s_passed, s_split, s_options, Token),
            Validation.CrossValidate(classifier, s_dense, s_passed, s_split, metric, s_options, Token));
        Check(Validation.CrossValidate(classifier, s_sparse, s_passed, s_split, s_options, Token),
            Validation.CrossValidate(classifier, s_sparse, s_passed, s_split, metric, s_options, Token));
        Check(Validation.CrossValidateWithModels(ridge, s_dense, s_marks, s_split, s_options, Token),
            Validation.CrossValidateWithModels(ridge, s_dense, s_marks, s_split, metric, s_options, Token));
        Check(Validation.CrossValidateWithModels(sparseRidge, s_sparse, s_marks, s_split, s_options, Token),
            Validation.CrossValidateWithModels(sparseRidge, s_sparse, s_marks, s_split, metric, s_options, Token));
    }

    [Theory]
    [InlineData(WeightUse.FitAndScore)]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    public void ADefaultWeightedReportNamesItsMeasure(WeightUse use)
    {
        WeightedRegressionMetric metric = Metrics.RootMeanSquaredError;
        Check(Validation.CrossValidateWeighted(Regressors.Ridge(1), s_dense, s_marks, s_weights, s_split, null, use,
                s_options, Token),
            Validation.CrossValidateWeighted(Regressors.Ridge(1), s_dense, s_marks, s_weights, s_split, metric, use,
                s_options, Token));
        Check(Validation.CrossValidateWeighted(Classifiers.Logistic(1), s_dense, s_passed, s_weights, s_split, null, use,
                s_options, Token),
            Validation.CrossValidateWeighted(Classifiers.Logistic(1), s_dense, s_passed, s_weights, s_split, metric, use,
                s_options, Token));
    }

    [Fact]
    public void ADefaultWeightedReportSaysWhyAFoldHasNoScore()
    {
        double[] weights = [1, 1, 0, 0, 1, 1, 1, 1];
        var report = Validation.CrossValidateWeighted(Regressors.Mean(), s_dense, s_marks, weights, s_split,
            cancellationToken: Token);
        Assert.True(double.IsNaN(report.FoldScores[1]));
        Assert.Contains("RootMeanSquaredError is undefined for fold 1. Every row being scored has weight 0.",
            report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDefaultScoreOfAClassifierIsTheRootOfTheBrierScore()
    {
        var plan = Classifiers.Logistic(1);
        var byDefault = Validation.CrossValidate(plan, s_dense, s_passed, s_split, s_options, Token);
        var brier = Validation.CrossValidate(new ValidationScores(ValidationScore.BrierScore), plan, s_dense, s_passed,
            s_split, s_options, Token);
        Assert.Equal(DefaultName, Headings(byDefault)[1]);
        Assert.Equal(nameof(Metrics.BrierScore), Headings(brier)[1]);
        Assert.Equal(brier.PooledScore, byDefault.PooledScore * byDefault.PooledScore, 1e-15);
    }

    [Fact]
    public void KeepingModelsChangesNothingElse()
    {
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
        var brier = new ValidationScores(ValidationScore.BrierScore);
        var textClassifier = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(1));

        CheckKept(scores, request => Validation.CrossValidate(request, Regressors.Ridge(1), s_dense, s_marks, s_split,
            s_options, Token), (model, row) => model.Predict(Row(row))[0]);
        CheckKept(scores, request => Validation.CrossValidate(request, Regressors.SparseRidge(1), s_sparse, s_marks,
            s_split, s_options, Token), (model, row) => model.Predict(s_sparse.SelectRows([row]))[0]);
        CheckKept(scores, request => Validation.CrossValidate(request, TextPlan, s_notes, s_marks, s_split, s_options,
            Token), (model, row) => model.Predict([s_notes[row]])[0]);
        CheckKept(brier, request => Validation.CrossValidate(request, Classifiers.Logistic(1), s_dense, s_passed, s_split,
            s_options, Token), (model, row) => model.PredictProbabilities(Row(row))[0]);
        CheckKept(brier, request => Validation.CrossValidate(request, Classifiers.Logistic(1), s_sparse, s_passed, s_split,
            s_options, Token), (model, row) => model.PredictProbabilities(s_sparse.SelectRows([row]))[0]);
        CheckKept(brier, request => Validation.CrossValidate(textClassifier, request, s_notes, s_passed, s_split, s_options,
            Token), (model, row) => model.PredictProbabilities([s_notes[row]])[0]);

        // The two calls that always keep models.
        CheckModels(Validation.CrossValidateWithModels(Regressors.Ridge(1), s_dense, s_marks, s_split, s_options, Token),
            (model, row) => model.Predict(Row(row))[0]);
        CheckModels(Validation.CrossValidateWithModels(Regressors.SparseRidge(1), s_sparse, s_marks, s_split, s_options,
            Token), (model, row) => model.Predict(s_sparse.SelectRows([row]))[0]);
    }

    // Each call is here because it must compile. The overloads for a classifier and for KFoldSplit have lower priorities.
    [Fact]
    public void EveryWayToWriteACallStillCompiles()
    {
        var (ridge, sparseRidge, classifier) = (Regressors.Ridge(1), Regressors.SparseRidge(1), Classifiers.Logistic(1));
        var split = Splits.KFold(2, shuffle: false);
        ValidationSplit general = split;
#pragma warning disable xUnit1051 // These calls leave the token out to check which overload they select.
        CrossValidationResult[] named =
        [
            Validation.CrossValidate(ridge, s_dense, s_marks, split),
            Validation.CrossValidate(ridge, s_dense, s_marks, general),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, null),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, new()),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, new() { Seed = 1 }),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, Token),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, null, Token),
            Validation.CrossValidate(plan: ridge, features: s_dense, targets: s_marks, split: split, options: s_options,
                cancellationToken: Token),
            Validation.CrossValidate(sparseRidge, s_sparse, s_marks, split, null),
            Validation.CrossValidate(sparseRidge, s_sparse, s_marks, split, new()),
            Validation.CrossValidate(TextPlan, s_notes, s_marks, split, null),
            Validation.CrossValidate(TextPlan, s_notes, s_marks, split, new()),
            Validation.CrossValidate(classifier, s_dense, s_passed, split, null),
            Validation.CrossValidate(classifier, s_dense, s_passed, split, new()),
            Validation.CrossValidate(classifier, s_sparse, s_passed, split, cancellationToken: Token),
            Validation.CrossValidateWithModels(ridge, s_dense, s_marks, split, null),
            Validation.CrossValidateWithModels(ridge, s_dense, s_marks, split, new()),
            Validation.CrossValidateWithModels(sparseRidge, s_sparse, s_marks, split, options: s_options),
            Validation.CrossValidate(scores: new(ValidationScore.RootMeanSquaredError), plan: ridge, features: s_dense,
                targets: s_marks, split: split),
        ];
        CrossValidationResult[] unnamed =
        [
            Validation.CrossValidate(ridge, s_dense, s_marks, split, Metrics.RootMeanSquaredError),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, Metrics.RootMeanSquaredError, null),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, Metrics.RootMeanSquaredError, new()),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, Metrics.RootMeanSquaredError, null, Token),
            Validation.CrossValidate(ridge, s_dense, s_marks, split, metric: Metrics.RootMeanSquaredError),
            Validation.CrossValidate(sparseRidge, s_sparse, s_marks, split, Metrics.RootMeanSquaredError, new()),
            Validation.CrossValidate(TextPlan, s_notes, s_marks, split, Metrics.RootMeanSquaredError, new()),
            Validation.CrossValidate(classifier, s_dense, s_passed, split, Metrics.RootMeanSquaredError, new()),
            Validation.CrossValidateWithModels(ridge, s_dense, s_marks, split, Metrics.RootMeanSquaredError, null),
        ];
#pragma warning restore xUnit1051
        Assert.All(named, report => Assert.Equal(DefaultName, Assert.Single(report.Metrics).Score.Name));
        Assert.All(unnamed, report => Assert.Empty(report.Metrics));
    }

    private static Tensor<double> Row(int row) => Tensor.Create(new[] { s_hours[row] }, [1, 1]);

    private static void Check(CrossValidationResult byDefault, CrossValidationResult byDelegate)
    {
        var metric = Assert.Single(byDefault.Metrics);
        Assert.Same(ValidationScore.RootMeanSquaredError, metric.Score);
        Assert.Equal(["Fold", DefaultName], Headings(byDefault));
        Assert.Equal(byDefault.FoldScores, metric.FoldScores.Select(score => score.Value));
        Assert.Equal(byDefault.PooledScore, metric.PooledScore.Value);

        Assert.Empty(byDelegate.Metrics);
        Assert.Equal(["Fold", "Score"], Headings(byDelegate));
        Assert.Equal(byDelegate.GetType(), byDefault.GetType());
        CheckSame(byDelegate, byDefault);
    }

    private static void CheckKept<TModel>(ValidationScores scores, Func<ValidationScores, CrossValidationResult<TModel>> run,
        Func<TModel, int, double> predict)
    {
        var plain = run(scores);
        var kept = run(new(scores.Primary) { KeepModels = true });
        Assert.Empty(plain.FoldModels);
        CheckSame(plain, kept);
        CheckModels(kept, predict);
    }

    private static void CheckModels<TModel>(CrossValidationResult<TModel> kept, Func<TModel, int, double> predict)
    {
        Assert.Equal(s_split.Folds, kept.FoldModels.Count);
        for (var row = 0; row < kept.Predictions.Count; row++)
        {
            if (kept.FoldAssignments[row] is var fold and >= 0)
            {
                Assert.Equal(kept.Predictions[row], predict(kept.FoldModels[fold], row), 1e-14);
            }
            else
            {
                Assert.True(double.IsNaN(kept.Predictions[row]));
            }
        }
    }

    // Exact equality. NaN equals NaN here.
    private static void CheckSame(CrossValidationResult expected, CrossValidationResult actual)
    {
        Assert.Equal(expected.Seed, actual.Seed);
        Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
        Assert.Equal(expected.Predictions, actual.Predictions);
        Assert.Equal(expected.FoldScores, actual.FoldScores);
        Assert.Equal(expected.MeanFoldScore, actual.MeanFoldScore);
        Assert.Equal(expected.PooledScore, actual.PooledScore);
    }

    private static string[] Headings(CrossValidationResult report) =>
        [.. Assert.IsType<TableBlock>(Assert.Single(report.ToContent(ContentOptions.Default).Blocks)).Columns
            .Select(column => column.Text.ToString())];
}
