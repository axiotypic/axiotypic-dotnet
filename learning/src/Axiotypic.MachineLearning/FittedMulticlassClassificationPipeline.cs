// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted transformation and the classification model for several declared classes that was trained on its
/// output.</summary>
/// <typeparam name="TModel">Type of fitted classifier.</typeparam>
public sealed class FittedMulticlassClassificationPipeline<TModel> : MulticlassClassificationModel
    where TModel : IMulticlassClassificationModel
{
    internal FittedMulticlassClassificationPipeline(FittedStandardizer standardizer, TModel model)
        : base(standardizer.FeatureCount, model.Classes)
    {
        Standardizer = standardizer;
        Model = model;
    }

    /// <summary>Location and scale learned on the training rows.</summary>
    public FittedStandardizer Standardizer { get; }

    /// <summary>The fitted model. Its coefficients refer to standardized features.</summary>
    public TModel Model { get; }

    /// <summary>Gets what a saved file of this pipeline keeps from the training rows.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved. That does not make a file
    /// anonymous, because the means, scales and slopes come from the rows.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => MulticlassClassifierFormat.TrainingDataOf(Model);

    /// <summary>Tries to get what a saved file of this pipeline would keep from the training rows.</summary>
    /// <remarks>Use this instead of <see cref="TrainingData"/> if you are unsure whether this pipeline's file format supports
    /// the final model. A model that can be saved alone may have no place in the format. This method writes nothing and checks
    /// only the final model. <see cref="Save"/> can still fail, for example if the file exceeds a limit.
    /// <see cref="SavedTrainingData.None"/> does not make a file anonymous.</remarks>
    /// <param name="value">The value of <see cref="TrainingData"/> if this returns true. Ignore it if this returns false. It
    /// is then <see cref="SavedTrainingData.None"/>, which says nothing about the pipeline.</param>
    /// <returns>True if a pipeline with this final model has a saved form.</returns>
    public bool TryGetSavedTrainingData(out SavedTrainingData value) =>
        MulticlassClassifierFormat.TryGetTrainingData(Model, out value);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds the labels of the classes in order too. Other threads can predict meanwhile. Read the file
    /// with <see cref="Pipeline.LoadMulticlassClassifier{TModel}"/>.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, a label is not valid Unicode, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        MulticlassClassifierFormat.Save(destination, Standardizer, Model, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var length = checked((int)features.FlattenedLength);
        var data = ArrayPool<double>.Shared.Rent(length);
        try
        {
            Standardizer.TransformValidated(features, data.AsSpan(0, length));
            Model.PredictProbabilitiesInto(data.AsReadOnlyTensorSpan(features.Lengths), destination);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(data);
        }
    }
}
