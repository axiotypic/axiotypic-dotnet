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
    /// samples and missing values. A <see cref="Half"/> or <see cref="float"/> result is computed in
    /// <see cref="double"/> and converted.
    /// The mean and the standard deviation are also right for finite values so large or so small that the sum in
    /// <c>Mean</c>, or the squares in <c>StandardDeviation</c>, would overflow or vanish.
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

        var centre = new SampleCentre<T, TResult>(span);
        var rented = RentSorted<T, TResult>(span);

        try
        {
            ReadOnlySpan<TResult> sorted = rented.AsSpan(0, span.Length);
            var mean = Mean<T, TResult>(span);

            if (!TResult.IsFinite(mean) && TResult.IsFinite(sorted[0]) && TResult.IsFinite(sorted[^1]))
            {
                // The sum overflowed, but the mean of finite values is finite.
                mean = centre.GetMean();
            }

            return new DescriptiveStatistics<TResult>
            {
                Count = span.Length,
                Mean = mean,
                StandardDeviation = span.Length < 2 ? TResult.NaN : StandardDeviationFrom(span, centre),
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

    /// <summary>
    /// Gets the sample standard deviation from scaled distances, whose squares cannot overflow or vanish.
    /// </summary>
    private static TResult StandardDeviationFrom<T, TResult>(
        ReadOnlySpan<T> span,
        in SampleCentre<T, TResult> centre)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var squares = TResult.Zero;

        foreach (var item in span)
        {
            var deviation = centre.GetDeviation(item);
            squares += deviation * deviation;
        }

        return centre.Unscale(TResult.Sqrt(squares / TResult.CreateChecked(span.Length - 1)));
    }
}
