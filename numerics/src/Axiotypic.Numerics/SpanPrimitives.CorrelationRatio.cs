// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the correlation ratio, η, which measures how much a number depends on the group it belongs to, of at least
    /// two observations.
    /// </summary>
    /// <inheritdoc cref="CorrelationRatio{TGroup, T, TResult}(ReadOnlySpan{TGroup}, ReadOnlySpan{T})"/>
    public static T CorrelationRatio<TGroup, T>(ReadOnlySpan<TGroup> groups, ReadOnlySpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, IFloatingPointIeee754<T>
    {
        return CorrelationRatio<TGroup, T, T>(groups, values);
    }

    /// <summary>
    /// Gets the correlation ratio, η, which measures how much a number depends on the group it belongs to, of at least
    /// two observations. It is computed in <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <param name="groups">The group of each observation. Equal labels are one group, and their order does not
    /// matter.</param>
    /// <param name="values">The number for each observation.</param>
    /// <remarks>
    /// <para>
    /// The square of the result is the share of the variation in the numbers that lies between the means of the
    /// groups. The result is from 0, if every group has the same mean, to 1, if the numbers in each group are all the
    /// same. It has no sign. Exchanging the two variables asks a different question and gives a different answer.
    /// </para>
    /// <para>
    /// With few observations in each group the result is well above zero even when nothing connects the group and the
    /// number. If every observation has a group of its own, it is 1.
    /// </para>
    /// <para>
    /// The result is NaN if a label or a number is missing, if a number is infinite, or if every number is the same.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// observations.</exception>
    public static TResult CorrelationRatio<TGroup, T, TResult>(ReadOnlySpan<TGroup> groups, ReadOnlySpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        return CorrelationRatio<TGroup, T, TResult>(
            groups, values, new CategoryComparers<TGroup>(SeededEqualityComparer<TGroup>.Instance));
    }

    /// <summary>Gets the correlation ratio, with the rules that decide which labels are the same.</summary>
    internal static TResult CorrelationRatio<TGroup, T, TResult>(
        ReadOnlySpan<TGroup> groups, ReadOnlySpan<T> values, CategoryComparers<TGroup> comparers)
        where TGroup : IEquatable<TGroup>
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(groups.Length, values.Length);

        using var codes = new PooledBuffer<int>(groups.Length);

        return TryNumberGroups(groups, comparers, codes.Values, out var count)
            ? TResult.CreateChecked(GetCorrelationRatio(codes.Values, count, values))
            : TResult.NaN;
    }

    /// <summary>
    /// Numbers the groups from zero in the order in which they first occur. Returns <see langword="false"/> if a label
    /// is missing.
    /// </summary>
    private static bool TryNumberGroups<TGroup>(
        ReadOnlySpan<TGroup> groups, CategoryComparers<TGroup> comparers, Span<int> codes, out int count)
        where TGroup : IEquatable<TGroup>
    {
        IDictionary<TGroup, int> numbers = comparers.Sort is null
            ? new Dictionary<TGroup, int>(comparers.Equality)
            : new SortedDictionary<TGroup, int>(comparers.Sort);
        count = 0;

        for (var i = 0; i < groups.Length; i++)
        {
            var group = groups[i];

            if (CategorySet.IsMissing(group))
            {
                return false;
            }

            if (!numbers.TryGetValue(group, out codes[i]))
            {
                codes[i] = count;
                numbers.Add(group, count++);
            }
        }

        return true;
    }

    private static double GetCorrelationRatio<T>(ReadOnlySpan<int> codes, int groupCount, ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        var center = new SampleCenter<T, double>(values);

        if (center.IsConstant)
        {
            return double.NaN;
        }

        using var meanBuffer = new PooledBuffer<double>(groupCount);
        using var sizeBuffer = new PooledBuffer<int>(groupCount);
        var means = meanBuffer.Values;
        var sizes = sizeBuffer.Values;
        means.Clear();
        sizes.Clear();
        var mean = 0.0;

        for (var i = 0; i < values.Length; i++)
        {
            var deviation = center.GetDeviation(values[i]);
            means[codes[i]] += deviation;
            sizes[codes[i]]++;
            mean += deviation;
        }

        // What rounding left of the mean. A single group has the same, and so no distance from it.
        mean /= values.Length;
        var between = 0.0;

        for (var i = 0; i < means.Length; i++)
        {
            means[i] /= sizes[i];
            var distance = means[i] - mean;
            between += sizes[i] * distance * distance;
        }

        // Adding the two parts keeps the result from 0 to 1, and keeps the digits of a ratio near one.
        var within = 0.0;

        for (var i = 0; i < values.Length; i++)
        {
            var distance = center.GetDeviation(values[i]) - means[codes[i]];
            within += distance * distance;
        }

        return Math.Sqrt(between / (between + within));
    }
}
