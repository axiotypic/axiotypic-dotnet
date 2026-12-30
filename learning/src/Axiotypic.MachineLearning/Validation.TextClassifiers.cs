// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // Classifier first and scores second keep both calls distinct from F# helpers with an untyped text regressor.
#pragma warning disable RS0026 // Required plan and document types distinguish the validation overloads.
    /// <summary>Predicts positive-label probabilities for held-out documents in source order.</summary>
    /// <remarks>Each fold learns its own vocabulary, scales and classifier. Training-only rows receive NaN. Use
    /// <see cref="ValidationScores.KeepModels"/> to inspect the fitted steps.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="classifier">The text pipeline to fit on each training set.</param>
    /// <param name="scores">Measures and optional outputs. Use <see cref="WeightUse.ScoreOnly"/> for weights.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One label per document. Each training set needs both labels.</param>
    /// <param name="split">Rule that holds out each document at most once.</param>
    /// <param name="options">Seed and worker limit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of validation.</param>
    /// <returns>Probabilities, fold assignments, scores and any requested models and timings.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The data, split, scores or options are invalid, or a training set
    /// has no words that meet the document minimum.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    [OverloadResolutionPriority(-13)]
    public static CrossValidationResult<FittedTextClassificationPipeline<TModel>> CrossValidate<TModel>(
        TextClassificationPipeline<TModel> classifier, ValidationScores scores, IReadOnlyList<string> documents,
        double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores, classifier, documents, targets, split, RejectTextFitWeights,
            classifier: true, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
        var fit = FoldFitOf(classifier, all, targets, cancellationToken);
        return RunNamed(scoring, targets, split, options, fit, cancellationToken, classifier.LabelRule);
    }

    /// <summary>Scores a text classifier on repeated or explicit splits of the original documents.</summary>
    /// <remarks>Only training documents contribute words and scales to each model. Scores use 1 for the
    /// positive label and 0 for the other label.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="classifier">The text pipeline to fit on each training set.</param>
    /// <param name="scores">Measures and optional outputs. Use <see cref="WeightUse.ScoreOnly"/> for weights.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One label per document. Each training set needs both labels.</param>
    /// <param name="split">Training and test rows for each repetition.</param>
    /// <param name="options">Seed and worker limit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of validation.</param>
    /// <returns>Each test probability with its source row, split and repetition, and scores by repetition.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The data, split, scores or options are invalid, or a training set
    /// has no words that meet the document minimum.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    public static RepeatedValidationResult<FittedTextClassificationPipeline<TModel>> CrossValidateRepeated<TModel>(
        TextClassificationPipeline<TModel> classifier, ValidationScores scores, IReadOnlyList<string> documents,
        double[] targets, SplitSequence split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores, classifier, documents, targets, split, RejectTextFitWeights,
            classifier: true, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
        var fit = FoldFitOf(classifier, all, targets, cancellationToken);
        return RunRepeated(scoring, targets, split, options, fit, cancellationToken, classifier.LabelRule);
    }
#pragma warning restore RS0026

    // The runner scores zeros and ones. Each fit needs the original labels in training-row order.
    private static FoldFit<FittedTextClassificationPipeline<TModel>> FoldFitOf<TModel>(
        TextClassificationPipeline<TModel> classifier, string[] documents, double[] targets,
        CancellationToken cancellationToken) where TModel : ISparseBinaryClassificationModel
        => FoldFitOf(rows => Array.ConvertAll(rows, row => documents[row]),
            (_, training, labels, _, options) => classifier.Fit(training, labels, options, cancellationToken),
            (model, rows, probabilities) => model.PredictProbabilitiesInto(rows, probabilities),
            cancellationToken, labels: targets);
}
