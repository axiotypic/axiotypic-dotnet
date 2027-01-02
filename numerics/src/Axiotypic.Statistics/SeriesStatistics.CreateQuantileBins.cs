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
    /// <para>Equal values stay together. If many are equal, quantiles repeat or leave a group with no values. A method such as
    /// <see cref="QuantileMethod.InvertedCdf"/> picks one of the values, so the closed side can leave a group empty too. Then
    /// there are fewer groups than requested. This throws unless <paramref name="allowFewer"/> is <see langword="true"/>. The method then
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
    /// <see langword="false"/>, they cannot be split at all, or a quantile is infinite. The series can also hold characters, or
    /// two values so close together that no <see cref="double"/> separates them.</exception>
    public static NumericBins CreateQuantileBins<T>(
        this IReadOnlySeries<T> series,
        int groups,
        ClosedSide closed = ClosedSide.Right,
        QuantileMethod method = QuantileMethod.Linear,
        bool allowFewer = false)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        // Char implements INumberBase<char>, but a character series holds text.
        if (!Series.IsNumericType<T>())
        {
            throw new ArgumentException("The series must have a numeric element type.", nameof(series));
        }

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

    /// <inheritdoc cref="CreateQuantileBins{T}(IReadOnlySeries{T}, int, ClosedSide, QuantileMethod, bool)"/>
    public static NumericBins CreateQuantileBins(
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

    // Sorts the values, which belong to the caller of this method and to nobody else.
    private static NumericBins GetQuantileBins<T>(T[] series, int groups, ClosedSide closed, QuantileMethod method, bool allowFewer)
        where T : struct, INumberBase<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 2);
        if (!Enum.IsDefined(closed))
        {
            throw new ArgumentOutOfRangeException(nameof(closed));
        }

        EmptySequenceException.ThrowIfEmpty<T>(series);
        Stats.ValidateQuantileMethod(method);
        if (groups > series.Length && !allowFewer)
        {
            throw TooFew($"There are {series.Length} present values, too few for {groups} groups.");
        }

        Array.Sort(series);
        var quantiles = new double[groups - 1];
        Stats.Quantiles<T, double>(series, quantiles.AsSpan(), method);
        if (Array.Exists(quantiles, static quantile => !double.IsFinite(quantile)))
        {
            throw new ArgumentException(
                "A quantile is infinite, so it cannot separate two groups. Remove the infinite values.", nameof(series));
        }

        // Count the values below each quantile before it is rounded to a double. The next count says whether the group above has
        // any values.
        var edges = new List<double>();
        var below = CountBelow(series, 1, groups, closed, method);
        for (var i = 1; i < groups; i++)
        {
            var next = i + 1 < groups ? CountBelow(series, i + 1, groups, closed, method) : series.Length;
            if (below > 0 && next > below)
            {
                edges.Add(Separate(quantiles[i - 1], series[below - 1], series[below], closed) ?? throw new ArgumentException(
                    $"A group ends between {MessageText.Describe(series[below - 1])} and {MessageText.Describe(series[below])}. An edge is a "
                    + "double, and none separates these two values. If the values are large, subtract the smallest from the column first.",
                    nameof(series)));
            }

            below = next;
        }

        const string Causes = "Equal values stay together, and the method and the closed side can leave a group empty.";
        if (edges.Count == 0)
        {
            throw new ArgumentException($"The cuts leave every value in one group. {Causes}", nameof(series));
        }

        return edges.Count + 1 == groups || allowFewer
            ? NumericBins.FromEdges(edges, closed, openEnds: true)
            : throw TooFew($"The cuts leave {edges.Count + 1} groups with values, not {groups}. {Causes}");

        static ArgumentException TooFew(string problem) =>
            new($"{problem} Ask for fewer groups, or set allowFewer to accept fewer.", nameof(groups));
    }

    // Counts the sorted values that belong below a quantile, from its position and not from its rounded value.
    private static int CountBelow<T>(T[] sorted, int numerator, int denominator, ClosedSide closed, QuantileMethod method)
        where T : struct, INumberBase<T>
    {
        var index = Math.Clamp(Stats.QuantileIndex(sorted.Length, numerator, denominator, method), 0, sorted.Length - 1);
        var lower = (int)index;
        if (index > lower && sorted[lower] != sorted[lower + 1])
        {
            return lower + 1;
        }

        // The quantile is one of the values. Find where the values equal to it start, or end if they belong below it.
        var low = 0;
        var high = sorted.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            var order = Comparer<T>.Default.Compare(sorted[middle], sorted[lower]);
            if (order < 0 || (order == 0 && closed == ClosedSide.Right))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // Rounding can put a quantile on the wrong side of a value. Then take the nearest edge that separates the two values, or
    // null if there is none.
    private static double? Separate<T>(double quantile, T below, T above, ClosedSide closed)
        where T : struct, INumberBase<T>
    {
        var isAbove = NumericBins.IsBelow(below, quantile, closed);
        if (isAbove && !NumericBins.IsBelow(above, quantile, closed))
        {
            return quantile;
        }

        // The conversion can be one step out, so start one step before the value.
        var edge = NumericsNumberHelper.ConvertInputChecked<T, double>(isAbove ? above : below);
        edge = isAbove ? Math.BitIncrement(edge) : Math.BitDecrement(edge);
        for (var step = 0; step < 4; step++)
        {
            if (NumericBins.IsBelow(below, edge, closed) && !NumericBins.IsBelow(above, edge, closed))
            {
                return edge;
            }

            edge = isAbove ? Math.BitDecrement(edge) : Math.BitIncrement(edge);
        }

        return null;
    }
}
