// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ReadOnlyValueSet{T}"/> instances.
/// </summary>
public static class ReadOnlyValueSet
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The elements to store in the set.</param>
    /// <returns>A <see cref="ReadOnlyValueSet{T}"/> containing the specified items.</returns>
    public static ReadOnlyValueSet<T> Create<T>(ReadOnlySpan<T> items)
    {
        return items.IsEmpty ? ReadOnlyValueSet<T>.Empty : new(WrappedSet.CreateHashSet(items));
    }

    /// <summary>
    /// Copies the distinct items into an independent set that compares its contents.
    /// </summary>
    /// <remarks>
    /// Keeps the comparer of a <see cref="ValueSet{T}"/>, <see cref="ReadOnlyValueSet{T}"/> or <see cref="HashSet{T}"/>.
    /// For any other source, including a query over a set, the new set uses the default comparer. To choose the comparer,
    /// call <see cref="ToReadOnlyValueSet{T}(IEnumerable{T}, IEqualityComparer{T})"/>.
    /// Items of reference types are shared.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The items to copy.</param>
    /// <returns>A <see cref="ReadOnlyValueSet{T}"/> that later changes to the source do not affect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static ReadOnlyValueSet<T> ToReadOnlyValueSet<T>(this IEnumerable<T> items)
    {
        return items.ToReadOnlyValueSet(items switch
        {
            ValueSet<T> set => set.InnerSet.Comparer,
            ReadOnlyValueSet<T> set => set.InnerSet.Comparer,
            // Another comparer could treat distinct items of the source as equal and drop some of them.
            HashSet<T> set => set.Comparer,
            _ => null,
        });
    }

    /// <summary>
    /// Copies the items that are distinct by the specified comparer into an independent set that compares its contents.
    /// </summary>
    /// <remarks>
    /// The new set uses <paramref name="comparer"/> even if the source is a set with another one. Two sets are equal
    /// only if their comparers are equal. Items of reference types are shared.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The items to copy.</param>
    /// <param name="comparer">The comparer to use, or <see langword="null"/> for the default.</param>
    /// <returns>A <see cref="ReadOnlyValueSet{T}"/> that later changes to the source do not affect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static ReadOnlyValueSet<T> ToReadOnlyValueSet<T>(this IEnumerable<T> items, IEqualityComparer<T>? comparer)
    {
        ArgumentNullException.ThrowIfNull(items);

        return new(new HashSet<T>(BackingSet.Unwrap(items), comparer));
    }
}
