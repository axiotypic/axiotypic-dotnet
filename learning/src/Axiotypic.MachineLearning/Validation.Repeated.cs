// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    private static readonly ValidationScores s_defaultScores = new(ValidationScore.RootMeanSquaredError);

#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Fits a dense regressor once per split. The default score is root mean squared error.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Results by repetition, including a prediction for each test appearance of a row.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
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
            FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights),
            cancellationToken);
    }

    /// <summary>Fits a sparse regressor once per split. The default score is root mean squared error.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Results by repetition, including a prediction for each test appearance of a row.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Results by repetition, including a prediction for each test appearance of a row.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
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
        var rule = plan.LabelRule;
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, rule, features, targets, cancellationToken, scoring.FitWeights), cancellationToken, rule);
    }

    /// <summary>Fits a sparse classifier once per split. The default score is root mean squared error.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Results by repetition, including a prediction for each test appearance of a row.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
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
        var rule = plan.LabelRule;
        return RunRepeated(scoring, targets, split, options,
            FoldFitOf(plan, rule, features, targets, cancellationToken, scoring.FitWeights), cancellationToken, rule);
    }

    /// <summary>Scores the same predictions several ways, learning the words and any word weights or scales within
    /// each fold.</summary>
    /// <remarks>Use <see cref="ValidationScores.KeepModels"/> to inspect each fold's words. Text plans accept
    /// scoring weights only. The default score is root mean squared error.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Results by repetition, including a prediction for each test appearance of a row.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    public static RepeatedValidationResult<FittedTextPipeline<TModel>> CrossValidateRepeated<TModel>(
        TextRegressionPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores ?? s_defaultScores, plan, documents, targets, split,
            RejectTextFitWeights, classifier: false, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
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
        var actual = rule is null ? targets : scoring.EncodeTraining(rule, targets);
        var validation = new RepeatedRun(scoring, actual, split, FitOptions.Resolve(options), rule, nameof(split),
            cancellationToken);
        validation.Begin();
        return validation.Run(fit);
    }

    // Inner searches need the predictions of the current draw for scoring, but never return a row history.
    private sealed class PredictionHistory(int rows)
    {
        internal List<TestPrediction> Predictions { get; } = [];
        internal int[] Counts { get; } = new int[rows];

        internal void Add(int repetition, int split, int row, double value)
        {
            Predictions.Add(new TestPrediction(repetition, split, row, value));
            Counts[row]++;
        }
    }

    // A search draws and checks each repetition once. Later candidates read the same rows, even for grouped holdouts.
    private sealed class RepeatedRun(Scoring scoring, double[] targets, SplitSequence split, FitOptions run,
        LabelRule? rule, string parameter, CancellationToken cancellationToken)
    {
        private readonly List<(ulong Seed, IReadOnlyList<RowSplit> Rows)> _draws = [];
        private int _tests;

        internal int FoldCount => split.Repetitions * split.SplitsPerRepetition;

        internal void Begin(int candidates = 0, bool nested = false)
        {
            // Reject impossible result sizes before allocating any per-search arrays.
            Draw(0);
            scoring.Scores!.Progress?.Begin(FoldCount, candidates, nested);
        }

        internal (ulong Seed, IReadOnlyList<RowSplit> Rows) Draw(int repetition, bool keepPredictions = true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (repetition < _draws.Count)
            {
                return _draws[repetition];
            }

            var seed = split.SeedFor(run.Seed!.Value, repetition);
            var rows = split.DrawForSeed(targets.Length, seed, parameter);
            var variable = split.Rule?.VariableTestCount == true;
            if (keepPredictions && (repetition == 0 || variable))
            {
                var tests = rows is SplitSequence.GeneratedRows drawn ? drawn.TestCount : rows.Sum(row => (long)row.Test.Length);
                var limit = variable ? Array.MaxLength - _tests : Array.MaxLength / split.Repetitions;
                if (tests > limit)
                {
                    throw new ArgumentException("The test predictions cannot fit in a single list.", parameter);
                }

                _tests += (int)tests;
            }

            CheckTrainingRows(rows, split, targets, rule, scoring.FitWeights, repetition, parameter, cancellationToken);
            _draws.Add((seed, rows));
            return (seed, rows);
        }

        internal RepeatedValidationResult<TModel> Run<TModel>(FoldFit<TModel> fit, int? plan = null,
            RepeatedFoldSelection[]? selections = null)
        {
            var history = new PredictionHistory(targets.Length);
            ValidationRepetition<TModel>[] repetitions = [.. RunDraws(fit, plan, null, history, selections)];
            return new RepeatedValidationResult<TModel>(run.Seed!.Value, repetitions, history.Predictions,
                history.Counts, rule);
        }

        private IEnumerable<ValidationRepetition<TModel>> RunDraws<TModel>(FoldFit<TModel> fit, int? plan,
            int? search, PredictionHistory? history, RepeatedFoldSelection[]? selections)
        {
            for (var r = 0; r < split.Repetitions; r++)
            {
                var (seed, rows) = Draw(r, history is not null);
                var settings = run with { Seed = seed };
                yield return RunRepetition(r, rows, targets, scoring, settings, fit, history,
                    plan, search, selections, cancellationToken);
            }
        }

        internal (int Index, RepeatedValidationResult<TModel>? Best, RepeatedPlanScores[] Scores) Compare<TModel>(
            FoldFit<TModel>[] fits, int? search = null)
        {
            var scores = new RepeatedPlanScores[fits.Length];
            var bestIndex = 0;
            RepeatedValidationResult<TModel>? best = null;
            for (var i = 0; i < fits.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scoring.Scores!.Progress?.StartCandidate(search ?? 0, i, FoldCount);
                var report = search.HasValue ? null : Run(fits[i], i);
                var draws = report?.Repetitions ?? RunDraws(fits[i], i, search, null, null);
                scores[i] = new RepeatedPlanScores([.. draws.Select(r => new PlanScores(r.Metrics, r.Timings))],
                    report?.MeanPooledScore, report?.MeanFoldScore);
                var score = scoring.CheckScore(i, "on average over the repetitions", scores[i].ComparedValue);
                if (i == 0 || IsBetter(scoring.Best, score, scores[bestIndex].ComparedValue))
                {
                    bestIndex = i;
                    best = report;
                }
            }

            return (bestIndex, best, scores);
        }
    }

    private static void CheckTrainingRows(IReadOnlyList<RowSplit> rows, SplitSequence split, double[] targets,
        LabelRule? rule, double[]? weights, int repetition, string parameter, CancellationToken cancellationToken)
    {
        if (rows is SplitSequence.AssignedRows drawn)
        {
            CheckFolds(rule, targets, drawn.Assignments, split.Rule!, weights, parameter);
            return;
        }

        if (weights is null && rule is null)
        {
            return;
        }

        // Both boundaries move forward. Remember the last usable row of each class so overlapping histories
        // need one scan in total, without allocating the training and test arrays for every split.
        if (rows is IForwardRows forward)
        {
            var next = 0;
            var lastPositive = -1;
            var lastNegative = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (start, end) = forward.TrainingRange(i);
                for (next = Math.Max(start, next); next < end; next++)
                {
                    if (weights?[next] == 0)
                    {
                        continue;
                    }

                    if (rule is not null && targets[next] == 1)
                    {
                        lastPositive = next;
                    }
                    else
                    {
                        lastNegative = next;
                    }
                }

                Check(i, lastPositive >= start, lastNegative >= start);
            }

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

            Check(i, positives > 0, count > positives);
        }

        void Check(int i, bool hasPositive, bool hasNegative)
        {
            if (!hasPositive && !hasNegative)
            {
                throw new ArgumentException($"Every training row of repetition {repetition}, split {i} has weight 0.",
                    nameof(weights));
            }

            if (rule is not null && (!hasPositive || !hasNegative))
            {
                var missing = hasPositive ? rule.NegativeLabel : rule.PositiveLabel;
                var weight = weights is null ? "" : " with positive weight";
                throw new ArgumentException($"The training rows of repetition {repetition}, split {i} have no examples "
                    + $"of class {missing.ToString(System.Globalization.CultureInfo.InvariantCulture)}{weight}.",
                    weights is null ? parameter : nameof(weights));
            }
        }
    }

    private static ValidationRepetition<TModel> RunRepetition<TModel>(int repetition, IReadOnlyList<RowSplit> rows,
        double[] targets, Scoring scoring, FitOptions run, FoldFit<TModel> fit, PredictionHistory? history,
        int? plan, int? search, RepeatedFoldSelection[]? selections, CancellationToken cancellationToken)
    {
        var details = new ScoreRun(scoring.Scores!, rows.Count, comparing: plan.HasValue && !scoring.IsCurve,
            curve: scoring.IsCurve);
        var models = scoring.KeepModels && search is null ? new TModel[rows.Count] : null;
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
                history?.Add(repetition, i, row, value);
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
        if (plan.HasValue)
        {
            scoring.Score(plan, $"on the pooled rows of repetition {repetition}", Pool, cancellationToken);
        }
        else
        {
            Pool();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ValidationRepetition<TModel>(run.Seed!.Value, rows, details.Results(), models ?? [], details.Timings ?? []);

        double Pool() => Measure(RowWeights.Select(targets, heldOut), RowWeights.Select(pooled, heldOut), heldOut, null);

        double Measure(double[] actual, double[] predicted, int[] indices, int? fold, bool training = false)
        {
            try
            {
                var weights = scoring.ScoreWeights is { } source ? RowWeights.Select(source, indices) : null;
                return details.Measure(actual, predicted, weights, fold, training, cancellationToken);
            }
            catch (Exception error) when (selections is not null
                && (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested))
            {
                var place = fold is { } i
                    ? $"split {i} for the plan at index {selections[repetition * rows.Count + i].BestIndex}"
                    : "the pooled predictions";
                var side = training ? "training " : "";
                throw new InvalidOperationException(
                    $"Scoring {side}rows in outer repetition {repetition}, {place} failed: {error.Message}", error);
            }
        }

        void Evaluate(int i)
        {
            if (plan.HasValue)
            {
                scoring.Score(plan, $"on repetition {repetition}, split {i}", () => FitAndScore(i), cancellationToken);
            }
            else
            {
                FitAndScore(i);
            }

            scoring.Scores!.Progress?.CompleteFold(plan.HasValue ? search ?? 0 : null);
        }

        double FitAndScore(int i)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var split = rows[i];
            var training = RowWeights.Select(targets, split.Training);
            // Each outer search has a unique progress slot. Timings still use the index within this draw.
            var index = selections is null ? i : repetition * rows.Count + i;
            var measurements = details.StartFold(i, selections is null ? null : scoring.Scores!.Progress, index);
            var (model, predicted) = fit(index, split.Training, training, split.Test, settings, measurements);
            cancellationToken.ThrowIfCancellationRequested();
            tests[i] = split.Test;
            estimates[i] = predicted;
            if (models is not null)
            {
                models[i] = model;
            }

            var value = Measure(RowWeights.Select(targets, split.Test), predicted, split.Test, i);
            if (measurements?.TrainingPredictions is { } fitted)
            {
                Measure(training, fitted, split.Training, i, training: true);
            }

            return value;
        }
    }
}
