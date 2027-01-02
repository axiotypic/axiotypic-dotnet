// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Gets Lin's concordance correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="ConcordanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T ConcordanceCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return ConcordanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets Lin's concordance correlation of two sequences of the same length, with at least two pairs, computed in
    /// <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The result is from -1 to 1 and measures how close the pairs lie to the line y = x. Apart from rounding, it is 1
    /// only if both values of every pair are the same. The Pearson correlation is also 1 if one sequence is higher than
    /// the other by the same amount in every pair, or is twice the other. The magnitude of Lin's coefficient cannot
    /// exceed that of Pearson's when both are defined.
    /// </para>
    /// <para>
    /// The variances and the covariance have the number of pairs n as their divisor, as in
    /// <see href="https://doi.org/10.2307/2532051">Lin (1989)</see>. Dividing by n - 1 can increase the magnitude
    /// when the two means differ.
    /// </para>
    /// <para>
    /// The result is NaN if a value is missing or infinite, or if every value of both sequences is the same number. If
    /// only one sequence is constant, or the two are different constants, it is 0. The result is also NaN if two values
    /// of a sequence are further apart than a <see cref="double"/> can hold and one of them does not fit in one, as a
    /// <see cref="Decimal128"/> may not.
    /// </para>
    /// <para>
    /// The sums are exact and only the result is rounded. But a number that a <see cref="double"/> cannot hold exactly,
    /// such as a <see cref="decimal"/> of 0.1, can round when it is read. Differences can be too small for a
    /// <see cref="double"/>, as those of a <see cref="Decimal128"/> can. They keep their digits if all the differences
    /// within the sequence are small. Beside much larger ones they can lose digits or count as none. The method keeps
    /// values in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] first = [1, 2, 3];
    /// double[] second = [2, 3, 4];
    /// double trend = Stats.PearsonCorrelation(first, second);        // 1
    /// double agreement = Stats.ConcordanceCorrelation(first, second); // 4/7 ≈ 0.57
    /// </code>
    /// The second instrument always reads one unit higher. Both track the same changes, but their readings differ.
    /// </example>
    public static TResult ConcordanceCorrelation<TX, TY, TResult>(this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);
        return TResult.CreateChecked(GetConcordanceCorrelation(x, y));
    }

    private static double GetConcordanceCorrelation<TX, TY>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var originX = ExactOffsets.GetOrigin(x);
        var originY = ExactOffsets.GetOrigin(y);
        using var bufferX = new PooledBuffer<double>(x.Length);
        using var bufferY = new PooledBuffer<double>(y.Length);
        var valuesX = bufferX.Values;
        var valuesY = bufferY.Values;

        if (!ExactOffsets.TryRead(x, originX, valuesX, out var powerX)
            || !ExactOffsets.TryRead(y, originY, valuesY, out var powerY)
            || !TryGetGap(originX, originY, out var gap, out var perOne))
        {
            return double.NaN;
        }

        var sumX = ExactDotProduct.Sum(valuesX, CancellationToken.None);
        var sumY = ExactDotProduct.Sum(valuesY, CancellationToken.None);

        // For n pairs, these are n² times the covariance and the variances, and n times the distance between the means.
        var covariance = GetSpread(valuesX, valuesY, sumX, sumY);
        var spread = GetSpread(valuesX, valuesX, sumX, sumX);
        var spreadY = GetSpread(valuesY, valuesY, sumY, sumY);

        // Tiny distances were multiplied by a power of ten. Give both sequences and the gap the larger of the two
        // powers. The result does not depend on it.
        var power = Math.Max(powerX, powerY);
        gap *= ExactUnits.PowerOfTen(power);

        if (powerX != powerY)
        {
            var scaleX = ExactProductSum.FromFixedPoint(ExactUnits.PowerOfTen(power - powerX), 0);
            var scaleY = ExactProductSum.FromFixedPoint(ExactUnits.PowerOfTen(power - powerY), 0);
            sumX.Multiply(scaleX);
            sumY.Multiply(scaleY);
            covariance.Multiply(scaleX);
            covariance.Multiply(scaleY);
            spread.Multiply(scaleX);
            spread.Multiply(scaleX);
            spreadY.Multiply(scaleY);
            spreadY.Multiply(scaleY);
        }

        spread.Add(spreadY);

        // The gap between the origins is a whole number of units, so measure everything in those.
        var units = ExactProductSum.FromFixedPoint(perOne, 0);
        var shift = sumY;
        shift.Multiply(-1.0);
        shift.Add(sumX);
        shift.Multiply(units);
        shift.Add(ExactProductSum.FromFixedPoint(gap * x.Length, 0));
        shift.Multiply(shift);
        units.Multiply(units);
        spread.Multiply(units);
        spread.Add(shift);

        if (spread.Sign == 0)
        {
            return double.NaN;
        }

        covariance.Multiply(units);
        covariance.Multiply(2.0);
        return covariance.GetSum(in spread);
    }

    /// <summary>Gets n times the sum of the products, less the product of the sums.</summary>
    internal static ExactProductSum GetSpread(
        ReadOnlySpan<double> x, ReadOnlySpan<double> y, ExactProductSum sumX, in ExactProductSum sumY)
    {
        var spread = ExactDotProduct.Compute(x, y);
        spread.Multiply(x.Length);
        sumX.Multiply(in sumY);
        sumX.Multiply(-1.0);
        spread.Add(sumX);
        return spread;
    }

    /// <summary>
    /// Subtracts two finite values. The result is a number of units, and how many of them make one. It is exact unless
    /// a value is of the caller's own type or of another that only a <see cref="double"/> can read.
    /// </summary>
    /// <returns><see langword="false"/> if such a value is too large for a <see cref="double"/>.</returns>
    private static bool TryGetGap<TX, TY>(TX x, TY y, out BigInteger gap, out BigInteger perOne)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        (gap, perOne) = (BigInteger.Zero, BigInteger.One);

        if (!ExactUnits<TX>.IsExact)
        {
            // Such a type can have more digits than a double. Values of opposite sign lose nothing that matters.
            if (typeof(TX) == typeof(TY) && (TX)(object)y is var other && TX.IsNegative(x) == TX.IsNegative(other))
            {
                var distance = NumericsNumberHelper.SubtractSameSign(x, other);
                return double.IsFinite(distance) && TryGetGap(distance, 0.0, out gap, out perOne);
            }

            var nearest = NumericsNumberHelper.ConvertInputChecked<TX, double>(x);
            return double.IsFinite(nearest) && TryGetGap(nearest, y, out gap, out perOne);
        }

        if (!ExactUnits<TY>.IsExact)
        {
            // Round only this value, because the other may have digits that a double cannot hold.
            var nearest = NumericsNumberHelper.ConvertInputChecked<TY, double>(y);
            return double.IsFinite(nearest) && TryGetGap(x, nearest, out gap, out perOne);
        }

        (gap, perOne) = ExactUnits.GetGap(x, y);
        return true;
    }
}
