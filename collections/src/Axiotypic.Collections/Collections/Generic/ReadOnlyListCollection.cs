// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="ReadOnlyListCollection{T}"/> instances.
/// </summary>
public static class ReadOnlyListCollection
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyListCollection{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyListCollection{T}"/> containing the specified items.</returns>
    public static ReadOnlyListCollection<T> Create<T>(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return ReadOnlyListCollection<T>.Empty;
        }

        var list = new List<T>(items.Length);
        list.AddRange(items);

        return CreateUnsafe(list);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyListCollection{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyListCollection{T}"/> containing the specified items.</returns>
    public static ReadOnlyListCollection<T> Create<T>(Span<T> items)
    {
        return Create((ReadOnlySpan<T>)items);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyListCollection{T}"/> populated with the contents of the specified sequence.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyListCollection{T}"/>.</returns>
    public static ReadOnlyListCollection<T> CreateRange<T>(IEnumerable<T> items)
    {
        if (items is ReadOnlyListCollection<T> r)
        {
            // If the provided instance is a `ReadOnlyListCollection<T>`, then the underlying backing store can be shared.
            return CreateUnsafe(r._items);
        }

        if (items is ReadOnlyValueCollection<T> rv)
        {
            return CreateUnsafe(rv._items);
        }

        return CreateUnsafe(items.ToList());
    }

    /// <summary>
    /// Unsafely creates a <see cref="ReadOnlyListCollection{T}"/> using the provided list as its backing store.
    /// This should only be done when the caller is the only holder of the list, and does not mutate it after constructing this collection.
    /// </summary>
#pragma warning disable CA1002 // Do not expose generic lists
    public static ReadOnlyListCollection<T> CreateUnsafe<T>(List<T> items)
    {
        return new(items);
    }
#pragma warning restore CA1002 // Do not expose generic lists
}
