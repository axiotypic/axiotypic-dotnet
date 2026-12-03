// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// series of at least two numbers.
    /// </summary>
    public static T StandardDeviation<T>(this IReadOnlySeries<T> series)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.StandardDeviation(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// series of at least two numbers, accumulating into <typeparamref name="TResult"/>.
    /// </summary>
    public static TResult StandardDeviation<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.StandardDeviation<T, TResult>(series.AsReadOnlySpan());
    }
}
