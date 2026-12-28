// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="Stats.GeometricMean{T}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.GeometricMean{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T GeometricMean<T>(this IReadOnlySeries<T> series)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.GeometricMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="Stats.GeometricMean{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="Stats.GeometricMean{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult GeometricMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.GeometricMean<T, TResult>(series.AsReadOnlySpan());
    }
}
