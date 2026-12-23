// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="Set{T}"/> instances.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming",
    "CA1716:Identifiers should not match keywords", Justification = "Preferred name.")]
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
        return span.IsEmpty ? new() : new(CreateHashSet(span));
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
/// A set that wraps another set, or creates a <see cref="HashSet{T}"/> when it first needs one.
/// </summary>
/// <remarks>Equality is by reference. Use <see cref="ValueSet{T}"/> for a set that compares its contents.</remarks>
/// <typeparam name="T">The type of element stored in the set.</typeparam>
[CollectionBuilder(typeof(Set), nameof(Set.Create))]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming",
    "CA1716:Identifiers should not match keywords", Justification = "Preferred name.")]
public class Set<T> : ISet<T>
{
    private ISet<T>? _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="Set{T}"/>.
    /// </summary>
    public Set()
    {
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

        if (set is IReadOnlyCollection<T> col)
        {
            if (col.Count > 0)
            {
                _inner = new HashSet<T>(BackingSet.Unwrap(set));
            }
        }
        else
        {
            _inner = new HashSet<T>(set);
        }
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

    internal ISet<T>? InnerSet => _inner;

    private ISet<T> Inner => _inner ??= new HashSet<T>();

    /// <summary>
    /// Gets a value indicating whether the set is empty.
    /// </summary>
    public bool IsEmpty => _inner is null || _inner.Count == 0;

    /// <inheritdoc/>
    public int Count => _inner?.Count ?? 0;

    /// <inheritdoc/>
    public bool IsReadOnly => _inner?.IsReadOnly ?? false;

    /// <summary>
    /// Returns a <see cref="ReadOnlyWrappedSet{T}"/> view over this set.
    /// </summary>
    public ReadOnlyWrappedSet<T> AsReadOnly()
    {
        return new ReadOnlyWrappedSet<T>(Inner as IReadOnlySet<T> ?? new System.Collections.ObjectModel.ReadOnlySet<T>(Inner));
    }

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _inner is not null && _inner.Contains(item);
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        return _inner?.GetEnumerator() ?? Enumerable.Empty<T>().GetEnumerator();
    }

    /// <inheritdoc/>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is null ? other.Any() : _inner.IsProperSubsetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is not null && _inner.IsProperSupersetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is null || _inner.IsSubsetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is null ? !other.Any() : _inner.IsSupersetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is not null && _inner.Overlaps(other);
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _inner is null ? !other.Any() : _inner.SetEquals(BackingSet.Unwrap(other));
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc/>
    public bool Add(T item)
    {
        return Inner.Add(item);
    }

    /// <inheritdoc/>
    public void ExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            // SortedSet<T> can remove its own items, but not while this wrapper enumerates them.
            other = Inner;
        }
        else if (other is Set<T> or ReadOnlyWrappedSet<T> && Inner is not HashSet<T>)
        {
            // The other set may read from this set's storage. Except in HashSet<T>, a removal makes that
            // enumeration throw, so copy the items first. ToArray would call CopyTo, which can return different
            // items from the enumerator of a subclass.
            var items = new List<T>();
            foreach (var item in other)
            {
                items.Add(item);
            }

            other = items;
        }

        Inner.ExceptWith(other);
    }

    /// <inheritdoc/>
    public void IntersectWith(IEnumerable<T> other)
    {
        Inner.IntersectWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        Inner.SymmetricExceptWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void UnionWith(IEnumerable<T> other)
    {
        Inner.UnionWith(other);
    }

    void ICollection<T>.Add(T item)
    {
        _ = Inner.Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _inner?.Clear();
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        Inner.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        return _inner is not null && _inner.Remove(item);
    }
}
