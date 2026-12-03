// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// series of at least one number.
    /// </summary>
    public static T PopulationStandardDeviation<T>(this IReadOnlySeries<T> series)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationStandardDeviation(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// series of at least one number, accumulating into <typeparamref name="TResult"/>.
    /// </summary>
    public static TResult PopulationStandardDeviation<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationStandardDeviation<T, TResult>(series.AsReadOnlySpan());
    }
}
