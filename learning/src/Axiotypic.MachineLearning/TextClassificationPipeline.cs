// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Learns a vocabulary, any word weights or column scales and a binary classifier from the same documents.</summary>
/// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
public sealed class TextClassificationPipeline<TModel> where TModel : ISparseBinaryClassificationModel
{
    private readonly TextPipeline _pipeline;
    private readonly ISparseBinaryClassifier<TModel> _classifier;

    internal TextClassificationPipeline(TextPipeline pipeline, ISparseBinaryClassifier<TModel> classifier)
    {
        _pipeline = pipeline;
        _classifier = classifier;
        LabelRule = classifier.LabelRule;
    }

    /// <summary>The two labels and the rule for turning a probability into a decision.</summary>
    public LabelRule LabelRule { get; }

    /// <summary>Counts words in the training documents and fits the classifier to the resulting sparse rows.</summary>
    /// <remarks>The fit borrows the inputs for the duration of the call.</remarks>
    /// <param name="documents">Training documents. An individual document may be empty.</param>
    /// <param name="targets">One original label per document. Both labels must occur.</param>
    /// <param name="options">Seed and worker limit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>The fitted word counter, any weights or scales, and the classifier.</returns>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">The documents or labels are invalid, or no word occurs in enough
    /// training documents.</exception>
    /// <exception cref="InvalidOperationException">The fitted classifier uses a different label rule.</exception>
    /// <exception cref="OverflowException">A nonconstant word count has a scale too small to use.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    public FittedTextClassificationPipeline<TModel> Fit(IReadOnlyList<string> documents, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        TextPipeline.CheckTraining(documents.Count, targets);
        _ = BinaryTargets.EncodeTraining(LabelRule, targets);
        var (words, weighter, scaler, features) = _pipeline.FitFeatures(documents, cancellationToken);
        var model = _classifier.Fit(features, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BinaryTargets.CheckRule(LabelRule, model.LabelRule);
        return new FittedTextClassificationPipeline<TModel>(words, scaler, model, weighter);
    }
}
