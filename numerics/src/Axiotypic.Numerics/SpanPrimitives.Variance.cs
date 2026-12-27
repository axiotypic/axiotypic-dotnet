// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>Returns the sample variance as a <see cref="double"/>, dividing by <c>n - 1</c>.</summary>
    /// <param name="span">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double VarianceAsDouble<T>(ReadOnlySpan<T> span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        ValidateSampleLength(span.Length);
        return SampleVariance.CreateWithDoubleMean(span, span.Length - 1, mean).GetVariance();
    }

    /// <summary>
    /// Gets the sample variance of a sequence of at least two numbers.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the center of the squared deviations.</param>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static T Variance<T>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return Variance<T, T>(span, mean);
    }

    /// <summary>
    /// Gets the sample variance of a sequence of at least two numbers, with a result of type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the center of the squared deviations.</param>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result, with or without NA, is computed in <see cref="double"/>. Small differences
    /// between large values are kept even with a supplied mean.
    /// The squared deviations of <see cref="double"/> values are added in the same order as their mean.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static TResult Variance<T, TResult>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ValidateSampleLength(span.Length);
        return GetVariance<T, TResult>(span, mean, span.Length - 1);
    }

    private static void ValidateSampleLength(int length)
    {
        if (length < 2)
        {
            NumericsArgumentException.Throw("A sample variance needs at least two values.");
        }
    }

    private static TResult GetVariance<T, TResult>(ReadOnlySpan<T> span, T? mean, int divisor)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        if (NumericsNumberHelper.IsStatisticComputedInDouble<TResult>())
        {
            var variance = SampleVariance.Create(span, divisor, mean);
            return TResult.CreateChecked(variance.GetVariance());
        }

        var center = mean.HasValue
            ? NumericsNumberHelper.ConvertInputChecked<T, TResult>(mean.Value)
            : Mean<T, TResult>(span);

        // Unsigned types saturate -1 to zero. Subtract the smaller value from
        // the larger for these types so a negative deviation can still be squared.
        var unsigned = TResult.CreateSaturating(-1) == TResult.Zero;
        var sumSquaredDeviations = TResult.AdditiveIdentity;
        foreach (var item in span)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, TResult>(item);
            checked
            {
                var diff = unsigned && TResult.MaxMagnitude(value, center) == center
                    ? center - value
                    : value - center;
                sumSquaredDeviations += diff * diff;
            }
        }

        return sumSquaredDeviations / TResult.CreateChecked(divisor);
    }
}
