// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

public static partial class Validation
{
    private static readonly ValidationScores s_defaultScores = new(ValidationScore.RootMeanSquaredError);

#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Fits a dense regressor once per split. The default score is root mean squared error.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static RepeatedValidationResult<TModel> CrossValidateRepeated<TModel>(
        IRegressor<TModel> plan, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
    {
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, features, targets, split,
            RequireWeightedFit, classifier: false, cancellationToken);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, features, cancellationToken, bindRows: true, fitWeights: scoring.FitWeights),
            cancellationToken);
    }

    /// <summary>Fits a sparse regressor once per split. The default score is root mean squared error.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static RepeatedValidationResult<TModel> CrossValidateRepeated<TModel>(
        ISparseRegressor<TModel> plan, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, features, targets, split,
            RequireWeightedFit, classifier: false, cancellationToken);
        SparseData.ValidateTraining(features, targets, plan.AcceptsMissingFeatures);
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken);
    }

    /// <summary>Fits a dense classifier once per split. The default score is root mean squared error.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static RepeatedValidationResult<TModel> CrossValidateRepeated<TModel>(
        IBinaryClassifier<TModel> plan, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
    {
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, features, targets, split,
            RequireWeightedFit, classifier: true, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken, plan.LabelRule);
    }

    /// <summary>Fits a sparse classifier once per split. The default score is root mean squared error.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static RepeatedValidationResult<TModel> CrossValidateRepeated<TModel>(
        ISparseBinaryClassifier<TModel> plan, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, features, targets, split,
            RequireWeightedFit, classifier: true, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, plan.AcceptsMissingFeatures);
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken, plan.LabelRule);
    }

    /// <summary>Scores the same predictions several ways, learning the words and any scales within each fold.</summary>
    /// <remarks>Use <see cref="ValidationScores.KeepModels"/> to inspect each fold's words. Text plans accept
    /// scoring weights only. The default score is root mean squared error.</remarks>
    public static RepeatedValidationResult<FittedTextPipeline<TModel>> CrossValidateRepeated<TModel>(
        TextRegressionPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, documents, targets, split,
            RejectTextFitWeights, classifier: false, cancellationToken);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        return RunRepeated(scoring, targets, split, options, FoldFitOf(plan, all, cancellationToken), cancellationToken);
    }
