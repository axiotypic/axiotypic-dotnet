// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>Summarizes a non-empty series of numbers.</summary>
    /// <inheritdoc cref="Stats.Describe{T, TResult}(ReadOnlySpan{T}, QuantileMethod)"/>
    public static DescriptiveStatistics<T> Describe<T>(
        this IReadOnlySeries<T> series,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Describe<T, T>(series, method);
    }

    /// <summary>
    /// Summarizes a non-empty series of numbers, computed in <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.Describe{T, TResult}(ReadOnlySpan{T}, QuantileMethod)"/>
    public static DescriptiveStatistics<TResult> Describe<T, TResult>(
        this IReadOnlySeries<T> series,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Describe<T, TResult>(series.AsReadOnlySpan(), method);
    }
}
