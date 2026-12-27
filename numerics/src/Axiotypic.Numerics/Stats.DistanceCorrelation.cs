// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

public static partial class Stats
{
    // Below this, the distance correlation takes longer with vectors than without.
    private const int MinimumVectorizedPairs = 32;

    /// <summary>
    /// Gets the distance correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="DistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T DistanceCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return DistanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the distance correlation of two sequences of the same length, with at least two pairs, computed in
    /// <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the statistic of
    /// <see href="https://doi.org/10.1214/009053607000000505">Székely, Rizzo and Bakirov (2007)</see>. It measures
    /// dependence of any shape, including a curve that rises and then falls, which can leave the Pearson and Spearman
    /// correlations at zero. The result is from 0 to 1 and has no sign. It compares how far apart each two values of x
    /// are with how far apart the same two values of y are. It is not <see cref="DistanceMetric.Correlation"/>, which
    /// is one minus the Pearson correlation.
    /// </para>
    /// <para>
    /// A small sample gives a result well above zero even when nothing connects x and y. To compare samples of
    /// different sizes use
    /// <see cref="BiasCorrectedSquaredDistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>.
    /// </para>
    /// <para>
    /// For a p-value use <c>Pairings</c> of <see cref="PermutationTest"/> with
    /// <see cref="AlternativeHypothesis.Greater"/>, because only a large result shows a connection. If values repeat,
    /// square the result in the callback and round the square to 13 digits. Rounding error can otherwise hide ties near
    /// zero, and the p-value is then too small. The test compares the rounded squares, so two that differ by less count
    /// as a tie, and the p-value can be too large. An outlier can bring them that close, so do not keep fewer digits.
    /// </para>
    /// <para>
    /// The result is NaN if a value is missing or infinite, or if every value of either sequence is the same. It is also
    /// NaN if two values of a sequence are further apart than a <see cref="double"/> can hold and one of them does not
    /// fit in one, as a <see cref="System.Numerics.Decimal128"/> may not. Differences that are all too small for a
    /// <see cref="double"/> count as none. The time grows with the square of the number of pairs, and the memory with
    /// the number of pairs. The buffers are rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult DistanceCorrelation<TX, TY, TResult>(this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        // Rounding can carry a square just below zero. Max keeps NaN.
        var square = GetSquaredDistanceCorrelation(x, y, isCorrected: false);
        return TResult.CreateChecked(Math.Sqrt(Math.Max(square, 0.0)));
    }

    /// <summary>
    /// Gets the bias-corrected square of the distance correlation of two sequences of the same length, with at least
    /// four pairs.
    /// </summary>
    /// <inheritdoc cref="BiasCorrectedSquaredDistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T BiasCorrectedSquaredDistanceCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return BiasCorrectedSquaredDistanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the bias-corrected square of the distance correlation of two sequences of the same length, with at least
    /// four pairs, computed in <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the statistic of <see href="https://doi.org/10.1016/j.jmva.2013.02.012">Székely and Rizzo (2013)</see>.
    /// It estimates the square of
    /// <see cref="DistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>, and is near zero on
    /// average when nothing connects x and y, whatever the size of the sample. The result is from -1 to 1. A negative
    /// one is not a sign of opposite movement. It is an estimate that fell below zero by chance, so do not take its
    /// root. For a p-value do as for the distance correlation, but round the result itself and not its square.
    /// </para>
    /// <para>
    /// The result is NaN if a value is missing or infinite. It is also NaN if all the values of a sequence are the
    /// same, or all but its smallest and its largest, because the correction then leaves no spread. Distances too large
    /// or too small for a <see cref="double"/> have the same effect as in the distance correlation, but those of the
    /// smallest and the largest value do not matter. The time and memory are those of the distance correlation.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than four
    /// pairs.</exception>
    public static TResult BiasCorrectedSquaredDistanceCorrelation<TX, TY, TResult>(
        this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        if (x.Length < 4)
        {
            NumericsArgumentException.Throw("A bias-corrected distance correlation needs at least four pairs.");
        }

        using var bufferX = new PooledBuffer<TX>(x.Length);
        using var bufferY = new PooledBuffer<TY>(y.Length);

        return TryPullInEnds(x, bufferX.Values) && TryPullInEnds(y, bufferY.Values)
            ? TResult.CreateChecked(
                GetSquaredDistanceCorrelation<TX, TY>(bufferX.Values, bufferY.Values, isCorrected: true))
            : TResult.NaN;
    }

    /// <summary>
    /// Copies the values, with the smallest moved up to the second smallest and the largest down to the second
    /// largest. Returns <see langword="false"/> if a value is missing or infinite.
    /// </summary>
    /// <remarks>
    /// Moving an end changes its distance to every other value by the same amount, and the corrected centering
    /// removes any such change. So the statistic stays the same, but the arithmetic does not: the distances to an
    /// outlier would otherwise cancel and take the digits of the rest with them. What is left is constant only if the
    /// statistic is undefined.
    /// </remarks>
    private static bool TryPullInEnds<T>(ReadOnlySpan<T> values, Span<T> destination)
        where T : struct, INumber<T>
    {
        foreach (var value in values)
        {
            if (!T.IsFinite(value))
            {
                return false;
            }
        }

        var (smallest, low) = values[0] <= values[1] ? (values[0], values[1]) : (values[1], values[0]);
        var (high, largest) = (smallest, low);

        foreach (var value in values[2..])
        {
            if (value < low)
            {
                (smallest, low) = value < smallest ? (value, smallest) : (smallest, value);
            }

            if (value > high)
            {
                (high, largest) = value > largest ? (largest, value) : (value, largest);
            }
        }

        for (var i = 0; i < values.Length; i++)
        {
            destination[i] = T.Clamp(values[i], low, high);
        }

        return true;
    }

    private static double GetSquaredDistanceCorrelation<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, bool isCorrected)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        using var valuesX = new PooledBuffer<double>(x.Length);
        using var valuesY = new PooledBuffer<double>(y.Length);

        if (!TryScale(x, valuesX.Values) || !TryScale(y, valuesY.Values))
        {
            return double.NaN;
        }

        using var offsetsX = new PooledBuffer<double>(x.Length);
        using var offsetsY = new PooledBuffer<double>(y.Length);
        GetCenteringOffsets(valuesX.Values, offsetsX.Values, isCorrected);
        GetCenteringOffsets(valuesY.Values, offsetsY.Values, isCorrected);

        return CorrelateCenteredDistances(
            valuesX.Values, valuesY.Values, offsetsX.Values, offsetsY.Values, withDiagonal: !isCorrected);
    }

    /// <summary>
    /// Shifts the values and divides them by a power of two, so that no distance or product can overflow. Returns
    /// <see langword="false"/> if they are all the same, or if one is not a finite number, because the result is then
    /// NaN and needs no distances.
    /// </summary>
    private static bool TryScale<T>(ReadOnlySpan<T> values, Span<double> destination)
        where T : struct, INumber<T>
    {
        var center = new SampleCenter<T, double>(values);

        for (var i = 0; i < values.Length; i++)
        {
            destination[i] = center.GetValue(values[i]);

            if (!double.IsFinite(destination[i]))
            {
                return false;
            }
        }

        return !center.IsConstant;
    }

    /// <summary>
    /// Gets the amounts that center the table of distances. The centered distance from i to j is the distance less
    /// the offsets of i and of j.
    /// </summary>
    /// <remarks>
    /// Plain centering takes away the mean of the row and of the column and adds back the mean of the table. The
    /// corrected kind divides the sums by smaller counts.
    /// </remarks>
    private static void GetCenteringOffsets(ReadOnlySpan<double> values, Span<double> offsets, bool isCorrected)
    {
        offsets.Clear();

        for (var i = AddRowsOfDistances(values, offsets); i < values.Length; i++)
        {
            var value = values[i];
            var sum = 0.0;

            for (var j = i + 1; j < values.Length; j++)
            {
                var distance = Math.Abs(value - values[j]);
                offsets[j] += distance;
                sum += distance;
            }

            offsets[i] += sum;
        }

        var total = 0.0;

        foreach (var sum in offsets)
        {
            total += sum;
        }

        double n = values.Length;
        var rowDivisor = isCorrected ? n - 2.0 : n;
        var half = total / rowDivisor / (isCorrected ? n - 1.0 : n) / 2.0;

        for (var i = 0; i < offsets.Length; i++)
        {
            offsets[i] = (offsets[i] / rowDivisor) - half;
        }
    }

    /// <summary>
    /// Adds the distances of the first rows of the table to their sums, several rows at a time, and returns how many
    /// rows that is. It is none for a short sample. Each later row gets its distances to the values of the first rows.
    /// </summary>
    /// <remarks>
    /// Every row adds its distances in the order of the loop over single rows, so the number of rows in a vector does
    /// not change a sum.
    /// </remarks>
    private static int AddRowsOfDistances(ReadOnlySpan<double> values, Span<double> sums)
    {
        if (!Vector.IsHardwareAccelerated || values.Length < MinimumVectorizedPairs)
        {
            return 0;
        }

        var size = 4 * Vector<double>.Count;
        var rows = values.Length - (values.Length % size);
        Span<double> after = stackalloc double[size];

        for (var start = 0; start < rows; start += size)
        {
            var block = values.Slice(start, size);
            var before = sums.Slice(start, size);
            AddDistances(block, values[..start], before);

            for (var i = 0; i < size; i++)
            {
                after[i] = 0.0;

                for (var j = i + 1; j < size; j++)
                {
                    var distance = Math.Abs(block[i] - block[j]);
                    before[j] += distance;
                    after[i] += distance;
                }
            }

            AddDistances(block, values[(start + size)..], after);
            TensorPrimitives.Add(before, after, before);
        }

        for (var i = rows; i < values.Length; i++)
        {
            foreach (var value in values[..rows])
            {
                sums[i] += Math.Abs(values[i] - value);
            }
        }

        return rows;
    }

    /// <summary>Adds the distances from each of four vectors of values to all the others.</summary>
    private static void AddDistances(ReadOnlySpan<double> block, ReadOnlySpan<double> others, Span<double> sums)
    {
        // Four sums that do not wait for each other use the hardware fully, because an addition takes a few cycles.
        var width = Vector<double>.Count;
        var (values0, sums0) = (new Vector<double>(block), new Vector<double>(sums));
        var (values1, sums1) = (new Vector<double>(block[width..]), new Vector<double>(sums[width..]));
        var (values2, sums2) = (new Vector<double>(block[(2 * width)..]), new Vector<double>(sums[(2 * width)..]));
        var (values3, sums3) = (new Vector<double>(block[(3 * width)..]), new Vector<double>(sums[(3 * width)..]));

        foreach (var value in others)
        {
            var other = new Vector<double>(value);
            sums0 += Vector.Abs(values0 - other);
            sums1 += Vector.Abs(values1 - other);
            sums2 += Vector.Abs(values2 - other);
            sums3 += Vector.Abs(values3 - other);
        }

        sums0.CopyTo(sums);
        sums1.CopyTo(sums[width..]);
        sums2.CopyTo(sums[(2 * width)..]);
        sums3.CopyTo(sums[(3 * width)..]);
    }

    /// <summary>
    /// Gets the sum of the products of the centered distances over the geometric mean of the sums of their squares.
    /// </summary>
    private static double CorrelateCenteredDistances(
        ReadOnlySpan<double> x,
        ReadOnlySpan<double> y,
        ReadOnlySpan<double> offsetsX,
        ReadOnlySpan<double> offsetsY,
        bool withDiagonal)
    {
        // The spans are the same length, which lets the JIT leave out the bounds checks.
        y = y[..x.Length];
        offsetsX = offsetsX[..x.Length];
        offsetsY = offsetsY[..x.Length];
        var products = 0.0;
        var squaresX = 0.0;
        var squaresY = 0.0;
        var i = 0;

        if (Vector.IsHardwareAccelerated && x.Length >= MinimumVectorizedPairs)
        {
            // Each lane is a row, and adds its pairs in the order of the loop below.
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var (valueX, valueY) = (new Vector<double>(x[i..]), new Vector<double>(y[i..]));
                var (offsetX, offsetY) = (new Vector<double>(offsetsX[i..]), new Vector<double>(offsetsY[i..]));
                var (rowProducts, rowSquaresX, rowSquaresY) = withDiagonal
                    ? (2.0 * offsetX * offsetY, 2.0 * offsetX * offsetX, 2.0 * offsetY * offsetY)
                    : (Vector<double>.Zero, Vector<double>.Zero, Vector<double>.Zero);

                for (var j = i + 1; j < x.Length; j++)
                {
                    var distanceX = Vector.Abs(valueX - new Vector<double>(x[j]))
                        - (offsetX + new Vector<double>(offsetsX[j]));
                    var distanceY = Vector.Abs(valueY - new Vector<double>(y[j]))
                        - (offsetY + new Vector<double>(offsetsY[j]));

                    if (j < i + Vector<double>.Count)
                    {
                        // Only the rows before j pair with it.
                        var isBefore = Vector.LessThan(Vector<double>.Indices, new Vector<double>(j - i));
                        distanceX = Vector.ConditionalSelect(isBefore, distanceX, Vector<double>.Zero);
                        distanceY = Vector.ConditionalSelect(isBefore, distanceY, Vector<double>.Zero);
                    }

                    rowProducts += distanceX * distanceY;
                    rowSquaresX += distanceX * distanceX;
                    rowSquaresY += distanceY * distanceY;
                }

                for (var lane = 0; lane < Vector<double>.Count; lane++)
                {
                    products += rowProducts[lane];
                    squaresX += rowSquaresX[lane];
                    squaresY += rowSquaresY[lane];
                }
            }
        }

        for (; i < x.Length; i++)
        {
            var (valueX, valueY, offsetX, offsetY) = (x[i], y[i], offsetsX[i], offsetsY[i]);

            // Each pair counts twice, once in each half of the table. A value is no distance from itself.
            var (rowProducts, rowSquaresX, rowSquaresY) = withDiagonal
                ? (2.0 * offsetX * offsetY, 2.0 * offsetX * offsetX, 2.0 * offsetY * offsetY)
                : (0.0, 0.0, 0.0);

            for (var j = i + 1; j < x.Length; j++)
            {
                var distanceX = Math.Abs(valueX - x[j]) - (offsetX + offsetsX[j]);
                var distanceY = Math.Abs(valueY - y[j]) - (offsetY + offsetsY[j]);
                rowProducts += distanceX * distanceY;
                rowSquaresX += distanceX * distanceX;
                rowSquaresY += distanceY * distanceY;
            }

            products += rowProducts;
            squaresX += rowSquaresX;
            squaresY += rowSquaresY;
        }

        // Rounding can carry a perfect result just past one. Clamp keeps NaN.
        return Math.Clamp(products / Math.Sqrt(squaresX * squaresY), -1.0, 1.0);
    }
}
