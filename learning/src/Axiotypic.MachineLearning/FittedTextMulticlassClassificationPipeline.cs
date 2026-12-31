// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier for several declared classes that accepts documents and uses only the words learned in
/// training.</summary>
/// <remarks>Unknown words contribute no counts. If <see cref="WordCounter"/> includes pairs, an unknown word still
/// separates its neighbors, so it can change the prediction. An empty document and a document with no known words
/// give the same prediction. Prediction borrows the document list for the duration of the call.</remarks>
/// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
public sealed class FittedTextMulticlassClassificationPipeline<TModel> where TModel : ISparseMulticlassClassificationModel
{
    internal FittedTextMulticlassClassificationPipeline(FittedWordCounter wordCounter, FittedWordWeighter? weighter,
        FittedSparseScaler? scaler, TModel model)
    {
        WordCounter = wordCounter;
        Weighter = weighter;
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Training vocabulary in the order of the model's features.</summary>
    public FittedWordCounter WordCounter { get; }

    /// <summary>Word weights learned from the training counts, or null if the pipeline does not weight the words.</summary>
    public FittedWordWeighter? Weighter { get; }

    /// <summary>Scales learned from the training counts, or null if the pipeline does not scale the counts.</summary>
    public FittedSparseScaler? Scaler { get; }

    /// <summary>The classifier fitted to the counts after any weights or scales.</summary>
    public TModel Model { get; }

    /// <summary>The declared classes. Their order is the order of the probability columns.</summary>
    public ClassLabels Classes => Model.Classes;

    /// <summary>Returns a new matrix with one row per document and one column per declared class.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public Tensor<double> PredictProbabilities(IReadOnlyList<string> documents) =>
        Model.PredictProbabilities(Count(documents));

    /// <summary>Writes the probabilities to a buffer, one whole document after another.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <param name="destination">Exactly one element per document and class.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null or the destination has the wrong length.</exception>
    public void PredictProbabilitiesInto(IReadOnlyList<string> documents, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if ((long)documents.Count * Classes.Count != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per document and class.", nameof(destination));
        }

        Model.PredictProbabilitiesInto(Count(documents), destination);
    }

    /// <summary>Returns the label of the class with the largest probability for each document. The class that was declared
    /// first wins an exact tie.</summary>
    /// <param name="documents">Documents in prediction order.</param>
    /// <exception cref="ArgumentNullException">The document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public string[] PredictLabels(IReadOnlyList<string> documents) => Model.PredictLabels(Count(documents));

    private SparseMatrix<double> Count(IReadOnlyList<string> documents) =>
        TextPipeline.Change(WordCounter.Transform(documents), Weighter, Scaler);
}
