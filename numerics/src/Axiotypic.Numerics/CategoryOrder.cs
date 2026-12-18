// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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

    public static int Compare<T>(IReadOnlyCategorySet<T> categories, T x, T y)
        where T : IEquatable<T>
    {
        ThrowIfNotOrdered(categories);

        var first = categories.IndexOf(x);

        if (first < 0)
        {
            throw new ArgumentException($"{x} is not a category.", nameof(x));
        }

        var second = categories.IndexOf(y);

        if (second < 0)
        {
            throw new ArgumentException($"{y} is not a category.", nameof(y));
        }

        return first.CompareTo(second);
    }
}
