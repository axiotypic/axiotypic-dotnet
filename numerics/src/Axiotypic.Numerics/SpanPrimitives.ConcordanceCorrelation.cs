// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets Lin's concordance correlation of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="ConcordanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T ConcordanceCorrelation<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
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
    /// The result is from -1 to 1 and measures how close the pairs lie to the line y = x. It is 1 only if both values
    /// of every pair are the same. The Pearson correlation is also 1 if one sequence is higher than the other by the
    /// same amount in every pair, or is twice the other. This one is never further from zero than that.
    /// </para>
    /// <para>
    /// The variances and the covariance have the number of pairs n as their divisor, as in
    /// <see href="https://doi.org/10.2307/2532051">Lin (1989)</see>. A program that divides by n - 1 gives a result a
    /// little further from zero, unless the two means are the same.
    /// </para>
    /// <para>
    /// The result is NaN if a value is missing or infinite, if two values of a sequence are further apart than a
    /// <see cref="double"/> can hold, or if every value of both sequences is the same number. If only one sequence is
    /// constant, or the two are different constants, it is 0.
    /// </para>
    /// <para>
    /// The sums are exact and only the result is rounded. But a number that a <see cref="double"/> cannot hold exactly,
    /// such as a <see cref="decimal"/> of 0.1, can round when it is read. Differences within a sequence that are too
    /// small for a <see cref="double"/>, as a <see cref="Decimal128"/> can have, count as none. The method keeps values
    /// in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult ConcordanceCorrelation<TX, TY, TResult>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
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
        var centerX = new SampleCenter<TX, double>(x);
        var centerY = new SampleCenter<TY, double>(y);
        using var bufferX = new PooledBuffer<double>(x.Length);
        using var bufferY = new PooledBuffer<double>(y.Length);
        var valuesX = bufferX.Values;
        var valuesY = bufferY.Values;

        for (var i = 0; i < valuesX.Length; i++)
        {
            valuesX[i] = centerX.GetValue(x[i]);
            valuesY[i] = centerY.GetValue(y[i]);
        }

        if (!TensorPrimitives.IsFiniteAll<double>(valuesX) || !TensorPrimitives.IsFiniteAll<double>(valuesY))
        {
            return double.NaN;
        }

        var sumX = ExactDotProduct.Sum(valuesX, CancellationToken.None);
        var sumY = ExactDotProduct.Sum(valuesY, CancellationToken.None);

        // Each sequence has its own origin and scale, so give the sums their units back. For n pairs, these are n²
        // times the covariance and the variances, and n times the distance between the means.
        var covariance = GetSpread(valuesX, valuesY, sumX, sumY, centerX.Exponent + centerY.Exponent);
        var spread = GetSpread(valuesX, valuesX, sumX, sumX, 2 * centerX.Exponent);
        spread.Add(GetSpread(valuesY, valuesY, sumY, sumY, 2 * centerY.Exponent));

        var (gap, gapExponent) = GetDistance(centerX.Origin, centerY.Origin);

        if (!double.IsFinite(gap))
        {
            return double.NaN;
        }

        var shift = new ExactProductSum();
        shift.AddProduct(gap, x.Length, gapExponent);
        sumX.Multiply(1.0, centerX.Exponent);
        sumY.Multiply(-1.0, centerY.Exponent);
        shift.Add(sumX);
        shift.Add(sumY);
        shift.Multiply(shift);
        spread.Add(shift);

        if (spread.Sign == 0)
        {
            return double.NaN;
        }

        covariance.Multiply(2.0);
        return covariance.GetSum(in spread);
    }

    /// <summary>
    /// Gets n times the sum of the products, less the product of the sums, times two to the power of
    /// <paramref name="exponent"/>.
    /// </summary>
    private static ExactProductSum GetSpread(
        ReadOnlySpan<double> x, ReadOnlySpan<double> y, ExactProductSum sumX, in ExactProductSum sumY, int exponent)
    {
        var spread = ExactDotProduct.Compute(x, y);
        spread.Multiply(x.Length);
        sumX.Multiply(in sumY);
        sumX.Multiply(-1.0);
        spread.Add(sumX);
        spread.Multiply(1.0, exponent);
        return spread;
    }

    /// <summary>Subtracts two finite values, and gives a power of two to multiply the result by.</summary>
    private static (double Value, int Exponent) GetDistance<TX, TY>(TX x, TY y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        if (ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact)
        {
            return ExactUnits.GetDistance(x, y, 0.0);
        }

        // A caller's own type may have more digits than a double. Values of opposite sign lose nothing that matters.
        if (typeof(TX) == typeof(TY) && (TX)(object)y is var other && TX.IsNegative(x) == TX.IsNegative(other))
        {
            return (NumericsNumberHelper.SubtractSameSign(x, other), 0);
        }

        return (NumericsNumberHelper.ConvertInputChecked<TX, double>(x)
            - NumericsNumberHelper.ConvertInputChecked<TY, double>(y), 0);
    }
}
