// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>Returns the sample variance as a <see cref="double"/>, dividing by <c>n - 1</c>.</summary>
    /// <remarks>
    /// For n observations, add the squared differences from the sample mean and divide by <c>n - 1</c>. Estimating the
    /// mean uses one degree of freedom. Once n − 1 deviations are known, the last must make their sum zero. For
    /// independent draws from the same population with finite variance, this formula gives the population variance on
    /// average. Supplying a different center changes what the result measures.
    /// </remarks>
    /// <param name="span">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] scores = [2, 4, 6]; // Mean 4, squared differences 4, 0 and 4
    /// double sample = scores.VarianceAsDouble();               // 8 / 2 = 4
    /// double population = scores.PopulationVarianceAsDouble(); // 8 / 3 ≈ 2.67
    /// </code>
    /// </example>
    public static double VarianceAsDouble<T>(this ReadOnlySpan<T> span, double? mean = null)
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
    /// <remarks>
    /// For n values this divides the sum of squared deviations by <c>n - 1</c>. An integer result can lose fractions
    /// in both the mean and the final division. Use <c>VarianceAsDouble</c> to keep them.
    /// For <see cref="Complex"/> values this adds the squares of the deviations, not of their absolute values. The result
    /// is the pseudo-variance, which is complex and can be negative. For i and -i it is -2. Use <c>ComplexVariance</c>
    /// for the average squared distance from the mean, which is 2, and <c>PseudoVariance</c> for this statistic without
    /// unnecessary overflow.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static T Variance<T>(this ReadOnlySpan<T> span, T? mean = default)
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
    /// For n observations this divides the sum of squared deviations by <c>n - 1</c>. Use a result type that supports
    /// fractions to avoid truncating the computed mean and the final quotient.
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result, with or without NA, is computed in <see cref="double"/>. Small differences
    /// between large values are kept even with a supplied mean.
    /// For <see cref="double"/> values the fast path adds the squared deviations in the same order as the mean.
    /// Another type that can hold fractions, such as <see cref="decimal"/>, is corrected for the rounding of a computed
    /// mean. A <see cref="Complex"/> result adds the squares of the deviations, not of their absolute values.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static TResult Variance<T, TResult>(this ReadOnlySpan<T> span, T? mean = default)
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

        // The deviations add up to zero, except for the rounding of the mean. An integer type drops the whole fraction
        // of its mean instead, and has none to correct with.
        var corrected = !mean.HasValue && !NumericsNumberHelper.IsIntegerType<TResult>();
        var sumSquaredDeviations = TResult.AdditiveIdentity;
        var sumDeviations = TResult.AdditiveIdentity;
        foreach (var item in span)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, TResult>(item);
            checked
            {
                var diff = unsigned && TResult.MaxMagnitude(value, center) == center
                    ? center - value
                    : value - center;
                sumSquaredDeviations += diff * diff;
                if (corrected)
                {
                    sumDeviations += diff;
                }
            }
        }

        if (corrected)
        {
            var correction = sumDeviations * (sumDeviations / TResult.CreateChecked(span.Length));

            // The correction is not finite if a value is missing or the total for the mean overflowed.
            if (TResult.IsFinite(correction))
            {
                sumSquaredDeviations -= correction;

                // Rounding can leave less than zero. A sum of complex squares can be negative without it.
                if (default(TResult) is IComparable<TResult> && TResult.IsNegative(sumSquaredDeviations))
                {
                    return TResult.Zero;
                }
            }
        }

        return sumSquaredDeviations / TResult.CreateChecked(divisor);
    }

    /// <summary>Returns the population variance as a <see cref="double"/>, dividing by <c>n</c>.</summary>
    /// <remarks>
    /// Use this to describe the entire set of n values. It averages the squared differences from the mean. A single
    /// finite value has zero spread about its own mean.
    /// </remarks>
    /// <param name="span">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double PopulationVarianceAsDouble<T>(this ReadOnlySpan<T> span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        return SampleVariance.CreateWithDoubleMean(span, span.Length, mean).GetVariance();
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the center of the squared deviations.</param>
    /// <remarks>
    /// Use this to describe the entire set of n values. A single finite value has zero spread about its own mean. An
    /// integer result can lose fractions in both the mean and the final division. Use
    /// <c>PopulationVarianceAsDouble</c> to keep them.
    /// For <see cref="Complex"/> values this adds the squares of the deviations, not of their absolute values. The result
    /// is the pseudo-variance, which is complex and can be negative. For i and -i it is -1. Use
    /// <c>PopulationComplexVariance</c> for the average squared distance from the mean, which is 1, and
    /// <c>PopulationPseudoVariance</c> for this statistic without unnecessary overflow.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationVariance<T>(this ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(span, mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number,
    /// with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <param name="span">The values, treated as the whole population.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean.</param>
    /// <remarks>
    /// Use this to describe the entire set of n values. It averages the squared differences from the mean. A single
    /// finite value has zero spread about its own mean.
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result, with or without NA, is computed in <see cref="double"/>. Small differences
    /// between large values are kept even with a supplied mean.
    /// For <see cref="double"/> values the fast path adds the squared deviations in the same order as the mean.
    /// Another type that can hold fractions, such as <see cref="decimal"/>, is corrected for the rounding of a computed
    /// mean. A <see cref="Complex"/> result adds the squares of the deviations, not of their absolute values.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationVariance<T, TResult>(this ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        return GetVariance<T, TResult>(span, mean, span.Length);
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers.
    /// </summary>
    /// <remarks>
    /// Taking the square root puts the spread back in the units of the data. For times in seconds, variance is in
    /// seconds squared and standard deviation is in seconds.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static T StandardDeviation<T>(this ReadOnlySpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(span);
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result is computed in <see cref="double"/>. Scaling can keep the standard deviation in
    /// range even when the variance would overflow or round to zero.
    /// For <see cref="double"/> values the fast path adds the squared deviations in the same order as the mean.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static TResult StandardDeviation<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        if (span.Length < 2)
        {
            NumericsArgumentException.Throw("A sample standard deviation needs at least two values.");
        }

        return NumericsNumberHelper.IsStatisticComputedInDouble<TResult>()
            ? TResult.CreateChecked(SampleVariance.Create(span, span.Length - 1).GetStandardDeviation())
            : TResult.Sqrt(Variance<T, TResult>(span));
    }

    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// sequence of at least one number.
    /// </summary>
    /// <remarks>
    /// Taking the square root puts the spread back in the units of the data. For times in seconds, variance is in
    /// seconds squared and standard deviation is in seconds.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationStandardDeviation<T>(this ReadOnlySpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return PopulationStandardDeviation<T, T>(span);
    }

    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// sequence of at least one number, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result is computed in <see cref="double"/>. Scaling can keep the standard deviation in
    /// range even when the variance would overflow or round to zero.
    /// For <see cref="double"/> values the fast path adds the squared deviations in the same order as the mean.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationStandardDeviation<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        return NumericsNumberHelper.IsStatisticComputedInDouble<TResult>()
            ? TResult.CreateChecked(SampleVariance.Create(span, span.Length).GetStandardDeviation())
            : TResult.Sqrt(PopulationVariance<T, TResult>(span));
    }
}
