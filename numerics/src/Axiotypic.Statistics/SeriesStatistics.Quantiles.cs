// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the quantile of a non-empty series at <paramref name="probability"/>. With the default method,
    /// a probability of 0.5 gives the median.
    /// </summary>
    /// <inheritdoc cref="Stats.Quantile{T, TResult}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    public static T Quantile<T>(
        this IReadOnlySeries<T> series,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantile<T, T>(series, probability, method);
    }

    /// <summary>
    /// Gets the quantile of a non-empty series at <paramref name="probability"/>, computed in
    /// <typeparamref name="TResult"/>. With the default method, a probability of 0.5 gives the median.
    /// </summary>
    /// <inheritdoc cref="Stats.Quantile{T, TResult}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    public static TResult Quantile<T, TResult>(
        this IReadOnlySeries<T> series,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Quantile<T, TResult>(series.AsReadOnlySpan(), probability, method);
    }

    /// <summary>
    /// Returns a new array of <c>n - 1</c> quantiles at probabilities <c>1/n</c>, <c>2/n</c>, …, <c>(n - 1)/n</c>. The
    /// default of four intervals gives the three quartiles. Use <c>Stats.WriteCutPoints</c> to write into an
    /// existing buffer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="n"/> is less than two, or the method is not a
    /// named method.</exception>
    /// <exception cref="EmptySequenceException">The series is empty.</exception>
    public static T[] Quantiles<T>(
        this IReadOnlySeries<T> series,
        int n = 4,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantiles<T, T>(series, n, method);
    }

    /// <summary>
    /// Returns a new array of <c>n - 1</c> quantiles of type <typeparamref name="TResult"/> at probabilities
    /// <c>1/n</c>, <c>2/n</c>, …, <c>(n - 1)/n</c>. The default of four intervals gives the three quartiles.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="n"/> is less than two, or the method is not a
    /// named method.</exception>
    /// <exception cref="EmptySequenceException">The series is empty.</exception>
    public static TResult[] Quantiles<T, TResult>(
        this IReadOnlySeries<T> series,
        int n = 4,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 2);
        var span = series.AsReadOnlySpan();

        // Reject invalid requests before allocating a potentially large result.
        EmptySequenceException.ThrowIfEmpty(span);
        Stats.ValidateQuantileMethod(method);

        var result = new TResult[n - 1];
        Stats.Quantiles(span, result.AsSpan(), method);
        return result;
    }

    /// <summary>
    /// Returns the quantile of a non-empty series at each of <paramref name="probabilities"/>, in a new array.
    /// If a value is missing, every result is NaN.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A probability is NaN or outside 0 to 1, or the method is
    /// not a named method.</exception>
    /// <exception cref="EmptySequenceException">The series is empty.</exception>
    public static T[] Quantiles<T>(
        this IReadOnlySeries<T> series,
        ReadOnlySpan<double> probabilities,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantiles<T, T>(series, probabilities, method);
    }

    /// <summary>
    /// Returns the quantile of a non-empty series at each of <paramref name="probabilities"/>, in a new array
    /// of <typeparamref name="TResult"/>. If a value is missing, every result is NaN.
    /// </summary>
    /// <inheritdoc cref="Quantiles{T}(IReadOnlySeries{T}, ReadOnlySpan{double}, QuantileMethod)"/>
    public static TResult[] Quantiles<T, TResult>(
        this IReadOnlySeries<T> series,
        ReadOnlySpan<double> probabilities,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        var span = series.AsReadOnlySpan();
        EmptySequenceException.ThrowIfEmpty(span);
        Stats.ValidateQuantileMethod(method);
        var result = new TResult[probabilities.Length];
        Stats.Quantiles(span, probabilities, result.AsSpan(), method);
        return result;
    }
}
