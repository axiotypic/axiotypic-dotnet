// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="WrappedSet{T}"/> instances.
/// </summary>
public static class WrappedSet
{
    /// <summary>
    /// Creates a <see cref="WrappedSet{T}"/> that keeps its items in <paramref name="set"/>, and never copies them.
    /// </summary>
    /// <remarks>
    /// A change to either set shows in both, and the new set finds items by the rules of <paramref name="set"/>.
    /// If <paramref name="set"/> is read-only, such as a <see cref="ReadOnlyValueSet{T}"/>, then
    /// <see cref="WrappedSet{T}.IsReadOnly"/> is <see langword="true"/> and the new set passes each change to
    /// <paramref name="set"/>, which rejects it.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="set">The set to share.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    public static WrappedSet<T> Wrap<T>(ISet<T> set)
    {
        return new WrappedSet<T>(set, copyReadOnlyValueSet: false);
    }

    /// <summary>
    /// Creates a <see cref="WrappedSet{T}"/> with its own copy of the distinct elements of <paramref name="items"/>.
    /// </summary>
    /// <remarks>
    /// Later changes to <paramref name="items"/> do not show in the new set. The declared type of
    /// <paramref name="items"/> makes no difference, and the new set never takes its comparer.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The elements to copy. Of those that the comparer treats as equal, the first is kept.</param>
    /// <param name="comparer">The comparer of the new set, or null for the default comparer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static WrappedSet<T> CreateRange<T>(IEnumerable<T> items, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        return Wrap(new HashSet<T>(BackingSet.Unwrap(items), comparer));
    }

    /// <summary>
    /// Creates a <see cref="WrappedSet{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static WrappedSet<T> Create<T>(ReadOnlySpan<T> span)
    {
        return Wrap(CreateHashSet(span));
    }

    internal static HashSet<T> CreateHashSet<T>(ReadOnlySpan<T> span)
    {
        var set = new HashSet<T>(span.Length);
        foreach (var item in span)
        {
            _ = set.Add(item);
        }

        return set;
    }
}
