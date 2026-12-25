// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// series of at least one number.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationStandardDeviation{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T PopulationStandardDeviation<T>(this IReadOnlySeries<T> series)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationStandardDeviation(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// series of at least one number, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PopulationStandardDeviation{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="SpanPrimitives.PopulationStandardDeviation{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult PopulationStandardDeviation<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationStandardDeviation<T, TResult>(series.AsReadOnlySpan());
    }
}
