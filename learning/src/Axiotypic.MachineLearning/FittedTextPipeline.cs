// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted list of words, any word weights or column scales, and the predictor trained on the counts.</summary>
public sealed class FittedTextPipeline<TModel> where TModel : ISparseRegressionModel
{
    internal FittedTextPipeline(FittedWordCounter wordCounter, FittedSparseScaler? scaler, TModel model,
        FittedWordWeighter? weighter = null)
    {
        WordCounter = wordCounter;
        Weighter = weighter;
        Scaler = scaler;
        Model = model;
    }

    /// <summary>The words learned on the training partition, one for each feature of the model.</summary>
    public FittedWordCounter WordCounter { get; }

    /// <summary>Word weights learned on the training partition, or null if the pipeline does not weight the words.</summary>
    public FittedWordWeighter? Weighter { get; }

    /// <summary>Scales learned on the training partition, or null if the pipeline does not scale the counts.</summary>
    public FittedSparseScaler? Scaler { get; }

    /// <summary>The fitted predictor. Its coefficients refer to the counts, after any weights or scales.</summary>
    public TModel Model { get; }

    /// <summary>Gets what a saved file of this pipeline keeps from the training documents.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved, because the file holds no
    /// document. That does not make a file anonymous. It holds the words, which can include names.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => SparsePipelineFormat.TrainingDataOf(Model);

    /// <summary>Tries to get what a saved file of this pipeline would keep from the training documents.</summary>
    /// <remarks>Use this instead of <see cref="TrainingData"/> if you are unsure whether this pipeline's file format supports
    /// the final model. A model that can be saved alone may have no place in the format. This method writes nothing and checks
    /// only the final model. <see cref="Save"/> can still fail, for example if the file exceeds a limit.
    /// The file also holds the words, so <see cref="SavedTrainingData.None"/> does not make it anonymous.</remarks>
    /// <param name="value">The value of <see cref="TrainingData"/> if this returns true. Ignore it if this returns false. It
    /// is then <see cref="SavedTrainingData.None"/>, which says nothing about the pipeline.</param>
    /// <returns>True if a pipeline with this final model has a saved form.</returns>
    public bool TryGetSavedTrainingData(out SavedTrainingData value) =>
        SparsePipelineFormat.TryGetTrainingData(Model, out value);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds every word and pair of the list as readable text.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults. The words count toward
    /// <see cref="SavedFileLimits.MaxManifestBytes"/>.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the steps have
    /// different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.Save(destination, Scaler, Model, limits ?? SavedFileLimits.Default, WordCounter, Weighter);

    /// <summary>Returns one prediction per document, in input order.</summary>
    /// <remarks>A word that is not in the list adds no count. If <see cref="WordCounter"/> includes pairs, it still
    /// separates its neighbors, so it can change the prediction.</remarks>
    /// <param name="documents">Documents in input order. Words outside the fitted vocabulary contribute no
    /// counts.</param>
    /// <exception cref="ArgumentException">A document is null.</exception>
    /// <exception cref="OverflowException">A scaled count or a prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyList<string> documents) => Model.Predict(Count(documents));

    /// <summary>Writes one prediction per document to a destination of exactly that length.</summary>
    /// <remarks>A word that is not in the list adds no count. If <see cref="WordCounter"/> includes pairs, it still
    /// separates its neighbors, so it can change the prediction.</remarks>
    /// <param name="documents">Documents in input order. Words outside the fitted vocabulary contribute no
    /// counts.</param>
    /// <param name="destination">A separate buffer with exactly one element per document, in input order.</param>
    /// <exception cref="ArgumentException">A document is null, or the destination has the wrong length.</exception>
    /// <exception cref="OverflowException">A scaled count or a prediction is outside the finite double range.</exception>
    public void PredictInto(IReadOnlyList<string> documents, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (documents.Count != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per document.", nameof(destination));
        }

        Model.PredictInto(Count(documents), destination);
    }

    private SparseMatrix<double> Count(IReadOnlyList<string> documents) =>
        TextPipeline.Change(WordCounter.Transform(documents), Weighter, Scaler);
}
