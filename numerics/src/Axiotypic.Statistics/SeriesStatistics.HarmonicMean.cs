// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the harmonic mean of a non-empty series: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    /// <inheritdoc cref="Stats.HarmonicMean{T}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.HarmonicMean{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T HarmonicMean<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.HarmonicMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="Stats.HarmonicMean{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.HarmonicMean{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult HarmonicMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.HarmonicMean<T, TResult>(series.AsReadOnlySpan());
    }
}
