// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and input types distinguish the overloads.
    /// <summary>Scores dense regression at each setting on the same splits, without choosing a winner.</summary>
    /// <remarks>Builds one plan per setting in draw order. Each fit scores both training and test rows.</remarks>
    /// <typeparam name="TSetting">Type of a setting on the curve.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each setting in draw order.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for the plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<TSetting, TModel> ValidationCurve<TSetting, TModel>(
        ValidationScores scores, SearchSpace<TSetting> space, Func<TSetting, IRegressor<TModel>> plan,
        Tensor<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSetting : notnull
        where TModel : IRegressionModel
        => SettingCurve(scores, space, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores sparse regression at each setting on the same splits, without choosing a winner.</summary>
    /// <remarks>Builds one plan per setting in draw order. Each fit scores both training and test rows.</remarks>
    /// <typeparam name="TSetting">Type of a setting on the curve.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each setting in draw order.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for the plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<TSetting, TModel> ValidationCurve<TSetting, TModel>(
        ValidationScores scores, SearchSpace<TSetting> space, Func<TSetting, ISparseRegressor<TModel>> plan,
        SparseMatrix<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSetting : notnull
        where TModel : ISparseRegressionModel
        => SettingCurve(scores, space, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores dense binary classification at each setting on the same splits, without choosing a winner.</summary>
    /// <remarks>Builds one plan per setting in draw order. Each fit scores both training and test rows.</remarks>
    /// <typeparam name="TSetting">Type of a setting on the curve.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each setting in draw order.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for the plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<TSetting, TModel> ValidationCurve<TSetting, TModel>(
        ValidationScores scores, SearchSpace<TSetting> space, Func<TSetting, IBinaryClassifier<TModel>> plan,
        Tensor<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSetting : notnull
        where TModel : IBinaryClassificationModel
        => SettingCurve(scores, space, plan, split, options, classifier: true,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores sparse binary classification at each setting on the same splits, without choosing a winner.</summary>
    /// <remarks>Builds one plan per setting in draw order. Each fit scores both training and test rows.</remarks>
    /// <typeparam name="TSetting">Type of a setting on the curve.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each setting in draw order.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for the plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<TSetting, TModel> ValidationCurve<TSetting, TModel>(
        ValidationScores scores, SearchSpace<TSetting> space, Func<TSetting, ISparseBinaryClassifier<TModel>> plan,
        SparseMatrix<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSetting : notnull
        where TModel : ISparseBinaryClassificationModel
        => SettingCurve(scores, space, plan, split, options, classifier: true,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores text regression at each setting on the same splits, without choosing a winner.</summary>
    /// <remarks>Builds one plan per setting in draw order. Each fit scores both training and test rows.</remarks>
    /// <typeparam name="TSetting">Type of a setting on the curve.</typeparam>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each setting in draw order.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for the plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<TSetting, FittedTextPipeline<TModel>> ValidationCurve<TSetting, TModel>(
        ValidationScores scores, SearchSpace<TSetting> space, Func<TSetting, TextRegressionPipeline<TModel>> plan,
        IReadOnlyList<string> documents, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSetting : notnull
        where TModel : ISparseRegressionModel
        => SettingCurve(scores, space, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, documents, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores dense regression on nested training subsets with fixed test rows.</summary>
    /// <remarks>Supply increasing fractions in (0, 1]. Round up to whole rows or groups. Forward splits use the
    /// most recent whole time points. Every point includes training scores. Equal rounded sizes are kept.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="fractions">Increasing shares of each training set, above zero and at most one.</param>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each fraction, including fractions that give the same subset
    /// size.</returns>
    /// <exception cref="ArgumentException">The inputs or fractions are invalid or a subset cannot train the plan.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<double, TModel> LearningCurve<TModel>(
        ValidationScores scores, IReadOnlyList<double> fractions, IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => SizeCurve(scores, fractions, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores sparse regression on nested training subsets with fixed test rows.</summary>
    /// <remarks>Supply increasing fractions in (0, 1]. Round up to whole rows or groups. Forward splits use the
    /// most recent whole time points. Every point includes training scores. Equal rounded sizes are kept.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="fractions">Increasing shares of each training set, above zero and at most one.</param>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each fraction, including fractions that give the same subset
    /// size.</returns>
    /// <exception cref="ArgumentException">The inputs or fractions are invalid or a subset cannot train the plan.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<double, TModel> LearningCurve<TModel>(
        ValidationScores scores, IReadOnlyList<double> fractions, ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SizeCurve(scores, fractions, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores dense binary classification on nested training subsets with fixed test rows.</summary>
    /// <remarks>Supply increasing fractions in (0, 1]. Round up to whole rows or groups. Forward splits use the
    /// most recent whole time points. Every point includes training scores. Equal rounded sizes are kept.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="fractions">Increasing shares of each training set, above zero and at most one.</param>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each fraction, including fractions that give the same subset
    /// size.</returns>
    /// <exception cref="ArgumentException">The inputs or fractions are invalid or a subset cannot train the plan.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<double, TModel> LearningCurve<TModel>(
        ValidationScores scores, IReadOnlyList<double> fractions, IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => SizeCurve(scores, fractions, plan, split, options, classifier: true,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores sparse binary classification on nested training subsets with fixed test rows.</summary>
    /// <remarks>Supply increasing fractions in (0, 1]. Round up to whole rows or groups. Forward splits use the
    /// most recent whole time points. Every point includes training scores. Equal rounded sizes are kept.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="fractions">Increasing shares of each training set, above zero and at most one.</param>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each fraction, including fractions that give the same subset
    /// size.</returns>
    /// <exception cref="ArgumentException">The inputs or fractions are invalid or a subset cannot train the plan.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<double, TModel> LearningCurve<TModel>(
        ValidationScores scores, IReadOnlyList<double> fractions, ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SizeCurve(scores, fractions, plan, split, options, classifier: true,
            (plans, scoring) => Candidates(plans, features, targets, scoring, cancellationToken), cancellationToken);

    /// <summary>Scores text regression on nested training subsets with fixed test rows.</summary>
    /// <remarks>Supply increasing fractions in (0, 1]. Round up to whole rows or groups. Forward splits use the
    /// most recent whole time points. Every point includes training scores. Equal rounded sizes are kept.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to compute on training and test rows.</param>
    /// <param name="fractions">Increasing shares of each training set, above zero and at most one.</param>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Training and test partitions shared by all points.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Training and test results for each fraction, including fractions that give the same subset
    /// size.</returns>
    /// <exception cref="ArgumentException">The inputs or fractions are invalid or a subset cannot train the plan.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Preparing a plan, fitting or scoring failed.</exception>
    public static CurveResult<double, FittedTextPipeline<TModel>> LearningCurve<TModel>(
        ValidationScores scores, IReadOnlyList<double> fractions, TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SizeCurve(scores, fractions, plan, split, options, classifier: false,
            (plans, scoring) => Candidates(plans, documents, targets, scoring, cancellationToken), cancellationToken);

#pragma warning restore RS0026

    private static CurveResult<TSetting, TModel> SettingCurve<TSetting, TPlan, TModel>(ValidationScores scores,
        SearchSpace<TSetting> space, Func<TSetting, TPlan> plan, SplitSequence split, FitOptions? options,
        bool classifier, Func<TPlan[], Scoring, PlanSearch<TModel>> candidates, CancellationToken cancellationToken)
        where TSetting : notnull
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(space);
        CheckCurveSize(space.Count, split, nameof(space));
        var (settings, plans, scoring, run) = PreparePlans(new Scoring(scores, classifier), space, plan, options,
            cancellationToken);
        return candidates(plans, scoring).Curve(settings, split, run);
    }

    private static CurveResult<double, TModel> SizeCurve<TPlan, TModel>(ValidationScores scores,
        IReadOnlyList<double> fractions, TPlan plan, SplitSequence split, FitOptions? options, bool classifier,
        Func<TPlan[], Scoring, PlanSearch<TModel>> candidates, CancellationToken cancellationToken)
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(fractions);
        CheckCurveSize(fractions.Count, split, nameof(fractions));
        cancellationToken.ThrowIfCancellationRequested();
        double[] sizes = [.. fractions];
        var previous = 0.0;
        foreach (var fraction in sizes)
        {
            if (!(fraction > previous && fraction <= 1))
            {
                throw new ArgumentException("Supply increasing fractions above zero and at most one.", nameof(fractions));
            }

            previous = fraction;
        }

        var scoring = new Scoring(scores, classifier)
        {
            DescribeSettings = i => $"training fraction {sizes[i]}",
        };
        return candidates([plan], scoring).Curve(sizes, split, FitOptions.Resolve(options), sizes);
    }

    private static void CheckCurveSize(int points, SplitSequence split, string parameter)
    {
        ArgumentNullException.ThrowIfNull(split);
        if (points < 1 || points > Array.MaxLength / split.Repetitions / split.SplitsPerRepetition)
        {
            throw new ArgumentException("Supply at least one point and at most Array.MaxLength fits in total.", parameter);
        }
    }

    private sealed partial class PlanSearch<TModel>
    {
        internal CurveResult<TSetting, TModel> Curve<TSetting>(IReadOnlyList<TSetting> settings, SplitSequence split,
            FitOptions run, double[]? fractions = null)
        {
            var measures = scoring with { IsCurve = true };
            var validation = new RepeatedRun(measures, targets, split, run, rule, nameof(split), cancellationToken);
            var progress = measures.Scores!.Progress;
            progress?.Begin(validation.FoldCount, settings.Count);
            var points = new CurvePoint<TSetting, TModel>[settings.Count];
            for (var i = 0; i < points.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.StartCandidate(0, i, validation.FoldCount);
                var fit = fits[fractions is null ? i : 0];
                var repetitions = new ValidationRepetition<TModel>[split.Repetitions];
                for (var r = 0; r < repetitions.Length; r++)
                {
                    var (seed, rows) = validation.Draw(r, keepPredictions: false);
                    if (fractions is not null && fractions[i] < 1)
                    {
                        rows = new TrainingSubsets(rows, fractions[i], seed);
                        // Every larger set contains the smallest. Only that point needs an extra class and weight check.
                        if (i == 0)
                        {
                            CheckTrainingRows(rows, split, targets, rule, measures.FitWeights, r,
                                nameof(fractions), cancellationToken);
                        }
                    }

                    repetitions[r] = RunRepetition(r, rows, targets, measures, run with { Seed = seed }, fit,
                        history: null, plan: i, search: null, selections: null, cancellationToken);
                }

                points[i] = new CurvePoint<TSetting, TModel>(settings[i], repetitions);
            }

            return new CurveResult<TSetting, TModel>(run.Seed!.Value, points, rule);
        }
    }

    // Retain the draw and fraction. Storing a copy of every growing history would take quadratic space.
    private sealed class TrainingSubsets(IReadOnlyList<RowSplit> rows, double fraction, ulong seed)
        : SplitSequence.GeneratedRows
    {
        public override int Count => rows.Count;
        internal override long TestCount => rows is SplitSequence.GeneratedRows generated
            ? generated.TestCount : rows.Sum(row => (long)row.Test.Length);

        public override RowSplit this[int index] => rows[index].Subset(fraction, seed, index);
    }
}
