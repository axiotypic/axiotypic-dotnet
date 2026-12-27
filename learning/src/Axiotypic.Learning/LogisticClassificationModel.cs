// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A fitted logistic regression on the feature scale supplied to the classifier.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class LogisticClassificationModel : BinaryClassificationModel, ISparseBinaryClassificationModel
{
    // The log odds of a row are _centerLogOdds + Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the digits
    // that Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
    private readonly double _centerLogOdds;
    private readonly double[] _centers;
    private readonly double[] _slopes;

    // What the intercept loses when it is rounded to a double.
    private readonly double _interceptRemainder;

    // Takes over both arrays, so the caller must not change them later.
    internal LogisticClassificationModel(double centerLogOdds, double[] centers, double[] slopes, LabelRule labelRule,
        double penalty, int iterations, double errorBound) : base(slopes.Length, labelRule)
    {
        _centerLogOdds = centerLogOdds;
        _centers = centers;
        _slopes = slopes;
        var sum = CenteredSum();
        Intercept = sum.GetSum();
        sum.AddProduct(Intercept, -1);
        _interceptRemainder = sum.GetSum();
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
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLogOdds(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        var output = new double[features.RowCount];
        PredictChecked(features, output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        SparseData.CheckFeatures(features, FeatureCount);
        PredictChecked(features, destination);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictProbabilities(SparseMatrix<double> features)
    {
        var output = PredictLogOdds(features);
        LogOdds.ToProbabilities(output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination)
    {
        PredictLogOddsInto(features, destination);
        LogOdds.ToProbabilities(destination);
    }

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
                destination[row] = PredictExactly(values);
            }
        }
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double PredictExactly(ReadOnlySpan<double> values)
    {
        var sum = CenteredSum();
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(values[j], _slopes[j]);
        }

        return sum.GetSum();
    }

    // The log odds for a row of zeros.
    private ExactProductSum CenteredSum()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(_centerLogOdds, 1);
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(-_centers[j], _slopes[j]);
        }

        return sum;
    }

    // Subtracting the centers would fill in the zeros, so this starts from the intercept. If a column varies little around a
    // large value, its product nearly cancels the intercept. The sum therefore also adds up what each step loses to
    // rounding, as in algorithm Dot2 of Ogita, Rump and Oishi (https://doi.org/10.1137/030601818).
    private void PredictChecked(SparseMatrix<double> features, Span<double> destination)
    {
        for (var row = 0; row < destination.Length; row++)
        {
            var columns = features.RowColumns(row);
            var values = features.RowValues(row)[..columns.Length];
            var (sum, lost) = (Intercept, _interceptRemainder);
            for (var k = 0; k < columns.Length; k++)
            {
                var slope = _slopes[columns[k]];
                var product = values[k] * slope;
                lost += Math.FusedMultiplyAdd(values[k], slope, -product);
                var next = sum + product;
                var back = next - sum;
                lost += sum - (next - back) + (product - back);
                sum = next;
            }

            destination[row] = double.IsFinite(sum + lost) ? sum + lost : PredictExactly(columns, values);
        }
    }

    private double PredictExactly(ReadOnlySpan<int> columns, ReadOnlySpan<double> values)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(Intercept, 1);
        sum.AddProduct(_interceptRemainder, 1);
        for (var k = 0; k < columns.Length; k++)
        {
            sum.AddProduct(values[k], _slopes[columns[k]]);
        }

        return sum.GetSum();
    }
}
