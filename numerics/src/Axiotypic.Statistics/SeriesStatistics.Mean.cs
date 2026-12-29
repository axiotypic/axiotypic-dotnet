// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>Returns the sum divided by the number of values, keeping fractions even for integer inputs.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double MeanAsDouble<T>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
    {
        return Mean<T, double>(series);
    }

    /// <summary>
    /// Returns the sum divided by the number of values. An integer result drops the fractional part. Use
    /// <c>MeanAsDouble</c> to keep it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mean<T>(this IReadOnlySeries<T> series)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Mean(series.AsReadOnlySpan());
    }

    /// <summary>Returns the arithmetic mean (sum divided by count) as a <typeparamref name="TResult"/>.</summary>
    /// <inheritdoc cref="Stats.Mean{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.Mean{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult Mean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Mean<T, TResult>(series.AsReadOnlySpan());
    }
}