#pragma warning restore RS0026

    internal static RepeatedValidationResult<TModel> RunUnweightedRegression<TModel>(double[] targets,
        SplitSequence split, ValidationScores? scores, FitOptions? options, FoldFit<TModel> fit,
        CancellationToken cancellationToken)
    {
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: false);
        if (scoring.FitWeights is not null || scoring.ScoreWeights is not null)
        {
            throw new NotSupportedException("This plan does not support fitting or scoring with weights.");
        }

        return RunRepeated(scoring, targets, split, options, fit, cancellationToken);
    }

    private static RepeatedValidationResult<TModel> RunRepeated<TModel>(Scoring scoring, double[] targets,
        SplitSequence split, FitOptions? options, FoldFit<TModel> fit, CancellationToken cancellationToken,
        LabelRule? rule = null)
    {
        var run = FitOptions.Resolve(options);
        var seed = run.Seed!.Value;
        var actual = rule is null ? targets : scoring.EncodeTraining(rule, targets);
        var predictions = new List<TestPrediction>();
        var counts = new int[targets.Length];
        var repetitions = new List<ValidationRepetition<TModel>>();
        var progress = scoring.Scores!.Progress;
        for (var r = 0; r < split.Repetitions; r++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var localSeed = split.SeedFor(seed, r);
            var rows = split.DrawForSeed(targets.Length, localSeed, nameof(split));
            // Check the whole result before fitting when every draw tests the same number of rows.
            var variable = split.Rule?.VariableTestCount == true;
            if (r == 0 || variable)
            {
                var tests = rows is SplitSequence.AssignedRows drawn ? drawn.TestCount : rows.Sum(row => (long)row.Test.Length);
                var limit = variable ? Array.MaxLength - predictions.Count : Array.MaxLength / split.Repetitions;
                if (tests > limit)
                {
                    throw new ArgumentException("The test predictions cannot fit in a single list.", nameof(split));
                }
            }

            CheckTrainingRows(rows, split, actual, rule, scoring.FitWeights, r, cancellationToken);
            if (r == 0)
            {
                progress?.Begin(split.Repetitions * split.SplitsPerRepetition);
            }

            var settings = run with { Seed = localSeed };
            repetitions.Add(RunRepetition(r, rows, actual, scoring, settings, fit, predictions, counts, cancellationToken));
        }

        return new RepeatedValidationResult<TModel>(seed, [.. repetitions], predictions, counts);
    }

    private static void CheckTrainingRows(IReadOnlyList<RowSplit> rows, SplitSequence split, double[] targets,
        LabelRule? rule, double[]? weights, int repetition, CancellationToken cancellationToken)
    {
        if (rows is SplitSequence.AssignedRows drawn)
        {
            if (rule is null)
            {
                CheckFoldWeights(weights, drawn.Assignments, rows.Count);
            }
            else
            {
                CheckFoldLabels(rule, targets, drawn.Assignments, split.Rule!, weights, nameof(split));
            }

            return;
        }

        if (weights is null && rule is null)
        {
            return;
        }

        // A class or a positive weight on an omitted row cannot make a training set usable.
        for (var i = 0; i < rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = 0;
            var positives = 0;
            foreach (var row in rows[i].Training)
            {
                if (weights?[row] == 0)
                {
                    continue;
                }

                count++;
                if (rule is not null && targets[row] == 1)
                {
                    positives++;
                }
            }

            if (count == 0)
            {
                throw new ArgumentException($"Every training row of repetition {repetition}, split {i} has weight 0.",
                    nameof(weights));
            }

            if (rule is not null && (positives == 0 || positives == count))
            {
                var missing = positives == 0 ? rule.PositiveLabel : rule.NegativeLabel;
                var weight = weights is null ? "" : " with positive weight";
                throw new ArgumentException($"The training rows of repetition {repetition}, split {i} have no examples "
                    + $"of class {missing.ToString(System.Globalization.CultureInfo.InvariantCulture)}{weight}.",
                    weights is null ? nameof(split) : nameof(weights));
            }
        }
    }

    private static ValidationRepetition<TModel> RunRepetition<TModel>(int repetition, IReadOnlyList<RowSplit> rows,
        double[] targets, Scoring scoring, FitOptions run, FoldFit<TModel> fit, List<TestPrediction> predictions,
        int[] counts, CancellationToken cancellationToken)
    {
        var details = new ScoreRun(scoring.Scores!, rows.Count, comparing: false);
        var models = scoring.KeepModels ? new TModel[rows.Count] : null;
        var tests = new int[rows.Count][];
        var estimates = new double[rows.Count][];
        var settings = run with { MaxDegreeOfParallelism = 1 };
        RunFoldJobs(rows.Count, run.MaxDegreeOfParallelism, Evaluate, cancellationToken);

        // Workers write separate arrays. Combine them in split order even if the same row occurs several times.
        var pooled = new double[targets.Length];
        var seen = new bool[targets.Length];
        var duplicates = new Dictionary<int, List<double>>(SeededEqualityComparer<int>.Instance);
        for (var i = 0; i < rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var j = 0; j < tests[i].Length; j++)
            {
                var row = tests[i][j];
                var value = estimates[i][j];
                predictions.Add(new TestPrediction(repetition, i, row, value));
                counts[row]++;
                if (!seen[row])
                {
                    seen[row] = true;
                    pooled[row] = value;
                }
                else
                {
                    if (!duplicates.TryGetValue(row, out var values))
                    {
                        duplicates.Add(row, values = [pooled[row]]);
                    }

                    values.Add(value);
                }
            }
        }

        foreach (var (row, values) in duplicates)
        {
            pooled[row] = CrossValidationResult.Mean([.. values]);
        }

        int[] heldOut = [.. Enumerable.Range(0, targets.Length).Where(row => seen[row])];
        Measure(RowWeights.Select(targets, heldOut), RowWeights.Select(pooled, heldOut), heldOut, null);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValidationRepetition<TModel>(run.Seed!.Value, rows, details.Results(), models ?? [], details.Timings ?? []);

        void Measure(double[] actual, double[] predicted, int[] indices, int? fold, bool training = false)
        {
            var weights = scoring.ScoreWeights is { } source ? RowWeights.Select(source, indices) : null;
            details.Measure(actual, predicted, weights, fold, training, cancellationToken);
        }

        void Evaluate(int i)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var split = rows[i];
            var training = RowWeights.Select(targets, split.Training);
            var measurements = details.StartFold(i, null);
            var (model, predicted) = fit(i, split.Training, training, split.Test, settings, measurements);
            cancellationToken.ThrowIfCancellationRequested();
            tests[i] = split.Test;
            estimates[i] = predicted;
            if (models is not null)
            {
                models[i] = model;
            }

            Measure(RowWeights.Select(targets, split.Test), predicted, split.Test, i);
            if (measurements?.TrainingPredictions is { } fitted)
            {
                Measure(training, fitted, split.Training, i, training: true);
            }

            scoring.Scores!.Progress?.CompleteFold(null);
        }
    }
}
