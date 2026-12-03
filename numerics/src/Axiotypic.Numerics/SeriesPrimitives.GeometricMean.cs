// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the geometric mean of a non-empty series, computed as <c>exp(mean(log(x)))</c>
    /// for numerical stability.
    /// </summary>
    public static T GeometricMean<T>(this IReadOnlySeries<T> series)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.GeometricMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the geometric mean of a non-empty series, accumulating into
    /// <typeparamref name="TResult"/>, computed as <c>exp(mean(log(x)))</c> for
    /// numerical stability.
    /// </summary>
    public static TResult GeometricMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.GeometricMean<T, TResult>(series.AsReadOnlySpan());
    }
}
