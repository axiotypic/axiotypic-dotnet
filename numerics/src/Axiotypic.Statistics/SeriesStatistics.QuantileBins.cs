// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SeriesStatistics
{
    // NaValue<decimal> does not implement INumberBase, so no series can match both overloads.
#pragma warning disable RS0026
    /// <summary>Makes bins that split the present values into groups of about equal size.</summary>
    /// <remarks>
    /// <para>The edges are the quantiles at probabilities <c>1/n</c>, <c>2/n</c>, …, <c>(n - 1)/n</c> for <c>n</c> groups, as
    /// <see cref="Quantiles{T, TResult}(IReadOnlySeries{T}, int, QuantileMethod)"/> gives them for the present values. The ends
    /// are open, so the bins also take new values below the smallest and above the largest of these. Use
    /// <see cref="NumericBins.WithNames"/> to replace names such as "over 24.5 to 38".</para>
    /// <para>Equal values stay together. If many are equal, quantiles repeat or leave a group with no values, and there are
    /// fewer groups than requested. This throws unless <paramref name="allowFewer"/> is <see langword="true"/>. The method then
    /// joins each empty group to the one below, or an empty first group to the one above, and
    /// <see cref="NumericBins.Count"/> gives the number of groups that remain.</para>
    /// </remarks>
    /// <param name="series">The numbers. Missing values belong to no group and do not affect the edges.</param>
    /// <param name="groups">The number of groups, which is at least two.</param>
    /// <param name="closed">The side of each interval whose edge belongs to it. By default a value equal to a quantile belongs
    /// to the group below it.</param>
    /// <param name="method">How to estimate the quantiles.</param>
    /// <param name="allowFewer">Whether to accept fewer groups than requested.</param>
    /// <exception cref="ArgumentNullException">The series is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="groups"/> is less than two, or the side or method is not a
    /// named one.</exception>
    /// <exception cref="EmptySequenceException">The series has no present values.</exception>
    /// <exception cref="ArgumentException">The values give fewer groups than requested and <paramref name="allowFewer"/> is
    /// <see langword="false"/>, they cannot be split at all, or a quantile is infinite.</exception>
    public static NumericBins QuantileBins<T>(
        this IReadOnlySeries<T> series,
        int groups,
        ClosedSide closed = ClosedSide.Right,
        QuantileMethod method = QuantileMethod.Linear,
        bool allowFewer = false)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var values = series.AsReadOnlySpan();
        var present = new List<T>(values.Length);
        foreach (var value in values)
        {
            if (!CategorySet.IsMissing(value))
            {
                present.Add(value);
            }
        }

        return GetQuantileBins<T>([.. present], groups, closed, method, allowFewer);
    }

    /// <inheritdoc cref="QuantileBins{T}(IReadOnlySeries{T}, int, ClosedSide, QuantileMethod, bool)"/>
    public static NumericBins QuantileBins(
        this IReadOnlySeries<NaValue<decimal>> series,
        int groups,
        ClosedSide closed = ClosedSide.Right,
        QuantileMethod method = QuantileMethod.Linear,
        bool allowFewer = false)
    {
        ArgumentNullException.ThrowIfNull(series);
        var values = series.AsReadOnlySpan();
        var present = new List<decimal>(values.Length);
        foreach (var value in values)
        {
            if (value.HasValue)
            {
                present.Add(value.Value);
            }
        }

        return GetQuantileBins<decimal>([.. present], groups, closed, method, allowFewer);
    }
#pragma warning restore RS0026

    private static NumericBins GetQuantileBins<T>(
        ReadOnlySpan<T> series, int groups, ClosedSide closed, QuantileMethod method, bool allowFewer)
        where T : struct, INumberBase<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 2);
        if (!Enum.IsDefined(closed))
        {
            throw new ArgumentOutOfRangeException(nameof(closed));
        }

        EmptySequenceException.ThrowIfEmpty(series);
        Stats.ValidateQuantileMethod(method);
        if (groups > series.Length && !allowFewer)
        {
            throw TooFew($"There are {series.Length} present values, too few for {groups} groups.");
        }

        var quantiles = new double[groups - 1];
        Stats.Quantiles(series, quantiles.AsSpan(), method);
        var edges = new List<double>();
        foreach (var quantile in quantiles)
        {
            if (!double.IsFinite(quantile))
            {
                throw new ArgumentException(
                    "A quantile is infinite, so it cannot separate two groups. Remove the infinite values.", nameof(series));
            }

            if (edges.Count == 0 || quantile > edges[^1])
            {
                edges.Add(quantile);
            }
        }

        // Distinct quantiles can still have no value between them, and the lowest can equal the smallest value.
        var counts = NumericBins.FromEdges(edges, closed, openEnds: true).CountValues(series);
        var kept = new List<double>();
        var below = 0;
        for (var i = 0; i < edges.Count; i++)
        {
            below += counts[i];
            if (below > 0 && counts[i + 1] > 0)
            {
                kept.Add(edges[i]);
            }
        }

        if (kept.Count == 0)
        {
            throw new ArgumentException("The quantiles do not separate the values, because too many are equal.", nameof(series));
        }

        return kept.Count + 1 == groups || allowFewer
            ? NumericBins.FromEdges(kept, closed, openEnds: true)
            : throw TooFew($"The values give {kept.Count + 1} groups and not {groups}, because equal values stay together.");

        static ArgumentException TooFew(string problem) =>
            new($"{problem} Ask for fewer groups, or set allowFewer to accept fewer.", nameof(groups));
    }
}
