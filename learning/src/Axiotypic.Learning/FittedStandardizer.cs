// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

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
            TensorPrimitives.Divide<double>(means, multipliers, reportedMeans);
            TensorPrimitives.Divide<double>(scales, multipliers, reportedScales);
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
            if (features.Strides[1] == 1 && features.TryGetSpan([row, 0], FeatureCount, out var values))
            {
                if (_inputScaling is not null)
                {
                    TensorPrimitives.Multiply(values, _inputScaling.Multipliers, output);
                    values = output;
                }

                TensorPrimitives.Subtract(values, _means, output);
                if (_meanRemainders is not null)
                {
                    TensorPrimitives.Subtract<double>(output, _meanRemainders, output);
                }

                TensorPrimitives.Divide<double>(output, _scales, output);
                if (TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output))
                {
                    continue;
                }
            }

            for (var j = 0; j < FeatureCount; j++)
            {
                var x = features[row, j];
                if (_inputScaling is not null)
                {
                    x *= _inputScaling.Multipliers[j];
                }

                var remainder = _meanRemainders?[j] ?? 0;
                var delta = (x - _means[j]) - remainder;
                // Subtracting finite numbers of opposite signs can overflow before scaling.
                var result = double.IsFinite(delta)
                    ? delta / _scales[j]
                    : 2 * (((x * 0.5) - (_means[j] * 0.5) - (remainder * 0.5)) / _scales[j]);
                if (!double.IsFinite(result))
                {
                    throw new OverflowException($"Standardized value at row {row}, column {j} is outside the finite double range.");
                }

                output[j] = result;
            }
        }
    }

    private int OutputLength(in ReadOnlyTensorSpan<double> features)
    {
        var (rows, columns) = DenseData.Shape(features);
        if (columns != FeatureCount)
        {
            throw new ArgumentException($"Expected {FeatureCount} features per row.", nameof(features));
        }

        return checked(rows * columns);
    }

    private sealed record InputScaling(double[] Multipliers, double[] ReportedMeans, double[] ReportedScales);
}
