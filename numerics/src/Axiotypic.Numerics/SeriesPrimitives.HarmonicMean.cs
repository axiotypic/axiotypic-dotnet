// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the harmonic mean of a non-empty series: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    public static T HarmonicMean<T>(this IReadOnlySeries<T> series)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.HarmonicMean(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty series.
    /// </summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>.
    /// </remarks>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult HarmonicMean<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.HarmonicMean<T, TResult>(series.AsReadOnlySpan());
    }
}
