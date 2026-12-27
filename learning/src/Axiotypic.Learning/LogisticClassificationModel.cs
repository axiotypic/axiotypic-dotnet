// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A fitted logistic regression on the feature scale supplied to the classifier.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class LogisticClassificationModel : BinaryClassificationModel
{
    // The log odds of a row are _centerLogOdds + Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the digits
    // that Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
    private readonly double _centerLogOdds;
    private readonly double[] _centers;
    private readonly double[] _slopes;

    // Takes over both arrays, so the caller must not change them later.
    internal LogisticClassificationModel(double centerLogOdds, double[] centers, double[] slopes, LabelRule labelRule,
        double penalty, int iterations, double errorBound) : base(slopes.Length, labelRule)
    {
        _centerLogOdds = centerLogOdds;
        _centers = centers;
        _slopes = slopes;
        Intercept = Combine([]);
        Penalty = penalty;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Log odds of the positive label when all input features are zero.</summary>
    public double Intercept { get; }

    /// <summary>Slopes in input column order, on the transformed scale when fitted after a transform.</summary>
    /// <remarks>A slope is the change in the log odds of the positive label when its feature increases by one.</remarks>
    public ReadOnlySpan<double> Slopes => _slopes;

    /// <summary>Multiplier used for half the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Number of iterations that the fit took.</summary>
    public int Iterations { get; }

    /// <summary>Upper bound on how far the probabilities of the training rows are from those of the exact fit.</summary>
    /// <remarks>
    /// Take the differences between this model's probabilities for the training rows and those of the exact fit. Their
    /// root mean square is at most this bound. The bound comes from the gradient of the loss. It does not include the
    /// rounding error in that gradient or in a prediction.
    /// </remarks>
    public double ErrorBound { get; }

    /// <inheritdoc/>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        double[]? buffer = null;
        var centered = new double[FeatureCount];
        for (var row = 0; row < destination.Length; row++)
        {
            var values = DenseData.ReadRow(features, row, ref buffer);
            TensorPrimitives.Subtract(values, _centers, centered);
            destination[row] = _centerLogOdds + TensorPrimitives.Dot<double>(centered, _slopes);
            if (!double.IsFinite(destination[row]))
            {
                // A step on the way can overflow even if the result does not.
                destination[row] = Combine(values);
            }
        }
    }

    // Rounds once, at the end. This is far slower than an ordinary sum. No values stand for zeros.
    private double Combine(ReadOnlySpan<double> values)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(_centerLogOdds, 1);
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(-_centers[j], _slopes[j]);
            if (!values.IsEmpty)
            {
                sum.AddProduct(values[j], _slopes[j]);
            }
        }

        return sum.GetSum();
    }
}
