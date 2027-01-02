// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ReadOnlyValueList{T}"/> instances.
/// </summary>
public static class ReadOnlyValueList
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyValueList{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueList{T}"/> containing the specified items.</returns>
    public static ReadOnlyValueList<T> Create<T>(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return ReadOnlyValueList<T>.Empty;
        }

        var list = new List<T>(items.Length);
        list.AddRange(items);

        return CreateUnsafe(list);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueList{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueList{T}"/> containing the specified items.</returns>
    public static ReadOnlyValueList<T> Create<T>(Span<T> items)
    {
        return Create((ReadOnlySpan<T>)items);
    }

    /// <summary>
    /// Copies the sequence into an independent list, even if the source is a <see cref="ReadOnlyValueList{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The elements to store in the collection.</param>
    /// <returns>A <see cref="ReadOnlyValueList{T}"/>.</returns>
    public static ReadOnlyValueList<T> CreateRange<T>(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return new(items);
    }

    /// <summary>
    /// Copies the items into an independent list that compares its contents.
    /// </summary>
    /// <remarks>
    /// Keeps the order and any duplicates. Items of reference types are shared.
    /// Use this after a slice or a filter of a <see cref="ValueList{T}"/>, because <see cref="ListCollection{T}.Slice"/>
    /// and <see cref="ListCollection{T}.FindAll"/> return a list that compares by reference.
    /// </remarks>
    /// <typeparam name="T">The type of element stored in the collection.</typeparam>
    /// <param name="items">The items to copy.</param>
    /// <returns>A <see cref="ReadOnlyValueList{T}"/> that later changes to the source do not affect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public static ReadOnlyValueList<T> ToReadOnlyValueList<T>(this IEnumerable<T> items)
    {
        return CreateRange(items);
    }

    /// <summary>
    /// Takes ownership of the list without copying it. Give up all other references to the list.
    /// </summary>
#pragma warning disable CA1002 // The point of this member is to take over a list without a copy.
    public static ReadOnlyValueList<T> CreateUnsafe<T>(List<T> items)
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
