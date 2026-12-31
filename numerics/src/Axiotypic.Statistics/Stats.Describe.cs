// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Returns the count, mean, sample standard deviation, extremes, quartiles, sample skewness and sample excess
    /// kurtosis.
    /// </summary>
    /// <inheritdoc cref="Describe{T, TResult}(ReadOnlySpan{T}, QuantileMethod)"/>
    public static DescriptiveStatistics<T> Describe<T>(
        this ReadOnlySpan<T> span,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Describe<T, T>(span, method);
    }

    /// <summary>
    /// Summarizes a non-empty sequence of numbers, computed in <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// The <paramref name="method"/> argument selects how to compute the quartiles and the median. See
    /// <see cref="DescriptiveStatistics{T}"/> for small samples and missing values. A <see cref="Half"/>,
    /// <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named method.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] times = [2, 3, 7];
    /// var summary = times.Describe();
    /// double mean = summary.Mean;        // 4
    /// double median = summary.Median;    // 3
    /// double excess = summary.Kurtosis;  // NaN, needs at least four values
    /// </code>
    /// </example>
    public static DescriptiveStatistics<TResult> Describe<T, TResult>(
        this ReadOnlySpan<T> span,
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
                Mean = NumericsNumberHelper.IsMeanComputedInDecimal128<T, TResult>()
                    ? Mean<T, TResult>(span)
                    : TResult.CreateChecked(wide.Mean),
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

        using var buffer = new PooledBuffer<TResult>(span.Length);
        var values = buffer.Values;

        if (!TryConvert(span, values, out var pair))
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

        var placed = 0;
        var lowerQuartile = GetNextQuantile(values, ref placed, 0.25, method, pair);
        var median = GetNextQuantile(values, ref placed, 0.5, method, pair);
        var upperQuartile = GetNextQuantile(values, ref placed, 0.75, method, pair);
        var (skewness, kurtosis) = span.Length < 3 ? default : GetStandardizedMoments<T, TResult>(span);

        return new DescriptiveStatistics<TResult>
        {
            Count = span.Length,
            Mean = Mean<T, TResult>(span),
            StandardDeviation = span.Length < 2 ? TResult.NaN : StandardDeviation<T, TResult>(span),
            Minimum = ElementwiseKernels.Min<TResult>(values),
            LowerQuartile = lowerQuartile,
            Median = median,
            UpperQuartile = upperQuartile,
            Maximum = ElementwiseKernels.Max<TResult>(values),
            Skewness = span.Length < 3 ? TResult.NaN : AdjustSkewness(skewness, span.Length),
            Kurtosis = span.Length < 4 ? TResult.NaN : AdjustKurtosis(kurtosis, span.Length),
        };

        static TResult GetNextQuantile(
            Span<TResult> values, ref int placed, double probability, QuantileMethod method,
            (int Upper, T Negative, T Positive) pair)
        {
            var index = QuantileIndex(values.Length, probability, 1.0, method);
            placed = PlaceNeighbors(values, placed, index);
            return InterpolateAt<T, TResult>(values, index, pair);
        }
    }
}
