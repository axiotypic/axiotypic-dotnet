// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty series. Ties are broken
    /// by returning the first value to reach the peak frequency as the input is scanned
    /// left to right.
    /// </summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is that NaN or NA value.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mode<T>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Mode(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty series, projected to
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is NaN or NA in
    /// <typeparamref name="TResult"/>. Otherwise the mode is chosen before it is converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">The mode is outside the range of <typeparamref name="TResult"/>, or a
    /// value is missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Mode<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Mode<T, TResult>(series.AsReadOnlySpan());
    }
}
