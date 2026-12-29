// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Descriptive statistics of an <see cref="IReadOnlySeries{T}"/>: means, spread, quantiles, shape and correlations. Each
/// member gives the result of the member of <see cref="Stats"/> with the same name.
/// </summary>
/// <remarks>
/// Call a member as an extension method, as in <c>series.Mean()</c>. For element-wise math over series, sums, minimums and
/// maximums, call <see cref="SeriesPrimitives"/>.
/// </remarks>
public static partial class SeriesStatistics
{
    /// <summary>
    /// Gets the Pearson correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T PearsonCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PearsonCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Pearson correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult PearsonCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.PearsonCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T SpearmanCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SpearmanCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult SpearmanCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.SpearmanCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets Kendall's rank correlation, tau-b, of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.KendallCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T KendallCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return KendallCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets Kendall's rank correlation, tau-b, of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.KendallCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult KendallCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.KendallCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the distance correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.DistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T DistanceCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return DistanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the distance correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.DistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult DistanceCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.DistanceCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the bias-corrected square of the distance correlation of two series of the same length, with at least
    /// four pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.BiasCorrectedSquaredDistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T BiasCorrectedSquaredDistanceCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return BiasCorrectedSquaredDistanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the bias-corrected square of the distance correlation of two series of the same length, with at least
    /// four pairs, as a <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.BiasCorrectedSquaredDistanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult BiasCorrectedSquaredDistanceCorrelation<TX, TY, TResult>(
        this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.BiasCorrectedSquaredDistanceCorrelation<TX, TY, TResult>(
            x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets Lin's concordance correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="Stats.ConcordanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T ConcordanceCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return ConcordanceCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets Lin's concordance correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="Stats.ConcordanceCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult ConcordanceCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Stats.ConcordanceCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the correlation ratio, η, of a series of numbers and the series of groups they belong to, with at least
    /// two observations.
    /// </summary>
    /// <inheritdoc cref="CorrelationRatio{TGroup, T, TResult}(IReadOnlySeries{TGroup}, IReadOnlySeries{T})"/>
    public static T CorrelationRatio<TGroup, T>(this IReadOnlySeries<TGroup> groups, IReadOnlySeries<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, IFloatingPointIeee754<T>
    {
        return CorrelationRatio<TGroup, T, T>(groups, values);
    }

    /// <summary>
    /// Gets the correlation ratio, η, of a series of numbers and the series of groups they belong to, with at least
    /// two observations, as a <typeparamref name="TResult"/>.
    /// </summary>
    /// <param name="groups">The group of each observation. If the series has categories, their set decides which
    /// labels are the same, so a set that ignores case makes one group of "A" and "a". An ordered set decides by the
    /// position that its <c>IndexOf</c> gives a label.</param>
    /// <param name="values">The number for each observation.</param>
    /// <exception cref="NumericsArgumentException">The series differ in length or have fewer than two observations, or a
    /// label of a series with categories is neither a category nor missing.</exception>
    /// <inheritdoc cref="Stats.CorrelationRatio{TGroup, T, TResult}(ReadOnlySpan{TGroup}, ReadOnlySpan{T})" path="/remarks"/>
    public static TResult CorrelationRatio<TGroup, T, TResult>(
        this IReadOnlySeries<TGroup> groups, IReadOnlySeries<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(values);

        var labels = groups.AsReadOnlySpan();
        var numbers = values.AsReadOnlySpan();

        if (!groups.IsCategorical)
        {
            return Stats.CorrelationRatio<TGroup, T, TResult>(labels, numbers);
        }

        Stats.ValidatePairs(labels.Length, numbers.Length);
        var categories = SeriesPrimitives.GetCategories(groups);
        using var positions = new PooledBuffer<int>(labels.Length);

        return SeriesPrimitives.TryGetPositions(labels, categories, positions.Values)
            ? TResult.CreateChecked(
                Stats.GetCorrelationRatio(positions.Values, categories.Count, numbers))
            : TResult.NaN;
    }
}
