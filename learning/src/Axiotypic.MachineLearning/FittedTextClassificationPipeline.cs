// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A binary classifier that accepts documents and uses only the words learned in training.</summary>
/// <remarks>Unknown words contribute no counts. If <see cref="WordCounter"/> includes pairs, an unknown word still
/// separates its neighbors, so it can change the prediction. An empty document and a document with no known words
/// give the same prediction. Prediction borrows the document list for the duration of the call.</remarks>
/// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
public sealed class FittedTextClassificationPipeline<TModel> : ISaveWithLabelRule
    where TModel : ISparseBinaryClassificationModel
{
    internal FittedTextClassificationPipeline(FittedWordCounter wordCounter, FittedSparseScaler? scaler, TModel model,
        FittedWordWeighter? weighter = null)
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

    /// <summary>The two labels and the rule for turning a probability into a decision.</summary>
    public LabelRule LabelRule => Model.LabelRule;

    /// <summary>Gets what a saved file of this pipeline keeps from the training documents.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved, because the file holds no
    /// document. That does not make a file anonymous. It holds the words, which can include names.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => BinaryClassifierFormat.TrainingDataOf(Model);

    /// <summary>Tries to get what a saved file of this pipeline would keep from the training documents.</summary>
    /// <remarks>Use this instead of <see cref="TrainingData"/> if you are unsure whether this pipeline's file format supports
    /// the final model. A model that can be saved alone may have no place in the format. This method writes nothing and checks
    /// only the final model. <see cref="Save"/> can still fail, for example if the file exceeds a limit.
    /// The file also holds the words, so <see cref="SavedTrainingData.None"/> does not make it anonymous.</remarks>
    /// <param name="value">The value of <see cref="TrainingData"/> if this returns true. Ignore it if this returns false. It
    /// is then <see cref="SavedTrainingData.None"/>, which says nothing about the pipeline.</param>
    /// <returns>True if a pipeline with this final model has a saved form.</returns>
    public bool TryGetSavedTrainingData(out SavedTrainingData value) =>
        BinaryClassifierFormat.TryGetTrainingData(Model, out value);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds every word and pair of the list as readable text, and the two labels with their threshold.
    /// Other threads can predict meanwhile. Read the file with <see cref="TextPipeline.LoadClassifier{TModel}"/>.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults. The words count toward
    /// <see cref="SavedFileLimits.MaxManifestBytes"/>.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the steps have
    /// different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BinaryClassifierFormat.Save(destination, WordCounter, Weighter, Scaler, Model, limits ?? SavedFileLimits.Default);

    void ISaveWithLabelRule.Save(Stream destination, SavedFileLimits limits, LabelRule rule) =>
        BinaryClassifierFormat.Save(destination, WordCounter, Weighter, Scaler, Model, limits, rule);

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

    private SparseMatrix<double> Count(IReadOnlyList<string> documents) =>
        TextPipeline.Change(WordCounter.Transform(documents), Weighter, Scaler);
}
