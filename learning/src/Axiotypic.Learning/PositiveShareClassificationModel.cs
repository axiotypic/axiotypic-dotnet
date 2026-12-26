// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A constant classifier that gives every row the share of training rows with the positive label.</summary>
public sealed class PositiveShareClassificationModel : BinaryClassificationModel, ISparseBinaryClassificationModel
{
    private readonly double _logOdds;

    internal PositiveShareClassificationModel(int featureCount, LabelRule labelRule, int positiveRows, int rows)
        : base(featureCount, labelRule)
    {
        PositiveShare = (double)positiveRows / rows;
        _logOdds = LogOdds.FromCounts(positiveRows, rows - positiveRows);
    }

    /// <summary>Share of the training rows that have the positive label.</summary>
    public double PositiveShare { get; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLogOdds(SparseMatrix<double> features) => Repeat(features, _logOdds);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
        Fill(features, destination, _logOdds);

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
        => destination.Fill(_logOdds);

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
