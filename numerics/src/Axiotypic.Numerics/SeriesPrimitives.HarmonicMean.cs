// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the harmonic mean of a non-empty series: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.HarmonicMean{T}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="SpanPrimitives.HarmonicMean{T}(ReadOnlySpan{T})" path="/exception"/>
    public static T HarmonicMean<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.HarmonicMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty series.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.HarmonicMean{T, TResult}(ReadOnlySpan{T})" path="/remarks"/>
    /// <inheritdoc cref="SpanPrimitives.HarmonicMean{T, TResult}(ReadOnlySpan{T})" path="/exception"/>
    public static TResult HarmonicMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.HarmonicMean<T, TResult>(series.AsReadOnlySpan());
    }
}
