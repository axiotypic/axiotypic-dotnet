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
    /// samples and missing values. A <see cref="Half"/>, <see cref="BFloat16"/> or <see cref="float"/> result is
    /// computed in <see cref="double"/> and converted.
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

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            var wide = Describe<T, double>(span, method);

            return new DescriptiveStatistics<TResult>
            {
                Count = wide.Count,
                Mean = TResult.CreateChecked(wide.Mean),
                StandardDeviation = TResult.CreateChecked(wide.StandardDeviation),
                Minimum = TResult.CreateChecked(wide.Minimum),
                LowerQuartile = TResult.CreateChecked(wide.LowerQuartile),
                Median = TResult.CreateChecked(wide.Median),
                UpperQuartile = TResult.CreateChecked(wide.UpperQuartile),
                Maximum = TResult.CreateChecked(wide.Maximum),
                Skewness = TResult.CreateChecked(wide.Skewness),
                Kurtosis = TResult.CreateChecked(wide.Kurtosis),
            };
        }

        var rented = RentConverted<T, TResult>(span);

        if (rented is null)
        {
            return new DescriptiveStatistics<TResult>
            {
                Count = span.Length,
                Mean = TResult.NaN,
                StandardDeviation = TResult.NaN,
                Minimum = TResult.NaN,
                LowerQuartile = TResult.NaN,
                Median = TResult.NaN,
                UpperQuartile = TResult.NaN,
                Maximum = TResult.NaN,
                Skewness = TResult.NaN,
                Kurtosis = TResult.NaN,
            };
        }

        try
        {
            var sorted = rented.AsSpan(0, span.Length);
            sorted.Sort();

            return new DescriptiveStatistics<TResult>
            {
                Count = span.Length,
                Mean = Mean<T, TResult>(span),
                StandardDeviation = span.Length < 2 ? TResult.NaN : StandardDeviation<T, TResult>(span),
                Minimum = sorted[0],
                LowerQuartile = QuantileOfSorted<TResult>(sorted, 0.25, method),
                Median = QuantileOfSorted<TResult>(sorted, 0.5, method),
                UpperQuartile = QuantileOfSorted<TResult>(sorted, 0.75, method),
                Maximum = sorted[^1],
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
