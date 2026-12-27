// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Ends a pipeline with a classifier for two labels.</summary>
/// <remarks>
/// These are extension methods, and <see cref="Pipeline.Then{TModel}(IRegressor{TModel})"/> is not, for the sake of F#.
/// With two ordinary overloads, F# 11 no longer compiles a function that passes on a regressor of no stated type.
/// </remarks>
public static class ClassificationPipelineExtensions
{
    /// <summary>Uses the transformed features to fit the final classifier.</summary>
    public static ClassificationPipeline<TModel> Then<TModel>(this Pipeline pipeline, IBinaryClassifier<TModel> classifier)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new ClassificationPipeline<TModel>(pipeline.Standardizer, classifier);
    }

    /// <summary>Uses the scaled features to fit the final classifier.</summary>
    public static SparseClassificationPipeline<TModel> Then<TModel>(this SparsePipeline pipeline,
        ISparseBinaryClassifier<TModel> classifier) where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new SparseClassificationPipeline<TModel>(pipeline.Scaler, classifier);
    }
}

/// <summary>Fits standardization and a classifier together on the same training rows.</summary>
/// <remarks>It uses the labels and the threshold of the classifier.</remarks>
public sealed class ClassificationPipeline<TModel> : BinaryClassifier<FittedClassificationPipeline<TModel>>
    where TModel : IBinaryClassificationModel
{
    private readonly Standardizer _standardizer;
    private readonly IBinaryClassifier<TModel> _classifier;

    internal ClassificationPipeline(Standardizer standardizer, IBinaryClassifier<TModel> classifier)
        : base(classifier.LabelRule)
    {
        _standardizer = standardizer;
        _classifier = classifier;
    }

    /// <inheritdoc/>
    protected override FittedClassificationPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features, []);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked(targets.Length * transform.FeatureCount)];
        transform.TransformValidated(features, data);

        // The classifier expects its own two labels, not 1 and 0.
        var labels = new double[targets.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = targets[i] == 1 ? LabelRule.PositiveLabel : LabelRule.NegativeLabel;
        }

        var model = _classifier.Fit(Tensor.Create(data, features.Lengths), labels, options, cancellationToken);
        return new FittedClassificationPipeline<TModel>(transform, model);
    }
}

/// <summary>A fitted transformation and the classification model trained on its output.</summary>
public sealed class FittedClassificationPipeline<TModel> : BinaryClassificationModel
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

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds the two labels and the threshold too. Other threads can predict meanwhile. Read the file with
    /// <see cref="Pipeline.LoadClassifier{TModel}"/>.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BinaryClassifierFormat.Save(destination, Standardizer, Model, limits ?? SavedFileLimits.Default);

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
