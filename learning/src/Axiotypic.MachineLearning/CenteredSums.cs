// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

internal static class CenteredSums
{
    // Returns Σ (xⱼ − cⱼ) wⱼ. The magnitude is the sum of the sizes of its terms, which tells how many digits cancel. One
    // pass gives both, without a buffer for the centered row.
    internal static double Compute(ReadOnlySpan<double> values, double[] centers, ReadOnlySpan<double> slopes,
        out double magnitude)
    {
        var sum = 0.0;
        magnitude = 0;
        var j = 0;
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
        {
            Vector<double> sums = default, magnitudes = default;
            for (; j <= values.Length - Vector<double>.Count; j += Vector<double>.Count)
            {
                var centered = new Vector<double>(values[j..]) - new Vector<double>(centers, j);
                var terms = centered * new Vector<double>(slopes[j..]);
                sums += terms;
                magnitudes += Vector.Abs(terms);
            }

            sum = Vector.Sum(sums);
            magnitude = Vector.Sum(magnitudes);
        }

        for (; j < values.Length; j++)
        {
            var term = (values[j] - centers[j]) * slopes[j];
            sum += term;
            magnitude += Math.Abs(term);
        }

        return sum;
    }

    // The score of a row of zeros is the score at the centers less their dot product with the slopes. Keep the
    // exact result for predictions where even the remainder of the rounded intercept loses significant digits.
    internal static (double Value, double Remainder, ExactProductSum Exact) Intercept(ReadOnlySpan<double> centers,
        ReadOnlySpan<double> slopes, double centerValue, double centerRemainder = 0)
    {
        var sum = ExactDotProduct.Compute(centers, slopes);
        sum.Multiply(-1);
        sum.AddProduct(centerValue, 1);
        sum.AddProduct(centerRemainder, 1);
        var value = sum.GetSum();

        // An exact sum takes finite numbers only.
        if (!double.IsFinite(value))
        {
            return (value, 0, sum);
        }

        var remainder = sum;
        remainder.AddProduct(value, -1);
        return (value, remainder.GetSum(), sum);
    }

    // Subtracting the centers would fill in the zeros. Start from the intercept and keep the rounding errors,
    // because a column with a large offset can almost cancel it. See algorithm Dot2 of Ogita, Rump and Oishi
    // (https://doi.org/10.1137/030601818).
    internal static double ComputeSparse(ReadOnlySpan<int> columns, ReadOnlySpan<double> values,
        ReadOnlySpan<double> slopes, double intercept, double remainder, out double magnitude)
    {
        values = values[..columns.Length];
        var sum = intercept;
        magnitude = Math.Abs(intercept);
        for (var k = 0; k < columns.Length; k++)
        {
            var slope = slopes[columns[k]];
            var product = values[k] * slope;
            remainder += Math.FusedMultiplyAdd(values[k], slope, -product);
            var next = sum + product;
            var back = next - sum;
            remainder += sum - (next - back) + (product - back);
            sum = next;
            magnitude += Math.Abs(product);
        }

        return sum + remainder;
    }

    // Gather the slopes one block at a time. ExactProductSum.AddProduct would allocate for each term, and ties
    // can be common, as in counts of words.
    internal static ExactProductSum ComputeSparseExactly(ReadOnlySpan<int> columns, ReadOnlySpan<double> values,
        ReadOnlySpan<double> slopes, ExactProductSum sum)
    {
        const int Size = 256;
        Span<double> block = stackalloc double[Math.Min(Size, columns.Length)];
        while (!columns.IsEmpty)
        {
            var count = Math.Min(Size, columns.Length);
            for (var k = 0; k < count; k++)
            {
                block[k] = slopes[columns[k]];
            }

            sum.Add(ExactDotProduct.Compute(values[..count], block[..count]));
            columns = columns[count..];
            values = values[count..];
        }

        return sum;
    }
}
