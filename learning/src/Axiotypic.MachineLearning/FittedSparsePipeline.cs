// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Fitted column scales and the predictor trained on the scaled features.</summary>
public sealed class FittedSparsePipeline<TModel> : ISparseRegressionModel where TModel : ISparseRegressionModel
{
    internal FittedSparsePipeline(FittedSparseScaler scaler, TModel model)
    {
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Scales learned on the training partition.</summary>
    public FittedSparseScaler Scaler { get; }

    /// <summary>The fitted predictor. Its coefficients refer to scaled features, and so does any error bound.</summary>
    public TModel Model { get; }

    /// <inheritdoc/>
    public int FeatureCount => Scaler.FeatureCount;

    /// <summary>Gets what a saved file of this pipeline keeps from the training rows.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved. That does not make a file
    /// anonymous, because the scales and coefficients come from the rows.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => SparsePipelineFormat.TrainingDataOf(Model);

    /// <summary>Tries to get what a saved file of this pipeline would keep from the training rows.</summary>
    /// <remarks>Use this instead of <see cref="TrainingData"/> if you are unsure whether this pipeline's file format supports
    /// the final model. A model that can be saved alone may have no place in the format. This method writes nothing and checks
    /// only the final model. <see cref="Save"/> can still fail, for example if the file exceeds a limit.
    /// <see cref="SavedTrainingData.None"/> does not make a file anonymous.</remarks>
    /// <param name="value">The value of <see cref="TrainingData"/> if this returns true. Ignore it if this returns false. It
    /// is then <see cref="SavedTrainingData.None"/>, which says nothing about the pipeline.</param>
    /// <returns>True if a pipeline with this final model has a saved form.</returns>
    public bool TryGetSavedTrainingData(out SavedTrainingData value) =>
        SparsePipelineFormat.TryGetTrainingData(Model, out value);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.Save(destination, Scaler, Model, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] Predict(SparseMatrix<double> features) => Model.Predict(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Model.PredictInto(Scaler.Transform(features), destination);
    }
}
