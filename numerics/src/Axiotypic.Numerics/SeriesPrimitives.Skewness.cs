// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Gets the sample skewness of a series of at least three numbers.</summary>
    /// <inheritdoc cref="SpanPrimitives.Skewness{T, TResult}(ReadOnlySpan{T})"/>
    public static T Skewness<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Skewness<T, T>(series);
    }

    /// <summary>
    /// Gets the sample skewness of a series of at least three numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.Skewness{T, TResult}(ReadOnlySpan{T})"/>
    public static TResult Skewness<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Skewness<T, TResult>(series.AsReadOnlySpan());
    }

    /// <summary>Gets the population skewness of a non-empty series of numbers.</summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationSkewness{T, TResult}(ReadOnlySpan{T})"/>
    public static T PopulationSkewness<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationSkewness<T, T>(series);
    }

    /// <summary>
    /// Gets the population skewness of a non-empty series of numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationSkewness{T, TResult}(ReadOnlySpan{T})"/>
    public static TResult PopulationSkewness<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationSkewness<T, TResult>(series.AsReadOnlySpan());
    }
}
