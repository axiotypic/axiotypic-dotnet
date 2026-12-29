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

    /// <summary>Tests selection of dense regressors on rows outside each search.</summary>
    /// <remarks>Draws one candidate list for all outer folds. Each inner search uses only its outer training rows.</remarks>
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
    {
        var (settings, plans, scoring, run) = PreparePlans(scores, space, plan, options, classifier, cancellationToken);
        return new SearchResult<TSettings, TResult>(run.Seed!.Value, settings, compare(plans, scoring, run));
    }

    private static (IReadOnlyList<TSettings> Settings, TPlan[] Plans, Scoring Scoring, FitOptions Run)
        PreparePlans<TSettings, TPlan>(ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, TPlan> plan,
            FitOptions? options, bool classifier, CancellationToken cancellationToken)
        where TSettings : notnull
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(plan);
        var scoring = new Scoring(scores, classifier);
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
