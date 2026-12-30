// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A binary classifier that accepts documents and uses only the words learned in training.</summary>
/// <remarks>Unknown words contribute no counts. If <see cref="WordCounter"/> includes pairs, an unknown word still
/// separates its neighbors, so it can change the prediction. An empty document and a document with no known words
/// give the same prediction. Prediction borrows the document list for the duration of the call.</remarks>
/// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
public sealed class FittedTextClassificationPipeline<TModel> where TModel : ISparseBinaryClassificationModel
{
    internal FittedTextClassificationPipeline(FittedWordCounter wordCounter, FittedSparseScaler? scaler, TModel model)
    {
        WordCounter = wordCounter;
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Training vocabulary in the order of the model's features.</summary>
    public FittedWordCounter WordCounter { get; }

    /// <summary>Scales learned from the training counts, or null if the model uses raw counts.</summary>
    public FittedSparseScaler? Scaler { get; }

    /// <summary>The classifier fitted to the counts after any scaling.</summary>
    public TModel Model { get; }

    /// <summary>The two labels and the rule for turning a probability into a decision.</summary>
    public LabelRule LabelRule => Model.LabelRule;

    /// <summary>Returns the probability of the positive label for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public double[] PredictProbabilities(IReadOnlyList<string> documents) =>
        Model.PredictProbabilities(Count(documents));

    /// <summary>Writes the probability of the positive label for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <param name="destination">One element per document.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null or the destination has the wrong length.</exception>
    public void PredictProbabilitiesInto(IReadOnlyList<string> documents, Span<double> destination) =>
        Model.PredictProbabilitiesInto(Count(documents, destination), destination);

    /// <summary>Returns the label selected by the decision rule for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public double[] PredictLabels(IReadOnlyList<string> documents) => Model.PredictLabels(Count(documents));

    /// <summary>Writes the label selected by the decision rule for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <param name="destination">One element per document.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null or the destination has the wrong length.</exception>
    public void PredictLabelsInto(IReadOnlyList<string> documents, Span<double> destination) =>
        Model.PredictLabelsInto(Count(documents, destination), destination);

    /// <summary>Returns the natural logarithm of the odds of the positive label for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public double[] PredictLogOdds(IReadOnlyList<string> documents) => Model.PredictLogOdds(Count(documents));

    /// <summary>Writes the natural logarithm of the odds of the positive label for each document.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <param name="destination">One element per document.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null or the destination has the wrong length.</exception>
    public void PredictLogOddsInto(IReadOnlyList<string> documents, Span<double> destination) =>
        Model.PredictLogOddsInto(Count(documents, destination), destination);

    private SparseMatrix<double> Count(IReadOnlyList<string> documents, ReadOnlySpan<double> destination)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return documents.Count == destination.Length
            ? Count(documents)
            : throw new ArgumentException("Supply one destination element per document.", nameof(destination));
    }

    private SparseMatrix<double> Count(IReadOnlyList<string> documents)
    {
        var counts = WordCounter.Transform(documents);
        return Scaler is null ? counts : Scaler.TransformValidated(counts);
    }
}
