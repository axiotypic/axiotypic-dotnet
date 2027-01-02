// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Static factories for <see cref="ReadOnlyCategorySet{T}"/>.</summary>
public static class ReadOnlyCategorySet
{
    /// <summary>
    /// Creates a read-only category set wrapping <paramref name="set"/>. Returns
    /// <paramref name="set"/> itself when it is already a <see cref="ReadOnlyCategorySet{T}"/>.
    /// An empty unordered set yields the shared empty set unless it has a sort order,
    /// a recognized non-default equality comparer or an explicitly supplied comparer.
    /// </summary>
    /// <remarks>
    /// The view shows later changes to <paramref name="set"/>, and is ordered if <paramref name="set"/> is an ordered
    /// category set, of this library or another. The shared empty set never changes. To keep a view of a set that is
    /// empty now, pass its comparer to the other overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is <see langword="null"/>.</exception>
    public static ReadOnlyCategorySet<T> Create<T>(IReadOnlySet<T> set)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(set);

        if (set is ReadOnlyCategorySet<T> readOnlyCategorySet)
        {
            return readOnlyCategorySet;
        }

        var comparers = CategorySet.GetComparers(set);
        if (set.Count == 0 && set is not IReadOnlyCategorySet { IsOrdered: true } && !comparers.PreserveWhenEmpty)
        {
            return ReadOnlyCategorySet<T>.Empty;
        }

        return new ReadOnlyCategorySet<T>(set, comparers);
    }

    /// <summary>
    /// Wraps <paramref name="set"/> in a read-only view and uses <paramref name="comparer"/> for
    /// counting and copying categories, even when the set is initially empty.
    /// </summary>
    /// <remarks>
    /// Use this overload when the set cannot implement <see cref="ICategorySetComparerProvider{T}"/>.
    /// The comparer must match the set's membership rules and remain valid when its contents change.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The set or comparer is null.</exception>
    public static ReadOnlyCategorySet<T> Create<T>(IReadOnlySet<T> set, IEqualityComparer<T> comparer)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(comparer);
        return new ReadOnlyCategorySet<T>(set, new CategoryComparers<T>(comparer, IsExplicit: true));
    }

    /// <summary>
    /// Creates a set with one of each category in <paramref name="span"/>. Collection expressions call this method.
    /// </summary>
    public static ReadOnlyCategorySet<T> Create<T>(ReadOnlySpan<T> span)
        where T : IEquatable<T>
    {
        if (span.Length == 0)
        {
            return ReadOnlyCategorySet<T>.Empty;
        }

        return new ReadOnlyCategorySet<T>(span.ToArray(), ordered: false);
    }

    /// <summary>
    /// Creates a read-only ordered category set from the categories, listed from the lowest to the highest.
    /// </summary>
    /// <exception cref="ArgumentException">A category is listed twice, or is null or a missing value.</exception>
    public static ReadOnlyCategorySet<T> CreateOrdered<T>(params ReadOnlySpan<T> categories)
        where T : IEquatable<T>
    {
        return new ReadOnlyCategorySet<T>(categories.ToArray(), ordered: true);
    }
}
