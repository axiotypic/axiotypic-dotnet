// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty series. Ties are broken
    /// by returning the first value to reach the peak frequency as the input is scanned
    /// left to right.
    /// </summary>
    public static T Mode<T>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Mode(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty series, projected to
    /// <typeparamref name="TResult"/>.
    /// </summary>
    public static TResult Mode<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Mode<T, TResult>(series.AsReadOnlySpan());
    }
}
