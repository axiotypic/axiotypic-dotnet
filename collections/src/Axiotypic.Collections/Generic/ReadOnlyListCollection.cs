// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// Shares the list of another <see cref="ReadOnlyListCollection{T}"/> or copies the items of any other sequence.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyListCollection{T}"/>.</returns>
    public static ReadOnlyListCollection<T> CreateRange<T>(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items is ReadOnlyListCollection<T> source)
        {
            return CreateUnsafe(source._items);
        }

        return CreateUnsafe(ListCopy.Create(items));
    }

    /// <summary>
    /// Takes ownership of the list without copying it. Give up all other references to the list.
    /// </summary>
#pragma warning disable CA1002 // The point of this member is to take over a list without a copy.
    public static ReadOnlyListCollection<T> CreateUnsafe<T>(List<T> items)
    {
        return new(items);
    }
#pragma warning restore CA1002
}
