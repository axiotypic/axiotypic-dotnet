// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>Fits a separate location and scale for every feature.</summary>
public sealed class Standardizer
{
    internal Standardizer()
    {
    }

    /// <summary>Learns the column means and scales from a nonempty matrix.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <returns>The column means and scales to reuse on new rows.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is too small to represent.</exception>
    public FittedStandardizer Fit(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        return FitSpan(features.AsReadOnlyTensorSpan());
    }

    /// <summary>Learns the column means and scales from a borrowed matrix.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <returns>The column means and scales to reuse on new rows.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is too small to represent.</exception>
    public FittedStandardizer FitSpan(in ReadOnlyTensorSpan<double> features)
    {
        _ = DenseData.TrainingShape(features.Lengths);
        DenseData.CheckFeatures(features);
        return FitValidated(features, []);
    }

    /// <summary>Learns weighted column means and scales, for rows that count for more or less than others.</summary>
    /// <param name="features">A nonempty matrix with one row per observation.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <remarks>
    /// The mean is m = Σwx / Σw and the scale is the square root of Σw(x − m)² / Σw. A row with weight 2 has the same
    /// effect as two copies of that row, and a row with weight 0 has none.
    /// </remarks>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value or a weight is not
    /// valid.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is too small to represent.</exception>
    public FittedStandardizer FitWeighted(Tensor<double> features, double[] weights)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(weights);
        return FitWeightedSpan(features.AsReadOnlyTensorSpan(), weights);
    }

    /// <summary>Learns weighted column means and scales from a borrowed matrix.</summary>
    /// <inheritdoc cref="FitWeighted"/>
    public FittedStandardizer FitWeightedSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> weights)
    {
        var (rows, columns) = DenseData.TrainingShape(features.Lengths);
        DenseData.CheckFeatures(features);
        RowWeights.Check(weights, rows);
        if (RowWeights.FindPositive(weights) is not { } positive)
        {
            return FitValidated(features, OrNone(weights));
        }

        var values = DenseData.CopyRows(features, positive);
        return FitValidated(new ReadOnlyTensorSpan<double>(values, [positive.Length, columns]),
            OrNone(RowWeights.Select(weights, positive)));

        // Rows that all count once give the same bits as a fit without weights.
        static ReadOnlySpan<double> OrNone(ReadOnlySpan<double> weights) => weights.ContainsAnyExcept(1) ? weights : [];
    }

    internal (FittedStandardizer Transform, double[] Data) FitAndTransformValidated(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> weights, CancellationToken cancellationToken)
    {
        var length = checked((int)features.FlattenedLength);
        var transform = FitValidated(features, weights);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[length];
        transform.TransformValidated(features, data);
        return (transform, data);
    }

    // The same configuration object is usable on its own and as a step in a pipeline. The weights are all above 0, or
    // the span is empty and every row counts once.
#pragma warning disable CA1822
    internal FittedStandardizer FitValidated(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> weights)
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
                var column = DenseData.ReadColumn(features, j, scratch);
                scales[j] = Scale(column, weights);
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
                    PinnedPrimitives.Multiply(column, multipliers[j], scratch);
                    column = scratch;
                    scales[j] = Scale(column, weights);
                }

                var (mean, remainder) = weights.IsEmpty
                    ? TrainingMean.Compute(column, scratch) : WeightedMoments.Mean(column, weights);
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

        static double Scale(ReadOnlySpan<double> column, ReadOnlySpan<double> weights)
        {
            if (weights.IsEmpty)
            {
                return Stats.PopulationStandardDeviation(column);
            }

            var (value, exponent) = WeightedMoments.StandardDeviation(column, weights);
            return Math.ScaleB(value, exponent);
        }
    }
}
