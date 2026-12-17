// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>Summarises a non-empty sequence of numbers.</summary>
    /// <inheritdoc cref="Describe{T, TResult}(ReadOnlySpan{T}, QuantileMethod)"/>
    public static DescriptiveStatistics<T> Describe<T>(
        ReadOnlySpan<T> span,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Describe<T, T>(span, method);
    }

    /// <summary>
    /// Summarises a non-empty sequence of numbers, computed in <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// The method applies to the quartiles and the median. See <see cref="DescriptiveStatistics{T}"/> for small
    /// samples and missing values. When the result type is <see cref="Half"/> or <see cref="float"/>, every
    /// statistic that adds up the sample is computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named method.</exception>
    public static DescriptiveStatistics<TResult> Describe<T, TResult>(
        ReadOnlySpan<T> span,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateQuantileMethod(method);

        TResult mean, standardDeviation;

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            mean = TResult.CreateChecked(Mean<T, double>(span));
            standardDeviation = span.Length < 2
                ? TResult.NaN
                : TResult.CreateChecked(StandardDeviation<T, double>(span));
        }
        else
        {
            mean = Mean<T, TResult>(span);
            standardDeviation = span.Length < 2 ? TResult.NaN : StandardDeviation<T, TResult>(span);
        }

        var rented = RentSorted<T, TResult>(span);

        try
        {
            ReadOnlySpan<TResult> sorted = rented.AsSpan(0, span.Length);

            return new DescriptiveStatistics<TResult>
            {
                Count = span.Length,
                Mean = mean,
                StandardDeviation = standardDeviation,
                Minimum = sorted[0],
                LowerQuartile = QuantileOfSorted(sorted, 0.25, 1.0, method),
                Median = QuantileOfSorted(sorted, 0.5, 1.0, method),
                UpperQuartile = QuantileOfSorted(sorted, 0.75, 1.0, method),

                // A missing value sorts first, so the last value can be present when another is missing.
                Maximum = TResult.IsNaN(sorted[0]) ? TResult.NaN : sorted[^1],
                Skewness = span.Length < 3 ? TResult.NaN : Skewness<T, TResult>(span),
                Kurtosis = span.Length < 4 ? TResult.NaN : Kurtosis<T, TResult>(span),
            };
        }
        finally
        {
            ReturnRented(rented);
        }
    }
}
