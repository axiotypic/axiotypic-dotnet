// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>Returns the sample variance as a <see cref="double"/>, dividing by <c>n - 1</c>.</summary>
    /// <param name="series">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double VarianceAsDouble<T>(this IReadOnlySeries<T> series, double? mean = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.VarianceAsDouble(series.AsReadOnlySpan(), mean);
    }

    /// <summary>
    /// Gets the sample variance of a series of at least two numbers.
    /// </summary>
    /// <param name="series">The numbers.</param>
    /// <param name="mean">The mean of the numbers, if it is known. It saves one pass over them, and the squared
    /// deviations are from this value.</param>
    /// <inheritdoc cref="Stats.Variance{T}(ReadOnlySpan{T}, T?)" path="/remarks"/>
    /// <inheritdoc cref="Stats.Variance{T}(ReadOnlySpan{T}, T?)" path="/exception"/>
    public static T Variance<T>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Variance(series.AsReadOnlySpan(), mean);
    }

    /// <summary>
    /// Gets the sample variance of a series of at least two numbers, with a result of type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Variance{T}(IReadOnlySeries{T}, T?)" path="/param"/>
    /// <inheritdoc cref="Stats.Variance{T, TResult}(ReadOnlySpan{T}, T?)" path="/remarks"/>
    /// <inheritdoc cref="Stats.Variance{T, TResult}(ReadOnlySpan{T}, T?)" path="/exception"/>
    public static TResult Variance<T, TResult>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.Variance<T, TResult>(series.AsReadOnlySpan(), mean);
    }
}
