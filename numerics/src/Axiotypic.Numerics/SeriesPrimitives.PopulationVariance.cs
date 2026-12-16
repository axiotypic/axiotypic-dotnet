// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a series of at least one number.
    /// </summary>
    public static T PopulationVariance<T>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationVariance(series.AsReadOnlySpan(), mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a series of at least one number,
    /// accumulating into <typeparamref name="TResult"/>.
    /// </summary>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult PopulationVariance<T, TResult>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.PopulationVariance<T, TResult>(series.AsReadOnlySpan(), mean);
    }
}
