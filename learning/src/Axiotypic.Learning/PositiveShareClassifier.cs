// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Fits a constant baseline from the share of training rows with the positive label.</summary>
public sealed class PositiveShareClassifier : BinaryClassifier<PositiveShareClassificationModel>,
    ISparseBinaryClassifier<PositiveShareClassificationModel>
{
    internal PositiveShareClassifier(LabelRule? labelRule) : base(labelRule)
    {
    }

    /// <summary>Dense fits accept row weights.</summary>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    public PositiveShareClassificationModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        _ = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features);
        return CreateModel(features.ColumnCount, BinaryTargets.EncodeTraining(LabelRule, targets));
    }

    /// <inheritdoc/>
    protected override PositiveShareClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => CreateModel(checked((int)features.Lengths[1]), targets);

    /// <inheritdoc/>
    protected override PositiveShareClassificationModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => CreateModel(checked((int)features.Lengths[1]), targets, weights);

    private PositiveShareClassificationModel CreateModel(int featureCount, ReadOnlySpan<double> encoded,
        ReadOnlySpan<double> weights = default)
    {
        var counts = new BinaryWeights(encoded, weights);
        return new PositiveShareClassificationModel(featureCount, LabelRule, counts.PositiveShare, counts.InitialLogOdds);
    }
}
