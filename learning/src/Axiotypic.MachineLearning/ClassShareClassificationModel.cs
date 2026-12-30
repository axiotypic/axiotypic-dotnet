// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A constant classifier that gives every row the share of training rows in each class.</summary>
public sealed class ClassShareClassificationModel : MulticlassClassificationModel
{
    private readonly double[] _shares;

    internal ClassShareClassificationModel(int featureCount, ClassLabels classes, double[] shares)
        : base(featureCount, classes) => _shares = shares;

    /// <summary>Share of the training weight that belongs to each class, in the declared order. Without weights, each row
    /// counts once.</summary>
    /// <remarks>Each share is rounded once from the exact sums. The share of a class whose weight is about 10³²³ times
    /// smaller than the total rounds to 0.</remarks>
    public ReadOnlySpan<double> Shares => _shares;

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        for (; !destination.IsEmpty; destination = destination[_shares.Length..])
        {
            _shares.CopyTo(destination);
        }
    }
}
