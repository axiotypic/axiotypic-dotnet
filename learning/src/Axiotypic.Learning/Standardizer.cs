// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Configures feature transformations to fit on the training rows.</summary>
public static class Transforms
{
    /// <summary>Centers each column and divides by its training population standard deviation.</summary>
    public static Standardizer Standardize() => new();
}

/// <summary>Fits a separate location and scale for every feature.</summary>
public sealed class Standardizer
{
    internal Standardizer()
    {
    }

    /// <summary>Learns the column means and scales from a nonempty matrix.</summary>
    public FittedStandardizer Fit(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        return FitSpan(features.AsReadOnlyTensorSpan());
    }

    /// <summary>Learns the column means and scales from a borrowed matrix.</summary>
    public FittedStandardizer FitSpan(in ReadOnlyTensorSpan<double> features)
    {
        var (rows, _) = DenseData.Shape(features);
        ArgumentOutOfRangeException.ThrowIfZero(rows, nameof(features));
        DenseData.CheckFeatures(features);
        return FitValidated(features);
    }

    // The same configuration object is usable on its own and as a step in a pipeline.
#pragma warning disable CA1822
    internal FittedStandardizer FitValidated(in ReadOnlyTensorSpan<double> features)
#pragma warning restore CA1822
    {
        var rows = (int)features.Lengths[0];
        var columns = (int)features.Lengths[1];
        var means = new double[columns];
        var scales = new double[columns];
        double[]? remainders = null;
        double[]? multipliers = null;
        var buffer = ArrayPool<double>.Shared.Rent(rows);
        try
        {
            var scratch = buffer.AsSpan(0, rows);
            for (var j = 0; j < columns; j++)
            {
                if (features.Strides[0] != 1 || !features.TryGetSpan([0, j], rows, out var column))
                {
                    for (var i = 0; i < rows; i++)
                    {
                        scratch[i] = features[i, j];
                    }

                    column = scratch;
                }

                scales[j] = SpanPrimitives.PopulationStandardDeviation(column);
                if (scales[j] == 0)
                {
                    if (column.ContainsAnyExcept(column[0]))
                    {
                        throw new OverflowException($"The scale of column {j} is too small to represent.");
                    }

                    means[j] = column[0];
                    scales[j] = 1;
                    continue;
                }

                if (double.IsSubnormal(scales[j]))
                {
                    // Keep the mean, its remainder and the divisor in the same units. Multiplying by
                    // 2^96 brings even double.Epsilon / rows into the normal range without rounding.
                    if (multipliers is null)
                    {
                        multipliers = new double[columns];
                        Array.Fill(multipliers, 1);
                    }

                    multipliers[j] = Math.ScaleB(1, 96);
                    TensorPrimitives.Multiply(column, multipliers[j], scratch);
                    column = scratch;
                    scales[j] = SpanPrimitives.PopulationStandardDeviation(column);
                }

                var (mean, remainder) = TrainingMean.Compute(column, scratch);
                if (!double.IsFinite(mean) || !double.IsFinite(scales[j]))
                {
                    throw new OverflowException($"Column {j} has a nonfinite location or scale.");
                }

                means[j] = mean;
                if (remainder != 0)
                {
                    remainders ??= new double[columns];
                    remainders[j] = remainder;
                }
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }

        return new FittedStandardizer(means, scales, remainders, multipliers);
    }
}
