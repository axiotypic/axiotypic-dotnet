// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Builds and scores mixed rows without retaining a matrix for each subset.</summary>
internal sealed class DenseSubsets(ShapPredictor predictor, int[] bits, double[] scores)
{
    private readonly double[] _features = new double[scores.Length * bits.Length];

    internal (double Center, double Remainder) Mean(in ReadOnlyTensorSpan<double> reference,
        in ReadOnlyTensorSpan<double> rows, int query, int mask, CancellationToken token)
    {
        var count = (int)reference.Lengths[0];
        var total = new CompensatedTotal();
        var first = 0;
        while (first < count)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(count - first, scores.Length);
            // All omitted columns come from the same reference row, including any actual missing values.
            var mixed = _features.AsSpan(0, length * bits.Length);
            MixedRows.Copy(reference, first, length, bits.Length, mixed);
            for (var column = 0; column < bits.Length; column++)
            {
                if ((mask & bits[column]) != 0)
                {
                    MixedRows.SetColumn(mixed, bits.Length, column, rows[query, column]);
                }
            }

            var destination = scores.AsSpan(0, length);
            predictor.Score(_features.AsReadOnlyTensorSpan([length, bits.Length]), destination,
                first, query, mask, token);
            for (var row = 0; row < length; row++)
            {
                total.Add(destination[row]);
            }

            first += length;
        }

        return total.Mean(count);
    }
}
