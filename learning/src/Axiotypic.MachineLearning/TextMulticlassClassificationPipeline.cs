// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Learns a vocabulary, any word weights or column scales and a classifier for several declared classes from the
/// same documents.</summary>
/// <remarks>It uses the classes of the classifier, in the same order.</remarks>
/// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
public sealed class TextMulticlassClassificationPipeline<TModel> where TModel : ISparseMulticlassClassificationModel
{
    private readonly TextPipeline _pipeline;
    private readonly ISparseMulticlassClassifier<TModel> _classifier;

    internal TextMulticlassClassificationPipeline(TextPipeline pipeline, ISparseMulticlassClassifier<TModel> classifier)
    {
        _pipeline = pipeline;
        _classifier = classifier;
        Classes = classifier.Classes;
    }

    /// <summary>The classes that the targets can have, in the order of the probability columns.</summary>
    public ClassLabels Classes { get; }

    /// <summary>Counts words in the training documents and fits the classifier to the resulting sparse rows.</summary>
    /// <remarks>The fit borrows the inputs for the duration of the call.</remarks>
    /// <param name="documents">Training documents. An individual document may be empty.</param>
    /// <param name="targets">One declared label per document. Every declared class must occur.</param>
    /// <param name="options">Seed and worker limit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>The fitted word counter, any weights or scales, and the classifier.</returns>
    /// <exception cref="ArgumentNullException">The document list or the targets are null.</exception>
    /// <exception cref="ArgumentException">A document is null, the numbers of documents and targets differ, a target is not
    /// one of the declared classes, a declared class has no document, or no word occurs in enough training
    /// documents.</exception>
    /// <exception cref="InvalidOperationException">The fitted classifier has other classes, or has them in another
    /// order.</exception>
    /// <exception cref="OverflowException">A nonconstant word count has a scale too small to use.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    public FittedTextMulticlassClassificationPipeline<TModel> Fit(IReadOnlyList<string> documents, string[] targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        TextPipeline.CheckCounts(documents.Count, targets.Length);
        _ = MulticlassTargets.EncodeTraining(Classes, targets);
        var (words, weighter, scaler, features) = _pipeline.FitFeatures(documents, cancellationToken);
        var model = _classifier.Fit(features, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Validation.CheckClasses(Classes, model.Classes);
        return new FittedTextMulticlassClassificationPipeline<TModel>(words, weighter, scaler, model);
    }
}
