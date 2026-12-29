// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>The checks that the members of an ordered category set share.</summary>
internal static class CategoryOrder
{
    public static void ThrowIfNotOrdered(IReadOnlyCategorySet categories)
    {
        if (!categories.IsOrdered)
        {
            throw new InvalidOperationException(
                "The categories have no order. Create the set as ordered to give each category a position.");
        }
    }

    public static int IndexOf<T>(IReadOnlyCategorySet<T> positions, T category, IEqualityComparer<T>? comparer)
        where T : IEquatable<T>
    {
        if (category is null || MissingValue<T>.Is(category))
        {
            return -1;
        }

        // An external set's default IndexOf cannot see a comparer supplied to the wrapper.
        return comparer is null || positions is ICategorySetComparerProvider<T>
            ? positions.IndexOf(category)
            : FindIndex(positions, category, comparer);
    }

    public static int FindIndex<T>(IReadOnlyCategorySet<T> categories, T category, IEqualityComparer<T>? comparer)
        where T : IEquatable<T>
    {
        var index = 0;
        foreach (var candidate in categories)
        {
            if (candidate is not null && (comparer?.Equals(candidate, category) ?? candidate.Equals(category)))
            {
                return index;
            }

            index++;
        }

        return -1;
    }

    public static int Compare<T>(IReadOnlyCategorySet<T> categories, T x, T y)
        where T : IEquatable<T>
    {
        ThrowIfNotOrdered(categories);

        var first = categories.IndexOf(x);

        if (first < 0)
        {
            throw new ArgumentException($"{MessageText.Describe(x)} is not a category.", nameof(x));
        }

        var second = categories.IndexOf(y);

        if (second < 0)
        {
            throw new ArgumentException($"{MessageText.Describe(y)} is not a category.", nameof(y));
        }

        return first.CompareTo(second);
    }
}
