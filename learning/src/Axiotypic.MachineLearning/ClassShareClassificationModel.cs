// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>A constant classifier that gives every row the share of training rows in each declared class.</summary>
public sealed class ClassShareClassificationModel : MulticlassClassificationModel
{
    private readonly double[] _shares;

    internal ClassShareClassificationModel(int featureCount, ClassLabels classes, double[] shares)
        : base(featureCount, classes)
    {
        _shares = shares;
        Shares = ImmutableCollectionsMarshal.AsImmutableArray(shares);
    }

    /// <summary>Gets each class's share of the training weight, in class order. Without weights, each row counts
    /// once.</summary>
    /// <remarks>A share is above 0, unless its class has so little of the weight that the share rounds to 0.</remarks>
    public IReadOnlyList<double> Shares { get; }

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        while (!destination.IsEmpty)
        {
            _shares.CopyTo(destination);
            destination = destination[_shares.Length..];
        }
    }
}
