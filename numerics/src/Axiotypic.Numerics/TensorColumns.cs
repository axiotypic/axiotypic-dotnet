// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Reduces neighboring columns of a table of doubles together, one in each lane of a vector.</summary>
/// <remarks>
/// <para>
/// Every column adds its values in the order of <see cref="InterleavedSums"/>, so a result has the same bits as that of
/// the column alone, whatever the width of a vector.
/// </para>
/// <para>
/// The values start at the first value of the first column and end at the last value of the last one. The destination
/// has one element for each column, and holds infinity at first. Each column has at least two values. The caller
/// reduces alone each column whose element is infinite at the end. That is one after the last whole vector, or one that
/// needs a more careful calculation. The result of a column with a missing value is NaN.
/// </para>
/// </remarks>
internal static class TensorColumns
{
    internal delegate void Reduction(ReadOnlySpan<double> values, int step, Span<double> destination);

    public static void Mean(ReadOnlySpan<double> values, int step, Span<double> destination)
    {
        var length = GetLength(values, step, destination);

        for (var i = 0; i <= destination.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            var (sum, squares) = GetDeviations(values[i..], step, length, Vector<double>.Zero);

            // Only a missing value gives a NaN among the squares. Return the same NaN as MeanAccumulator even if
            // the input has a different payload. An overflow in the sum needs the reduced sum of the column alone.
            Vector.ConditionalSelect(
                Vector.IsFinite(sum),
                sum / new Vector<double>(length),
                Vector.ConditionalSelect(Vector.IsNaN(squares), new Vector<double>(double.NaN), Vector<double>.PositiveInfinity))
                .CopyTo(destination[i..]);
        }
    }

    public static void Variance(ReadOnlySpan<double> values, int step, Span<double> destination) =>
        Variance(values, step, destination, GetLength(values, step, destination) - 1);

    public static void PopulationVariance(ReadOnlySpan<double> values, int step, Span<double> destination) =>
        Variance(values, step, destination, GetLength(values, step, destination));

    public static void StandardDeviation(ReadOnlySpan<double> values, int step, Span<double> destination)
    {
        Variance(values, step, destination);
        TensorPrimitives.Sqrt(destination, destination);
    }

    public static void PopulationStandardDeviation(ReadOnlySpan<double> values, int step, Span<double> destination)
    {
        PopulationVariance(values, step, destination);
        TensorPrimitives.Sqrt(destination, destination);
    }

    private static int GetLength(ReadOnlySpan<double> values, int step, ReadOnlySpan<double> destination) =>
        ((values.Length - destination.Length) / step) + 1;

    private static void Variance(ReadOnlySpan<double> values, int step, Span<double> destination, double divisor)
    {
        var length = GetLength(values, step, destination);
        var count = new Vector<double>(length);

        for (var i = 0; i <= destination.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            var (total, sizes) = GetDeviations(values[i..], step, length, Vector<double>.Zero);
            var mean = total / count;
            var (sum, squares) = GetDeviations(values[i..], step, length, mean);

            // The deviations add up to zero, except for the rounding of the mean.
            squares -= sum * sum / count;

            for (var lane = 0; lane < Vector<double>.Count; lane++)
            {
                if (SampleVariance.IsAccurate<double>(squares[lane], mean[lane], length))
                {
                    destination[i + lane] = squares[lane] / divisor;
                }
                else if (double.IsNaN(sizes[lane]))
                {
                    destination[i + lane] = double.NaN;
                }
            }
        }
    }

    /// <summary>
    /// Gets the sum of the deviations of each column from its center, and the sum of their squares, for the first
    /// columns that fill a vector.
    /// </summary>
    private static (Vector<double> Sum, Vector<double> Squares) GetDeviations(
        ReadOnlySpan<double> values, int step, int length, Vector<double> center)
    {
        // Eight running sums and eight sums of squares do not fit in the registers of every processor, so add the even
        // rows before the odd ones.
        var blocks = length - (length % InterleavedSums.Lanes);
        var (evenSum, evenSquares) = GetAlternateDeviations(values, step, blocks, center);
        var (oddSum, oddSquares) = GetAlternateDeviations(values[step..], step, blocks, center);
        var (tailSum, tailSquares) = (Vector<double>.Zero, Vector<double>.Zero);

        for (var row = blocks; row < length; row++)
        {
            var deviation = new Vector<double>(values[(row * step)..]) - center;
            tailSum += deviation;
            tailSquares += deviation * deviation;
        }

        return (evenSum + oddSum + tailSum, evenSquares + oddSquares + tailSquares);
    }

    /// <summary>Does so for every other row of a whole number of blocks, starting with the first.</summary>
    private static (Vector<double> Sum, Vector<double> Squares) GetAlternateDeviations(
        ReadOnlySpan<double> values, int step, int length, Vector<double> center)
    {
        Vector<double> sum0 = default, sum1 = default, sum2 = default, sum3 = default;
        Vector<double> squares0 = default, squares1 = default, squares2 = default, squares3 = default;

        for (var row = 0; row < length; row += InterleavedSums.Lanes)
        {
            var d0 = new Vector<double>(values[(row * step)..]) - center;
            var d1 = new Vector<double>(values[((row + 2) * step)..]) - center;
            var d2 = new Vector<double>(values[((row + 4) * step)..]) - center;
            var d3 = new Vector<double>(values[((row + 6) * step)..]) - center;
            sum0 += d0;
            sum1 += d1;
            sum2 += d2;
            sum3 += d3;
            squares0 += d0 * d0;
            squares1 += d1 * d1;
            squares2 += d2 * d2;
            squares3 += d3 * d3;
        }

        return ((sum0 + sum2) + (sum1 + sum3), (squares0 + squares2) + (squares1 + squares3));
    }
}
