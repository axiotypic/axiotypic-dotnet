// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Fits a constant baseline from the share of training rows in each class.</summary>
public sealed class ClassShareClassifier : MulticlassClassifier<ClassShareClassificationModel>
{
    internal ClassShareClassifier(ClassLabels classes) : base(classes)
    {
    }

    /// <summary>The fit accepts row weights.</summary>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    protected override ClassShareClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var shares = new double[Classes.Count];
        foreach (var column in targets)
        {
            shares[column]++;
        }

        for (var column = 0; column < shares.Length; column++)
        {
            shares[column] /= targets.Length;
        }

        return new(checked((int)features.Lengths[1]), Classes, shares);
    }

    /// <inheritdoc/>
    protected override ClassShareClassificationModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        // Exact sums keep the shares the same in any order of the rows or classes, and they cannot overflow.
        var sums = new ConfusionMatrix.Cell[Classes.Count];
        for (var row = 0; row < targets.Length; row++)
        {
            sums[targets[row]].Add(weights[row]);
        }

        var total = default(ExactProductSum);
        foreach (var sum in sums)
        {
            total.Add(sum.Weight);
        }

        return new(checked((int)features.Lengths[1]), Classes, Array.ConvertAll(sums, sum => sum.Weight.GetSum(total)));
    }
}
