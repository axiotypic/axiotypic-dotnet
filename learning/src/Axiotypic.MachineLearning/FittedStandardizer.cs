// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Applies the training means and scales to another feature matrix.</summary>
public sealed class FittedStandardizer
{
    private readonly double[] _means;
    private readonly double[] _scales;
    private readonly double[]? _meanRemainders;
    private readonly InputScaling? _inputScaling;

    internal FittedStandardizer(double[] means, double[] scales, double[]? meanRemainders, double[]? multipliers)
    {
        _means = means;
        _scales = scales;
        _meanRemainders = meanRemainders;
        if (multipliers is not null)
        {
            // Only the public summaries are rounded back to the original feature units.
            var reportedMeans = new double[means.Length];
            var reportedScales = new double[scales.Length];
            PinnedPrimitives.Divide<double>(means, multipliers, reportedMeans);
            PinnedPrimitives.Divide<double>(scales, multipliers, reportedScales);
            _inputScaling = new InputScaling(multipliers, reportedMeans, reportedScales);
        }
    }

    // The state that a transformation reads. Means and Scales are rounded summaries of it.
    internal (double[] Means, double[] Scales, double[]? MeanRemainders, double[]? Multipliers) State =>
        (_means, _scales, _meanRemainders, _inputScaling?.Multipliers);

    /// <summary>Number of training features.</summary>
    public int FeatureCount => _means.Length;

    /// <summary>Training means rounded to double precision. Centering retains any remainder from the origin shift.</summary>
    public ReadOnlySpan<double> Means => _inputScaling?.ReportedMeans ?? _means;

    /// <summary>Rounded population standard deviations, with scale one for constant columns.</summary>
    /// <remarks>Transformation retains additional precision for subnormal scales.</remarks>
    public ReadOnlySpan<double> Scales => _inputScaling?.ReportedScales ?? _scales;

    /// <summary>Returns a new row-major tensor with the same shape as the input.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A standardized value is outside the finite double range.</exception>
    public Tensor<double> Transform(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var length = OutputLength(view);
        DenseData.CheckFeatures(view);
        var output = new double[length];
        TransformValidated(view, output);
        return Tensor.Create(output, features.Lengths);
    }

    /// <summary>Writes the flattened row-major result into a disjoint buffer of exactly rows × columns values.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer for all entries, one complete row after another.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, a value is not finite,
    /// or the destination has the wrong length or overlaps the features.</exception>
    /// <exception cref="OverflowException">A standardized value is outside the finite double range.</exception>
    public void TransformInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (OutputLength(features) != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per feature value.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination);
        TransformValidated(features, destination);
    }

    internal void TransformValidated(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        for (var row = 0; row < features.Lengths[0]; row++)
        {
            var output = destination.Slice(row * FeatureCount, FeatureCount);
            var values = DenseData.ReadRow(features, row, output);
            if (_inputScaling is not null)
            {
                PinnedPrimitives.Multiply(values, _inputScaling.Multipliers, output);
                values = output;
            }

            PinnedPrimitives.Subtract(values, _means, output);
            if (_meanRemainders is not null)
            {
                PinnedPrimitives.Subtract<double>(output, _meanRemainders, output);
            }

            PinnedPrimitives.Divide<double>(output, _scales, output);
            if (TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output))
            {
                continue;
            }

            for (var j = 0; j < FeatureCount; j++)
            {
                output[j] = TransformValue(features[row, j], row, j);
            }
        }
    }

    // The frame adapter has already filled and checked the column. Avoid a second array and one tensor slice per row.
    internal void TransformColumn(Span<double> values, string name, int[]? sourceRows)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(FeatureCount, 1);
        for (var row = 0; row < values.Length; row++)
        {
            values[row] = TransformValue(values[row], sourceRows?[row] ?? row, 0, name);
        }
    }

    private double TransformValue(double x, int row, int column, string? name = null)
    {
        var scaled = _inputScaling is null ? x : x * _inputScaling.Multipliers[column];
        var remainder = _meanRemainders?[column] ?? 0;
        var delta = (scaled - _means[column]) - remainder;
        double result;
        if (double.IsFinite(delta))
        {
            result = delta / _scales[column];
        }
        else
        {
            // Halving leaves room to subtract a center of the opposite sign. If doubling the input to
            // preserve a half unit already overflowed, halve once more before applying the multiplier.
            var factor = double.IsFinite(scaled) ? 2.0 : 4.0;
            var reduced = double.IsFinite(scaled) ? scaled / factor : (x / factor) * _inputScaling!.Multipliers[column];
            result = factor * ((reduced - (_means[column] / factor) - (remainder / factor)) / _scales[column]);
        }

        if (!double.IsFinite(result))
        {
            if (name is not null)
            {
                throw new OverflowException($"Scaled value of '{name}' at row {row} is outside the finite double range.");
            }

            throw new OverflowException($"Standardized value at row {row}, column {column} is outside the finite double range.");
        }

        return result;
    }

    private int OutputLength(in ReadOnlyTensorSpan<double> features) =>
        checked(DenseData.CheckWidth(features, FeatureCount) * FeatureCount);

    private sealed record InputScaling(double[] Multipliers, double[] ReportedMeans, double[] ReportedScales);
}
