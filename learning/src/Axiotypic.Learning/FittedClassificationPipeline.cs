// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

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
