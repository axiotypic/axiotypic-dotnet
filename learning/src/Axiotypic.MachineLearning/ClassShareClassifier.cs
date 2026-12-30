// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits a constant baseline from the share of training rows in each declared class.</summary>
public sealed class ClassShareClassifier : MulticlassClassifier<ClassShareClassificationModel>
{
    internal ClassShareClassifier(ClassLabels classes) : base(classes)
    {
    }

    /// <summary>Fits accept row weights.</summary>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    protected override ClassShareClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, FitOptions options, CancellationToken cancellationToken)
        => CreateModel(features, targets, []);

    /// <inheritdoc/>
    protected override ClassShareClassificationModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, ReadOnlySpan<double> weights, FitOptions options,
        CancellationToken cancellationToken)
        => CreateModel(features, targets, weights);

    private ClassShareClassificationModel CreateModel(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights)
    {
        // Exact sums give equal shares to classes of equal weight, whatever the order of the rows.
        var totals = new ConfusionMatrix.Cell[Classes.Count];
        var all = new ConfusionMatrix.Cell();
        for (var row = 0; row < targets.Length; row++)
        {
            var weight = weights.IsEmpty ? 1 : weights[row];
            totals[targets[row]].Add(weight);
            all.Add(weight);
        }

        var total = all.Weight;
        return new ClassShareClassificationModel(checked((int)features.Lengths[1]), Classes,
            Array.ConvertAll(totals, cell => cell.Weight.GetSum(total)));
    }
}
