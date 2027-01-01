// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan factory and feature types distinguish the overloads.
    /// <summary>Compares dense regressors from typed settings and refits the winner on all rows.</summary>
    /// <remarks>The first candidate wins a tie. Use nested evaluation for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IRegressor<TModel>> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : IRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            Candidates(plans, features, targets, scoring, cancellationToken)
                .Select(split, run), cancellationToken);

    /// <summary>Compares sparse regressors from typed settings and refits the winner on all rows.</summary>
    /// <remarks>The first candidate wins a tie. Use nested evaluation for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, ISparseRegressor<TModel>> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            Candidates(plans, features, targets, scoring, cancellationToken)
                .Select(split, run), cancellationToken);

    /// <summary>Compares dense binary classifiers from typed settings and refits the winner on all rows.</summary>
    /// <remarks>The first candidate wins a tie. Use nested evaluation for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IBinaryClassifier<TModel>> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : IBinaryClassificationModel
        => Search(scores, space, plan, options, classifier: true, (plans, scoring, run) =>
            Candidates(plans, features, targets, scoring, cancellationToken)
                .Select(split, run), cancellationToken);

    /// <summary>Compares sparse binary classifiers from typed settings and refits the winner on all rows.</summary>
    /// <remarks>The first candidate wins a tie. Use nested evaluation for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, ISparseBinaryClassifier<TModel>> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseBinaryClassificationModel
        => Search(scores, space, plan, options, classifier: true, (plans, scoring, run) =>
            Candidates(plans, features, targets, scoring, cancellationToken)
                .Select(split, run), cancellationToken);

    /// <summary>Compares text pipelines from typed settings and refits the winner on all rows.</summary>
    /// <remarks>The first candidate wins a tie. Use nested evaluation for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<FittedTextPipeline<TModel>>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, TextRegressionPipeline<TModel>> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            Candidates(plans, documents, targets, scoring, cancellationToken)
                .Select(split, run), cancellationToken);

    /// <summary>Compares text pipelines from typed settings and refits the winner on all rows, with the default
    /// options.</summary>
    /// <remarks>This gives the same result as the overload with options. An F# function that passes on its plan and targets
    /// can leave out their types, and F# then infers a regression.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, PlanSelection<FittedTextPipeline<TModel>>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, TextRegressionPipeline<TModel>> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split)
        where TSettings : notnull
        where TModel : ISparseRegressionModel
        => SelectBest(scores, space, plan, documents, targets, split, options: null, CancellationToken.None);

    /// <summary>Tests selection of dense regressors on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the outer results with each inner choice.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, NestedValidationResult<TModel>> EvaluateSelection<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IRegressor<TModel>> plan,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : IRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            new NestedValidationResult<TModel>(Candidates(plans, features, targets, scoring, cancellationToken)
                .Evaluate(outerSplit, innerSplit, run)), cancellationToken);

    /// <summary>Tests selection of sparse regressors on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the outer results with each inner choice.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, NestedValidationResult<TModel>> EvaluateSelection<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, ISparseRegressor<TModel>> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            new NestedValidationResult<TModel>(Candidates(plans, features, targets, scoring, cancellationToken)
                .Evaluate(outerSplit, innerSplit, run)), cancellationToken);

    /// <summary>Tests selection of dense binary classifiers on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the outer results with each inner choice.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, NestedValidationResult<TModel>> EvaluateSelection<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IBinaryClassifier<TModel>> plan,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : IBinaryClassificationModel
        => Search(scores, space, plan, options, classifier: true, (plans, scoring, run) =>
            new NestedValidationResult<TModel>(Candidates(plans, features, targets, scoring, cancellationToken)
                .Evaluate(outerSplit, innerSplit, run)), cancellationToken);

    /// <summary>Tests selection of sparse binary classifiers on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the outer results with each inner choice.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, NestedValidationResult<TModel>> EvaluateSelection<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, ISparseBinaryClassifier<TModel>> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseBinaryClassificationModel
        => Search(scores, space, plan, options, classifier: true, (plans, scoring, run) =>
            new NestedValidationResult<TModel>(Candidates(plans, features, targets, scoring, cancellationToken)
                .Evaluate(outerSplit, innerSplit, run)), cancellationToken);

    /// <summary>Tests selection of text pipelines on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the outer results with each inner choice.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring failed.</exception>
    public static SearchResult<TSettings, NestedValidationResult<FittedTextPipeline<TModel>>> EvaluateSelection<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, TextRegressionPipeline<TModel>> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseRegressionModel
        => Search(scores, space, plan, options, classifier: false, (plans, scoring, run) =>
            new NestedValidationResult<FittedTextPipeline<TModel>>(Candidates(plans, documents, targets, scoring, cancellationToken)
                .Evaluate(outerSplit, innerSplit, run)), cancellationToken);
#pragma warning restore RS0026

    private static SearchResult<TSettings, TResult> Search<TSettings, TPlan, TResult>(ValidationScores scores,
        SearchSpace<TSettings> space, Func<TSettings, TPlan> plan, FitOptions? options,
        bool classifier, Func<TPlan[], Scoring, FitOptions, TResult> compare, CancellationToken cancellationToken)
        where TSettings : notnull
        where TPlan : class
        => Search(new Scoring(scores, classifier), space, plan, options, compare, cancellationToken);

    private static SearchResult<TSettings, TResult> Search<TSettings, TPlan, TResult>(Scoring request,
        SearchSpace<TSettings> space, Func<TSettings, TPlan> plan, FitOptions? options,
        Func<TPlan[], Scoring, FitOptions, TResult> compare, CancellationToken cancellationToken)
        where TSettings : notnull
        where TPlan : class
    {
        var (settings, plans, scoring, run) = PreparePlans(request, space, plan, options, cancellationToken);
        return new SearchResult<TSettings, TResult>(run.Seed!.Value, settings, compare(plans, scoring, run));
    }

    private static (IReadOnlyList<TSettings> Settings, TPlan[] Plans, Scoring Scoring, FitOptions Run)
        PreparePlans<TSettings, TPlan>(Scoring scoring, SearchSpace<TSettings> space, Func<TSettings, TPlan> plan,
            FitOptions? options, CancellationToken cancellationToken)
        where TSettings : notnull
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(plan);
        var run = FitOptions.Resolve(options);
        var seed = run.Seed!.Value;
        var settings = space.Draw(seed, cancellationToken);
        scoring = scoring with { DescribeSettings = i => MessageText.Describe(settings[i]) };
        var plans = new TPlan[settings.Count];
        for (var i = 0; i < plans.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = i;
            plans[i] = scoring.NameFailure(i, "during construction", () =>
                plan(settings[index]) ?? throw new InvalidOperationException("The plan factory returned null."),
                cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return (settings, plans, scoring, run);
    }
}
