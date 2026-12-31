// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    // SampleCenter scales the largest offset to between one and two. If the terms of a subtraction
    // differ by 14 bits in size, the smaller one can lose about four decimal digits. Look for this
    // both when the offsets nearly sum to zero and when an individual offset is small beside the mean.
    internal const double SmallOffset = 1.0 / (1 << 14);

    internal static bool HasSmallSum(double meanOffset, int length) =>
        Math.Abs(meanOffset * length) is > 0 and < SmallOffset;

    internal static double SmallOffsetLimit(double mean) => Math.Abs(mean) * SmallOffset;

    // If adding the mean back recovers the offset, even a very small value needs no extra work.
    internal static bool LostSmallOffset(double offset, double mean, double deviation) =>
        Math.Abs(offset) < SmallOffsetLimit(mean) && deviation + mean != offset;

    /// <summary>
    /// Gets the Pearson correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T PearsonCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PearsonCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Pearson correlation of two sequences of the same length, with at least two pairs, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Pair the observations by position. Values near +1 indicate a rising line and values near -1 a falling line. A
    /// value near zero can hide a strong curved relationship.
    /// The result is from -1 to 1 and measures how close the pairs lie to a straight line. It is NaN if a value is
    /// missing or infinite, or if every value of either sequence is the same. A <see cref="Half"/>,
    /// <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] x = [-2, -1, 0, 1, 2];
    /// double[] y = [4, 1, 0, 1, 4];
    /// double r = Stats.PearsonCorrelation(x, y); // 0, even though y = x²
    /// </code>
    /// </example>
    public static TResult PearsonCorrelation<TX, TY, TResult>(this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(PearsonCorrelation<TX, TY, double>(x, y));
        }

        var centerX = new SampleCenter<TX, TResult>(x);
        var centerY = new SampleCenter<TY, TResult>(y);

        if (centerX.IsConstant || centerY.IsConstant)
        {
            return TResult.NaN;
        }

        var squaresX = TResult.Zero;
        var squaresY = TResult.Zero;
        var products = TResult.Zero;

        for (var i = 0; i < x.Length; i++)
        {
            var deviationX = centerX.GetDeviation(x[i]);
            var deviationY = centerY.GetDeviation(y[i]);
            squaresX += deviationX * deviationX;
            squaresY += deviationY * deviationY;
            products += deviationX * deviationY;
        }

        // Rounding can carry a perfect correlation just past one. Clamp keeps NaN.
        return TResult.Clamp(products / TResult.Sqrt(squaresX * squaresY), TResult.NegativeOne, TResult.One);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T SpearmanCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SpearmanCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two sequences of the same length, with at least two pairs, computed
    /// in <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Use ranks when the order matters more than the size of the gaps. For example, the ranks of [5, 8, 8, 20] are
    /// [1, 2.5, 2.5, 4]. A consistently decreasing relationship gives a negative result.
    /// This is the Pearson correlation of the ranks, where equal values share the mean of their ranks. The result
    /// is from -1 to 1 and measures how consistently one sequence rises with the other. It depends only on order,
    /// so an infinity counts as the largest or smallest value. It is NaN if a value is missing, or if every value
    /// of either sequence is the same. Ranks are kept in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult SpearmanCorrelation<TX, TY, TResult>(this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        using var ranksX = new PooledBuffer<double>(x.Length);
        using var ranksY = new PooledBuffer<double>(y.Length);

        return TryGetMeanRanks(x, ranksX.Values) && TryGetMeanRanks(y, ranksY.Values)
            ? TResult.CreateChecked(PearsonCorrelation<double>(ranksX.Values, ranksY.Values))
            : TResult.NaN;
    }

    /// <summary>
    /// Writes the rank of each value, counting from one, with the mean rank for equal values. Returns
    /// <see langword="false"/> if a value is missing, because it has no rank.
    /// </summary>
    internal static bool TryGetMeanRanks<T>(ReadOnlySpan<T> span, Span<double> ranks)
        where T : struct, INumber<T>
    {
        if (TryGetMissing(span, out _))
        {
            return false;
        }

        using var valueBuffer = new PooledBuffer<T>(span.Length);
        using var positionBuffer = new PooledBuffer<int>(span.Length);
        var values = valueBuffer.Values;
        var positions = positionBuffer.Values;
        span.CopyTo(values);

        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = i;
        }

        values.Sort(positions);

        for (var start = 0; start < values.Length;)
        {
            var end = start + 1;

            while (end < values.Length && values[end] == values[start])
            {
                end++;
            }

            // The mean of the ranks from start + 1 to end, inclusive.
            var rank = (start + 1.0 + end) / 2.0;

            foreach (var position in positions[start..end])
            {
                ranks[position] = rank;
            }

            start = end;
        }

        return true;
    }

    internal static void ValidatePairs(int lengthX, int lengthY)
    {
        if (lengthX != lengthY)
        {
            NumericsArgumentException.Throw("Sequences must be the same length.");
        }

        if (lengthX < 2)
        {
            NumericsArgumentException.Throw("A correlation needs at least two pairs.");
        }
    }
}
