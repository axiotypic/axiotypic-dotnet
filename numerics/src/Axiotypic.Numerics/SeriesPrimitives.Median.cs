// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the median (middle value) of a non-empty series.
    /// </summary>
    public static T Median<T>(
        this IReadOnlySeries<T> series,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Median(series.AsReadOnlySpan(), median);
    }

    /// <summary>
    /// Gets the median (middle value) of a non-empty series, accumulating into
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// The mean of the middle two is computed in <see cref="double"/> for a <see cref="double"/>, <see cref="float"/>,
    /// <see cref="Half"/>, <see cref="BFloat16"/> or <see cref="Decimal32"/> result, with or without NA.
    /// </remarks>
    /// <exception cref="OverflowException">A middle value is outside the range of <typeparamref name="TResult"/>,
    /// or a value is missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Median<T, TResult>(
        this IReadOnlySeries<T> series,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return SpanPrimitives.Median<T, TResult>(series.AsReadOnlySpan(), median);
    }
}
