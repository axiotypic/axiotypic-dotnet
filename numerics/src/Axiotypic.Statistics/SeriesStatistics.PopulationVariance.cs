// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    /// <summary>Returns the population variance as a <see cref="double"/>, dividing by <c>n</c>.</summary>
    /// <param name="series">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double PopulationVarianceAsDouble<T>(this IReadOnlySeries<T> series, double? mean = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.PopulationVarianceAsDouble(series.AsReadOnlySpan(), mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a series of at least one number.
    /// </summary>
    /// <param name="series">The numbers.</param>
    /// <param name="mean">The mean of the numbers, if it is known. It saves one pass over them, and the squared
    /// deviations are from this value.</param>
    /// <inheritdoc cref="Stats.PopulationVariance{T}(ReadOnlySpan{T}, T?)" path="/remarks"/>
    /// <inheritdoc cref="Stats.PopulationVariance{T}(ReadOnlySpan{T}, T?)" path="/exception"/>
    public static T PopulationVariance<T>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.PopulationVariance(series.AsReadOnlySpan(), mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a series of at least one number,
    /// with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="PopulationVariance{T}(IReadOnlySeries{T}, T?)" path="/param"/>
    /// <inheritdoc cref="Stats.PopulationVariance{T, TResult}(ReadOnlySpan{T}, T?)" path="/remarks"/>
    /// <inheritdoc cref="Stats.PopulationVariance{T, TResult}(ReadOnlySpan{T}, T?)" path="/exception"/>
    public static TResult PopulationVariance<T, TResult>(this IReadOnlySeries<T> series, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Stats.PopulationVariance<T, TResult>(series.AsReadOnlySpan(), mean);
    }
}
