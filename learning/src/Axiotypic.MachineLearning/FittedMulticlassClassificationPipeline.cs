// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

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
