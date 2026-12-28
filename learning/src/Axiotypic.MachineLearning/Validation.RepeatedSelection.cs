// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Compares dense regressors on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Select(split, options);

    /// <summary>Compares sparse regressors on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Select(split, options);

    /// <summary>Compares dense binary classifiers on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Classifiers must agree on both labels.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: true), cancellationToken).Select(split, options);

    /// <summary>Compares sparse binary classifiers on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Classifiers must agree on both labels.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: true), cancellationToken).Select(split, options);

    /// <summary>Compares text pipelines on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Use scoring weights only.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static RepeatedPlanSelection<FittedTextPipeline<TModel>> SelectBestRepeated<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Select(split, options);

    /// <summary>Tests repeated selection for dense regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for sparse regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for dense binary classification on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: true), cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for sparse binary classification on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets,
            new Scoring(scores ?? s_defaultScores, classifier: true), cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for text regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.
    /// Each fit learns its own vocabulary. Use scoring weights only.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static RepeatedNestedValidationResult<FittedTextPipeline<TModel>> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets,
            new Scoring(scores ?? s_defaultScores, classifier: false), cancellationToken).Evaluate(outerSplit, innerSplit, options);
#pragma warning restore RS0026
}
