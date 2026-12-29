// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A constant classifier that gives every row the share of training rows with the positive label.</summary>
public sealed class PositiveShareClassificationModel : BinaryClassificationModel, ISparseBinaryClassificationModel
{
    internal PositiveShareClassificationModel(int featureCount, LabelRule labelRule, double positiveShare, double logOdds)
        : base(featureCount, labelRule)
    {
        PositiveShare = positiveShare;
        LogOdds = logOdds;
    }

    /// <summary>Share of the training weight that belongs to rows with the positive label. Without weights, each row
    /// counts once.</summary>
    public double PositiveShare { get; }

    internal double LogOdds { get; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLogOdds(SparseMatrix<double> features) => Repeat(features, LogOdds);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
        Fill(features, destination, LogOdds);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictProbabilities(SparseMatrix<double> features) => Repeat(features, PositiveShare);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
        Fill(features, destination, PositiveShare);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLabels(SparseMatrix<double> features)
    {
        var output = PredictProbabilities(features);
        LabelRule.Apply(output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination)
    {
        PredictProbabilitiesInto(features, destination);
        LabelRule.Apply(destination);
    }

    /// <inheritdoc/>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        => destination.Fill(LogOdds);

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        => destination.Fill(PositiveShare);

    private double[] Repeat(SparseMatrix<double> features, double value)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        var output = new double[features.RowCount];
        Array.Fill(output, value);
        return output;
    }

    private void Fill(SparseMatrix<double> features, Span<double> destination, double value)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        SparseData.CheckFeatures(features, FeatureCount);
        destination.Fill(value);
    }
}
