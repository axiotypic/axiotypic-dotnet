// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="Set{T}"/> instances.
/// </summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Only Visual Basic reserves this word, and its code can write [Set].")]
public static class Set
{
    /// <summary>
    /// Creates a <see cref="Set{T}"/> wrapping the specified set, or copying it if it is a <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public static Set<T> Create<T>(ISet<T> set)
    {
        return new Set<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="Set{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static Set<T> Create<T>(ReadOnlySpan<T> span)
    {
        return new(CreateHashSet(span));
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

/// <summary>
/// A set that keeps its items in the set that it wraps, or in a <see cref="HashSet{T}"/> of its own.
/// </summary>
/// <remarks>Equality is by reference. Use <see cref="ValueSet{T}"/> for a set that compares its contents.</remarks>
/// <typeparam name="T">The type of element stored in the set.</typeparam>
[CollectionBuilder(typeof(Set), nameof(Set.Create))]
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Only Visual Basic reserves this word, and its code can write [Set].")]
public class Set<T> : ISet<T>
{
    private readonly ISet<T> _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="Set{T}"/>.
    /// </summary>
    public Set()
    {
        _inner = new HashSet<T>();
    }

    /// <summary>
    /// Initializes a new <see cref="Set{T}"/> containing the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// The new set uses the default comparer. An argument whose declared type implements <see cref="ISet{T}"/> selects
    /// the constructor that wraps it instead.
    /// </remarks>
    public Set(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _inner = new HashSet<T>(BackingSet.Unwrap(set));
    }

    /// <summary>
    /// Initializes a new <see cref="Set{T}"/> wrapping the specified set as its backing store.
    /// </summary>
    /// <remarks>
    /// Copies a <see cref="ReadOnlyValueSet{T}"/> instead, and keeps its comparer, so that changes to the new set
    /// cannot reach it.
    /// </remarks>
    public Set(ISet<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        // ReadOnlyValueSet<T> implements ISet<T>.Add for deserializers, so wrapping one would let Add change it.
        _inner = set is ReadOnlyValueSet<T> values ? new HashSet<T>(BackingSet.Unwrap(set), values.InnerSet.Comparer) : set;
    }

    internal ISet<T> InnerSet => _inner;

    /// <summary>
    /// Gets a value indicating whether the set is empty.
    /// </summary>
    public bool IsEmpty => _inner.Count == 0;

    /// <inheritdoc/>
    public int Count => _inner.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => _inner.IsReadOnly;

    /// <summary>
    /// Returns a <see cref="ReadOnlyWrappedSet{T}"/> view over this set.
    /// </summary>
    public ReadOnlyWrappedSet<T> AsReadOnly()
    {
        return new ReadOnlyWrappedSet<T>(_inner as IReadOnlySet<T> ?? new System.Collections.ObjectModel.ReadOnlySet<T>(_inner));
    }

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _inner.Contains(item);
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        return _inner.GetEnumerator();
    }

    /// <inheritdoc/>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.IsProperSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.IsProperSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.IsSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.IsSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.Overlaps(other);
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner.SetEquals(BackingSet.UnwrapFor(_inner, other));
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc/>
    public bool Add(T item)
    {
        return _inner.Add(item);
    }

    /// <inheritdoc/>
    public void ExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _inner.ExceptWith(PrepareForRemoval(other));
    }

    /// <inheritdoc/>
    public void IntersectWith(IEnumerable<T> other)
    {
        _inner.IntersectWith(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _inner.SymmetricExceptWith(PrepareForRemoval(other));
    }

    /// <summary>
    /// Returns the items of <paramref name="other"/> in a form that the inner set can read while it removes items.
    /// </summary>
    private IEnumerable<T> PrepareForRemoval(IEnumerable<T> other)
    {
        // HashSet<T> allows a removal while something enumerates it.
        if (_inner is HashSet<T>)
        {
            return BackingSet.UnwrapFor(_inner, other);
        }

        // Other sets do not, and the other sequence may read from this set's storage. Examples are another wrapper, a
        // range from SortedSet<T>.GetViewBetween, and a query. So copy the items first. ToArray would call CopyTo,
        // which can return different items from the enumerator of a subclass.
        var items = new List<T>();
        foreach (var item in other)
        {
            items.Add(item);
        }

        return items;
    }

    /// <inheritdoc/>
    public void UnionWith(IEnumerable<T> other)
    {
        _inner.UnionWith(other);
    }

    void ICollection<T>.Add(T item)
    {
        _ = _inner.Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _inner.Clear();
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        _inner.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        return _inner.Remove(item);
    }
}
