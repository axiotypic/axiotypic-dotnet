// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the Pearson correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T PearsonCorrelation<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PearsonCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Pearson correlation of two sequences of the same length, with at least two pairs, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// The result is from -1 to 1 and measures how close the pairs lie to a straight line. It is NaN if a value is
    /// missing or infinite, or if every value of either sequence is the same. A <see cref="Half"/> or
    /// <see cref="float"/> result is computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult PearsonCorrelation<TX, TY, TResult>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(PearsonCorrelation<TX, TY, double>(x, y));
        }

        var centreX = new SampleCentre<TX, TResult>(x);
        var centreY = new SampleCentre<TY, TResult>(y);

        if (centreX.IsConstant || centreY.IsConstant)
        {
            return TResult.NaN;
        }

        var squaresX = TResult.Zero;
        var squaresY = TResult.Zero;
        var products = TResult.Zero;

        for (var i = 0; i < x.Length; i++)
        {
            var deviationX = centreX.GetDeviation(x[i]);
            var deviationY = centreY.GetDeviation(y[i]);
            squaresX += deviationX * deviationX;
            squaresY += deviationY * deviationY;
            products += deviationX * deviationY;
        }

        // Rounding can carry a perfect correlation just past one. Clamp keeps NaN.
        return TResult.Clamp(
            products / (TResult.Sqrt(squaresX) * TResult.Sqrt(squaresY)), TResult.NegativeOne, TResult.One);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T SpearmanCorrelation<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SpearmanCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two sequences of the same length, with at least two pairs, computed
    /// in <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// This is the Pearson correlation of the ranks, where equal values share the mean of their ranks. The result
    /// is from -1 to 1 and measures how consistently one sequence rises with the other. It depends only on order,
    /// so an infinity counts as the largest or smallest value. It is NaN if a value is missing, or if every value
    /// of either sequence is the same. Ranks are kept in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult SpearmanCorrelation<TX, TY, TResult>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        var rentedX = ArrayPool<double>.Shared.Rent(x.Length);
        var rentedY = ArrayPool<double>.Shared.Rent(y.Length);

        try
        {
            var ranksX = rentedX.AsSpan(0, x.Length);
            var ranksY = rentedY.AsSpan(0, y.Length);

            return TryGetMeanRanks(x, ranksX) && TryGetMeanRanks(y, ranksY)
                ? TResult.CreateChecked(PearsonCorrelation<double>(ranksX, ranksY))
                : TResult.NaN;
        }
        finally
        {
            ReturnRented(rentedX);
            ReturnRented(rentedY);
        }
    }

    /// <summary>
    /// Writes the rank of each value, counting from one, with the mean rank for equal values. Returns
    /// <see langword="false"/> if a value is missing, because it has no rank.
    /// </summary>
    private static bool TryGetMeanRanks<T>(ReadOnlySpan<T> span, Span<double> ranks)
        where T : struct, INumber<T>
    {
        foreach (var value in span)
        {
            if (T.IsNaN(value))
            {
                return false;
            }
        }

        var rentedValues = ArrayPool<T>.Shared.Rent(span.Length);
        var rentedPositions = ArrayPool<int>.Shared.Rent(span.Length);

        try
        {
            var values = rentedValues.AsSpan(0, span.Length);
            var positions = rentedPositions.AsSpan(0, span.Length);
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
        finally
        {
            ReturnRented(rentedValues);
            ReturnRented(rentedPositions);
        }
    }

    private static void ValidatePairs(int lengthX, int lengthY)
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
