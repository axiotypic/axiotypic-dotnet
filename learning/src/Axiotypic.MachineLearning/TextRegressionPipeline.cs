// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Fits a list of words, any column scales and a regressor together on the same training documents.</summary>
public sealed class TextRegressionPipeline<TModel> where TModel : ISparseRegressionModel
{
    private readonly WordCounter _wordCounter;
    private readonly SparseScaler? _scaler;
    private readonly ISparseRegressor<TModel> _regressor;

    internal TextRegressionPipeline(WordCounter wordCounter, SparseScaler? scaler, ISparseRegressor<TModel> regressor)
    {
        _wordCounter = wordCounter;
        _scaler = scaler;
        _regressor = regressor;
    }

    /// <summary>Learns the words, then any scales, and fits the regressor to the counts. Inputs are borrowed.</summary>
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
        CheckTraining(documents.Count, targets);
        var (words, features) = _wordCounter.FitAndCount(documents, cancellationToken);
        var scaler = _scaler?.FitValidated(features);
        if (scaler is not null)
        {
            features = scaler.TransformValidated(features);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = _regressor.Fit(features, targets, run, cancellationToken);
        return new FittedTextPipeline<TModel>(words, scaler, model);
    }

    internal static void CheckTraining(int documents, ReadOnlySpan<double> targets)
    {
        if (documents == 0)
        {
            throw new ArgumentException("Training requires at least one document.", nameof(documents));
        }

        if (documents != targets.Length)
        {
            throw new ArgumentException("Supply one target per document.", nameof(targets));
        }

        DenseData.CheckTargets(targets);
    }
}
