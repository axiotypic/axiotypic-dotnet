// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ReadOnlyWrappedSet{T}"/> instances.
/// </summary>
public static class ReadOnlyWrappedSet
{
    /// <summary>
    /// Creates a read-only view of <paramref name="set"/>, and never copies it.
    /// </summary>
    /// <remarks>
    /// The view shows later changes to <paramref name="set"/>, and finds items by its rules.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="set">The set to view.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    public static ReadOnlyWrappedSet<T> Wrap<T>(IReadOnlySet<T> set)
    {
        return new ReadOnlyWrappedSet<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> with its own copy of the distinct elements of
    /// <paramref name="items"/>.
    /// </summary>
    /// <remarks>
    /// Later changes to <paramref name="items"/> do not show in the new set. The declared type of
    /// <paramref name="items"/> makes no difference, and the new set never takes its comparer.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The elements to copy. Of those that the comparer treats as equal, the first is kept.</param>
    /// <param name="comparer">The comparer of the new set, or null for the default comparer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static ReadOnlyWrappedSet<T> CreateRange<T>(IEnumerable<T> items, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        var set = new HashSet<T>(BackingSet.Unwrap(items), comparer);

        // No lookup in an empty set can succeed, so its comparer makes no difference.
        return set.Count == 0 ? ReadOnlyWrappedSet<T>.Empty : new(set);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static ReadOnlyWrappedSet<T> Create<T>(ReadOnlySpan<T> span)
    {
        return span.IsEmpty ? ReadOnlyWrappedSet<T>.Empty : new(WrappedSet.CreateHashSet(span));
    }
}
