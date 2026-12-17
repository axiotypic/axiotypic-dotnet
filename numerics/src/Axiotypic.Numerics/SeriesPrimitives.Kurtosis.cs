// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Gets the sample excess kurtosis of a series of at least four numbers.</summary>
    /// <inheritdoc cref="SpanPrimitives.Kurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static T Kurtosis<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Kurtosis<T, T>(series);
    }

    /// <summary>
    /// Gets the sample excess kurtosis of a series of at least four numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.Kurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static TResult Kurtosis<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Kurtosis<T, TResult>(series.AsReadOnlySpan());
    }

    /// <summary>Gets the population excess kurtosis of a non-empty series of numbers.</summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationKurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static T PopulationKurtosis<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationKurtosis<T, T>(series);
    }

    /// <summary>
    /// Gets the population excess kurtosis of a non-empty series of numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationKurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static TResult PopulationKurtosis<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationKurtosis<T, TResult>(series.AsReadOnlySpan());
    }
}
