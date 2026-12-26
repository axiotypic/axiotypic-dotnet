// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.GeometricMean{T}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="SpanPrimitives.GeometricMean{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T GeometricMean<T>(this IReadOnlySeries<T> series)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.GeometricMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.GeometricMean{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="SpanPrimitives.GeometricMean{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult GeometricMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.GeometricMean<T, TResult>(series.AsReadOnlySpan());
    }
}
