// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Fits a list of words, any word weights or column scales and a regressor together on the same training documents.</summary>
public sealed class TextRegressionPipeline<TModel> where TModel : ISparseRegressionModel
{
    private readonly TextPipeline _pipeline;
    private readonly ISparseRegressor<TModel> _regressor;

    internal TextRegressionPipeline(TextPipeline pipeline, ISparseRegressor<TModel> regressor)
    {
        _pipeline = pipeline;
        _regressor = regressor;
    }

    /// <summary>Learns the words, then any weights or scales, and fits the regressor to the counts. Inputs are borrowed.</summary>
    /// <param name="documents">The training documents. An empty one is allowed.</param>
    /// <param name="targets">One target per document.</param>
    /// <param name="options">Settings of the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="ArgumentException">There are no documents, one of them is null, no word occurs in enough of them,
    /// the number of targets differs from the number of documents, or a target is not finite.</exception>
    public FittedTextPipeline<TModel> Fit(IReadOnlyList<string> documents, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        TextPipeline.CheckTraining(documents.Count, targets);
        var (words, weighter, scaler, features) = _pipeline.FitFeatures(documents, cancellationToken);
        var model = _regressor.Fit(features, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new FittedTextPipeline<TModel>(words, scaler, model, weighter);
    }
}
