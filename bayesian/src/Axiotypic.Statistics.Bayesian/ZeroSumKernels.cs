// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Maps each row of a matrix to a column with one more value, so that the column adds up to zero.</summary>
/// <remarks>
/// The rows of the input have K − 1 values each. The matrix of this map is the first K − 1 columns of the Householder
/// reflection that takes the last axis to the direction −(1, …, 1). Its columns are orthonormal and each adds up to zero, so
/// independent standard normal values give the covariance I − J/K, where J is a matrix of ones. With S the sum of a row,
/// every result but the last is xᵢ − S / (K + √K), and the last is −S / √K. This takes K steps, where the full matrix would
/// take K².
/// <para>
/// A row of the input becomes a column of the result, so a second map works on the other side of a table and turns it
/// back. Each row of the second result is a weighted sum of columns that add up to zero, so it adds up to zero too.
/// </para>
/// </remarks>
internal static class ZeroSumKernels
{
    internal static void Effects(ReadOnlySpan<double> values, Span<double> result)
    {
        // Each row gains one value.
        var rows = result.Length - values.Length;
        var width = values.Length / rows;
        var (shift, last) = Divisors(width);
        for (var i = 0; i < rows; i++)
        {
            var row = values.Slice(i * width, width);
            var sum = InterleavedSums.Sum(row);
            var change = sum / shift;
            for (var j = 0; j < width; j++)
            {
                result[(j * rows) + i] = row[j] - change;
            }

            result[(width * rows) + i] = -sum / last;
        }
    }

    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, Span<double> target)
    {
        var rows = upstream.Length - target.Length;
        var width = target.Length / rows;
        var (shift, last) = Divisors(width);
        for (var i = 0; i < rows; i++)
        {
            // Every value of the row changes the sum by the same amount.
            var total = 0.0;
            for (var j = 0; j < width; j++)
            {
                total += upstream[(j * rows) + i];
            }

            var change = (total / shift) + (upstream[(width * rows) + i] / last);
            var row = target.Slice(i * width, width);
            for (var j = 0; j < width; j++)
            {
                row[j] += upstream[(j * rows) + i] - change;
            }
        }
    }

    private static (double Shift, double Last) Divisors(int width)
    {
        var count = width + 1;
        var root = Math.Sqrt(count);
        return (count + root, root);
    }
}
