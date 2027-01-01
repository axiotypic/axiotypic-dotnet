// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Returns the correlation ratio η for at least two observations. It measures how much the group means differ
    /// relative to the overall spread.
    /// </summary>
    /// <inheritdoc cref="CorrelationRatio{TGroup, T, TResult}(ReadOnlySpan{TGroup}, ReadOnlySpan{T})"/>
    public static T CorrelationRatio<TGroup, T>(this ReadOnlySpan<TGroup> groups, ReadOnlySpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, IFloatingPointIeee754<T>
    {
        return CorrelationRatio<TGroup, T, T>(groups, values);
    }

    /// <summary>
    /// Returns the correlation ratio η for at least two observations. It measures how much the group means differ
    /// relative to the overall spread. The calculation uses <see cref="double"/> and converts the result to
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <param name="groups">The group of each observation. Equal labels are one group, and their order does not
    /// matter.</param>
    /// <param name="values">The number for each observation.</param>
    /// <remarks>
    /// <para>
    /// The square of the result is the share of the variation in the numbers that lies between the means of the
    /// groups. The result is from 0, if every group has the same mean, to 1, if the numbers in each group are all the
    /// same. It has no sign. Exchanging the two variables asks a different question and can change the result.
    /// </para>
    /// <para>
    /// With few observations per group the result can be well above zero even when nothing connects the group and the
    /// number. If the numbers vary, one group gives 0 and a separate group for each observation gives 1.
    /// </para>
    /// <para>
    /// The result is NaN if a label is null, NA or a floating-point NaN, if a number is missing or infinite, or if every
    /// number is the same. It is also NaN if two numbers are further apart than a <see cref="double"/> can hold and one
    /// of them does not fit in one, as a <see cref="System.Numerics.Decimal128"/> may not. In a number type of your own,
    /// differences that are all too small for a <see cref="double"/> count as none.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// observations.</exception>
    public static TResult CorrelationRatio<TGroup, T, TResult>(this ReadOnlySpan<TGroup> groups, ReadOnlySpan<T> values)
        where TGroup : IEquatable<TGroup>
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(groups.Length, values.Length);

        using var codes = new PooledBuffer<int>(groups.Length);

        return TryNumberGroups(groups, codes.Values, out var count)
            ? TResult.CreateChecked(GetCorrelationRatio(codes.Values, count, values))
            : TResult.NaN;
    }

    /// <summary>
    /// Numbers the groups from zero in the order in which they first occur. Returns <see langword="false"/> if a label
    /// is missing.
    /// </summary>
    private static bool TryNumberGroups<TGroup>(ReadOnlySpan<TGroup> groups, Span<int> codes, out int count)
        where TGroup : IEquatable<TGroup>
    {
        var numbers = new Dictionary<TGroup, int>(SeededEqualityComparer<TGroup>.Instance);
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

    /// <summary>
    /// Gets the correlation ratio from the number of each observation's group. A group can have no observations.
    /// </summary>
    internal static double GetCorrelationRatio<T>(ReadOnlySpan<int> codes, int groupCount, ReadOnlySpan<T> values)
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
            if (sizes[i] == 0)
            {
                continue;
            }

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
