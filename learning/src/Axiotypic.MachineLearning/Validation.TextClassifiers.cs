// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // Classifier first and scores second keep both calls distinct from F# helpers with an untyped text regressor.
#pragma warning disable RS0026 // Required plan and document types distinguish the validation overloads.
    /// <summary>Predicts positive-label probabilities for held-out documents in source order.</summary>
    /// <remarks>Each fold learns its own vocabulary, word weights or scales, and classifier. Training-only rows receive
    /// NaN. Use <see cref="ValidationScores.KeepModels"/> to inspect the fitted steps.</remarks>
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
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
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
    /// <remarks>Only training documents contribute words, weights and scales to each model. Scores use 1 for the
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
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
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

    /// <summary>Chooses a cutoff from held-out probabilities, then refits the text classifier on all documents.</summary>
    /// <remarks>Each fit learns its own vocabulary, word weights or scales, and classifier from its training documents.
    /// The search supplies the tie rule. Use <c>EvaluateThreshold</c> to test the choice on separate
    /// documents.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="plan">The text pipeline to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One original label per document. Each training set needs both labels.</param>
    /// <param name="split">Rule that assigns the same held-out documents to every candidate.</param>
    /// <param name="search">Decision score, with the classifier's labels. Use <see cref="WeightUse.ScoreOnly"/> for
    /// weights.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The pipeline refitted to all documents and the selected rule. Call <c>PredictLabels</c> on the
    /// selection to apply that rule.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plan, documents, labels, weights, options or split are
    /// invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or the plan has no cutoff with a
    /// defined pooled score. A fit fails if no word occurs in enough of its training documents.</exception>
    /// <exception cref="NotSupportedException">The search includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public static ThresholdSelection<FittedTextClassificationPipeline<TModel>> SelectThreshold<TModel>(
        TextClassificationPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, ThresholdSearch search, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SelectThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], documents, targets, split,
            search, options, cancellationToken);

    /// <summary>Chooses a text classifier and a cutoff from held-out probabilities, then refits on all documents.</summary>
    /// <remarks>Each fit learns its own vocabulary, word weights or scales, and classifier from its training documents.
    /// The first plan with the best pooled score wins. The search supplies the tie rule. Use <c>EvaluateThreshold</c> to
    /// test the choice on separate documents.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="plans">Text pipelines with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One original label per document. Each training set needs both labels.</param>
    /// <param name="split">Rule that assigns the same held-out documents to every candidate.</param>
    /// <param name="search">Decision score, with the classifier's labels. Use <see cref="WeightUse.ScoreOnly"/> for
    /// weights.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The pipeline refitted to all documents and the selected rule. Call <c>PredictLabels</c> on the
    /// selection to apply that rule.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plans, documents, labels, weights, options or split are
    /// invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no cutoff with a defined
    /// pooled score. A fit fails if no word occurs in enough of its training documents.</exception>
    /// <exception cref="NotSupportedException">The search includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public static ThresholdSelection<FittedTextClassificationPipeline<TModel>> SelectThreshold<TModel>(
        IReadOnlyList<TextClassificationPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, ThresholdSearch search, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => new(Candidates(plans, documents, targets, new Scoring(search), cancellationToken)
            .Select(split, options));

    /// <summary>Tests the choice of cutoff on documents excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those documents. A word that occurs only in the outer test documents cannot affect that fold's vocabulary,
    /// choice or refit. The pooled score uses the decisions of every fold together. Run <c>SelectThreshold</c>
    /// separately for a final model.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="plan">The text pipeline to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One original label per document. Each training set needs both labels.</param>
    /// <param name="outerSplit">Partitions that reserve test documents for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training documents. Number
    /// documents locally, starting at zero in that list.</param>
    /// <param name="search">Decision score, with the classifier's labels. Use <see cref="WeightUse.ScoreOnly"/> for
    /// weights.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plan, documents, labels, weights, options or outer split are
    /// invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
    /// <exception cref="NotSupportedException">The search includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(
        TextClassificationPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => EvaluateThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], documents, targets, outerSplit,
            innerSplit, search, options, cancellationToken);

    /// <summary>Tests the choice of text classifier and cutoff on documents excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those documents. A word that occurs only in the outer test documents cannot affect that fold's vocabulary,
    /// choice or refit. The pooled score uses the decisions of every fold together. Run <c>SelectThreshold</c>
    /// separately for a final model.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="plans">Text pipelines with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One original label per document. Each training set needs both labels.</param>
    /// <param name="outerSplit">Partitions that reserve test documents for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training documents. Number
    /// documents locally, starting at zero in that list.</param>
    /// <param name="search">Decision score, with the classifier's labels. Use <see cref="WeightUse.ScoreOnly"/> for
    /// weights.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plans, documents, labels, weights, options or outer split are
    /// invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
    /// <exception cref="NotSupportedException">The search includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(
        IReadOnlyList<TextClassificationPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, documents, targets, new Scoring(search), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);
#pragma warning restore RS0026

    // The runner scores zeros and ones. Each fit needs the original labels in training-row order.
    private static FoldFit<FittedTextClassificationPipeline<TModel>> FoldFitOf<TModel>(
        TextClassificationPipeline<TModel> classifier, string[] documents, double[] targets,
        CancellationToken cancellationToken) where TModel : ISparseBinaryClassificationModel
        => FoldFitOf(rows => Array.ConvertAll(rows, row => documents[row]),
            (_, training, labels, _, options) => classifier.Fit(training, labels, options, cancellationToken),
            (model, rows, probabilities) => model.PredictProbabilitiesInto(rows, probabilities),
            cancellationToken, binaryLabels: targets);
}
