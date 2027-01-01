// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted transformation and the classification model trained on its output.</summary>
public sealed class FittedClassificationPipeline<TModel> : BinaryClassificationModel, ISaveWithLabelRule
    where TModel : IBinaryClassificationModel
{
    internal FittedClassificationPipeline(FittedStandardizer standardizer, TModel model)
        : base(standardizer.FeatureCount, model.LabelRule)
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
    public SavedTrainingData TrainingData => BinaryClassifierFormat.TrainingDataOf(Model);

    /// <summary>Tries to get what a saved file of this pipeline would keep from the training rows.</summary>
    /// <remarks>Use this instead of <see cref="TrainingData"/> if you are unsure whether this pipeline's file format supports
    /// the final model. A model that can be saved alone may have no place in the format. This method writes nothing and checks
    /// only the final model. <see cref="Save"/> can still fail, for example if the file exceeds a limit.
    /// <see cref="SavedTrainingData.None"/> does not make a file anonymous.</remarks>
    /// <param name="value">The value of <see cref="TrainingData"/> if this returns true. Ignore it if this returns false. It
    /// is then <see cref="SavedTrainingData.None"/>, which says nothing about the pipeline.</param>
    /// <returns>True if a pipeline with this final model has a saved form.</returns>
    public bool TryGetSavedTrainingData(out SavedTrainingData value) =>
        BinaryClassifierFormat.TryGetTrainingData(Model, out value);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds the two labels and the threshold too. Other threads can predict meanwhile. Read the file with
    /// <see cref="Pipeline.LoadClassifier{TModel}"/>.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BinaryClassifierFormat.Save(destination, Standardizer, Model, limits ?? SavedFileLimits.Default);

    void ISaveWithLabelRule.Save(Stream destination, SavedFileLimits limits, LabelRule rule) =>
        BinaryClassifierFormat.Save(destination, Standardizer, Model, limits, rule);

    /// <inheritdoc/>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        Predict(features, destination, asProbabilities: false);

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        Predict(features, destination, asProbabilities: true);

    private void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination, bool asProbabilities)
    {
        var length = checked(destination.Length * FeatureCount);
        var data = ArrayPool<double>.Shared.Rent(length);
        try
        {
            Standardizer.TransformValidated(features, data.AsSpan(0, length));
            var transformed = data.AsReadOnlyTensorSpan(features.Lengths);
            if (asProbabilities)
            {
                Model.PredictProbabilitiesInto(transformed, destination);
            }
            else
            {
                Model.PredictLogOddsInto(transformed, destination);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(data);
        }
    }
}
