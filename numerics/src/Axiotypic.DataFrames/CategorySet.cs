// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

internal readonly record struct CategoryComparers<T>(
    IEqualityComparer<T>? Equality = null, IComparer<T>? Sort = null, bool IsExplicit = false)
    where T : IEquatable<T>
{
    // The most categories that a lookup may have to compare because their default hashes were chosen to be the same.
    private const int MaxDefaultHashes = 100;

    // An empty set may still determine how future additions are compared or sorted.
    public bool PreserveWhenEmpty => IsExplicit || Sort is not null
        || (Equality is not (null or SeededEqualityComparer<T>) && Equality != EqualityComparer<T>.Default);

    /// <summary>Gets the rules of a copy, which uses default equality if the rules of its source are not known.</summary>
    public CategoryComparers<T> ForCopy()
    {
        return Equality is null && Sort is null ? new CategoryComparers<T>(EqualityComparer<T>.Default) : this;
    }

    /// <summary>
    /// Gets the comparer for a table of <paramref name="count"/> categories that will not grow. For a small table this is
    /// the default hash in place of one with random keys, because it is faster.
    /// </summary>
    public IEqualityComparer<T>? GetTableEquality(int count)
    {
        return Equality is SeededEqualityComparer<T> && count <= MaxDefaultHashes ? null : Equality;
    }
}

/// <summary>Static factories for <see cref="CategorySet{T}"/>.</summary>
public static class CategorySet
{
    /// <summary>Identifies a null, NA or floating-point NaN category before comparing keys.</summary>
    public static bool IsMissing<T>(T value) => value is null || MissingValue<T>.Is(value);

    // A wrapper can retain the backing set's equality even when it is copied or wrapped again.
    internal static CategoryComparers<T> GetComparers<T>(IEnumerable<T> set)
        where T : IEquatable<T>
    {
        return set switch
        {
            CategorySet<T> categories => categories.Comparers,
            ReadOnlyCategorySet<T> categories => categories.Comparers,
            ICategorySetComparerProvider<T> provider => new(provider.Comparer, IsExplicit: true),
            // Subclasses can implement ISet membership independently of the base comparer.
            HashSet<T> hashSet when set.GetType() == typeof(HashSet<T>) => new(hashSet.Comparer),
            SortedSet<T> sorted when set.GetType() == typeof(SortedSet<T>) => new(Sort: sorted.Comparer),
            FrozenSet<T> frozen => new(frozen.Comparer),
            ImmutableHashSet<T> hashSet => new(hashSet.KeyComparer),
            ImmutableSortedSet<T> sorted => new(Sort: sorted.KeyComparer),
            _ => default,
        };
    }

    /// <summary>Gets the set that gives positions to a wrapper of <paramref name="set"/>, if it has any.</summary>
    internal static IReadOnlyCategorySet<T>? GetPositions<T>(IEnumerable<T> set)
        where T : IEquatable<T>
    {
        return set switch
        {
            CategorySet<T> categories => categories.Positions,
            ReadOnlyCategorySet<T> categories => categories.Positions,
            IReadOnlyCategorySet<T> categories => categories,
            _ => null,
        };
    }

    // Each storage type implements both ISet<T> and IReadOnlySet<T>.
    internal static ISet<T> CopyStorage<T>(IReadOnlyCategorySet<T> source)
        where T : IEquatable<T>
    {
        var (equality, sort, _) = GetComparers(source);
        if (source.IsOrdered)
        {
            var ordered = new OrderedCategories<T>(source.Count, equality);
            foreach (var category in source)
            {
                if (IsMissing(category))
                {
                    throw new InvalidOperationException(
                        "The ordered set lists null or a missing value, which has no place in an order.");
                }

                if (!ordered.Add(category))
                {
                    throw MergedCategories();
                }
            }

            return ordered;
        }

        if (sort is not null)
        {
            return new SortedSet<T>(source, sort);
        }

        var copy = new HashSet<T>(source, equality);
        // Default equality can also merge values when the source hides its comparer.
        if (copy.Count != source.Count)
        {
            throw MergedCategories();
        }

        return copy;

        static InvalidOperationException MergedCategories()
        {
            return new InvalidOperationException("The comparer of the copy treats two of the categories as equal.");
        }
    }

    /// <summary>Creates a category set wrapping <paramref name="set"/>.</summary>
    public static CategorySet<T> Create<T>(ISet<T> set)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(set);
    }

    /// <summary>
    /// Wraps <paramref name="set"/> and uses <paramref name="comparer"/> for counting and copying categories.
    /// </summary>
    /// <remarks>
    /// Use this overload when the set cannot implement <see cref="ICategorySetComparerProvider{T}"/>.
    /// The comparer must match the set's membership rules and remain valid when its contents change.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The set or comparer is null.</exception>
    public static CategorySet<T> Create<T>(ISet<T> set, IEqualityComparer<T> comparer)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(comparer);
        return new CategorySet<T>(set, new CategoryComparers<T>(comparer, IsExplicit: true));
    }

    /// <summary>
    /// Creates a set with one of each category in <paramref name="span"/>. Collection expressions call this method.
    /// </summary>
    public static CategorySet<T> Create<T>(ReadOnlySpan<T> span)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(span.ToArray());
    }

    /// <summary>
    /// Creates an ordered category set from the categories, listed from the lowest to the highest.
    /// </summary>
    /// <exception cref="ArgumentException">A category is listed twice, or is null or a missing value.</exception>
    public static CategorySet<T> CreateOrdered<T>(params ReadOnlySpan<T> categories)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(categories.ToArray(), ordered: true);
    }
}
