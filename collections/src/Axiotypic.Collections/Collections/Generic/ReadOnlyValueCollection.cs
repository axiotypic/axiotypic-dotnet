// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ReadOnlyValueCollection{T}"/> instances.
/// </summary>
public static class ReadOnlyValueCollection
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyValueCollection{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueCollection{T}"/> containing the specified items.</returns>
    public static ReadOnlyValueCollection<T> Create<T>(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return ReadOnlyValueCollection<T>.Empty;
        }

        var list = new List<T>(items.Length);
        list.AddRange(items);

        return CreateUnsafe(list);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueCollection{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueCollection{T}"/> containing the specified items.</returns>
    public static ReadOnlyValueCollection<T> Create<T>(Span<T> items)
    {
        return Create((ReadOnlySpan<T>)items);
    }

    /// <summary>
    /// Copies the sequence into an independent list, even if the source is a <see cref="ReadOnlyValueCollection{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueCollection{T}"/>.</returns>
    public static ReadOnlyValueCollection<T> CreateRange<T>(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        // ICollection<T>.Add and Clear are available to deserializers, so copies must own their lists.
        return new(items);
    }

    /// <summary>
    /// Takes ownership of the list without copying it. Give up all other references to the list.
    /// </summary>
#pragma warning disable CA1002 // The point of this member is to take over a list without a copy.
    public static ReadOnlyValueCollection<T> CreateUnsafe<T>(List<T> items)
    {
        return new(items);
    }
#pragma warning restore CA1002

    internal static bool ContentEquals<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        NestingGuard.EnsureStack<T>(left.Length);
        return left.SequenceEqual(right);
    }

    internal static int ContentHashCode<T>(ReadOnlySpan<T> items)
    {
        NestingGuard.EnsureStack<T>(items.Length);
        var hash = new HashCode();

        foreach (var item in items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
