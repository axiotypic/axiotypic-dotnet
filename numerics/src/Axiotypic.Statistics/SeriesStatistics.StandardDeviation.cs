// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// series of at least two numbers.
    /// </summary>
    /// <inheritdoc cref="Stats.StandardDeviation{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T StandardDeviation<T>(this IReadOnlySeries<T> series)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.StandardDeviation(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// series of at least two numbers, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.StandardDeviation{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.StandardDeviation{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult StandardDeviation<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.StandardDeviation<T, TResult>(series.AsReadOnlySpan());
    }
}
