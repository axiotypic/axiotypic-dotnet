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
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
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
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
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
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Training and test rows for each split and repetition.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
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
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search sequence from the source indices of the outer training rows. Number
    /// rows locally, starting at zero in that list.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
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
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search sequence from the source indices of the outer training rows. Number
    /// rows locally, starting at zero in that list.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search sequence from the source indices of the outer training rows. Number
    /// rows locally, starting at zero in that list.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search sequence from the source indices of the outer training rows. Number
    /// rows locally, starting at zero in that list.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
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
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search sequence from the source indices of the outer training rows. Number
    /// rows locally, starting at zero in that list.</param>
    /// <param name="scores">Measures to report, or null for root mean squared error. The primary measure chooses the
    /// winner.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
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
