// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A read-only wrapper around an <see cref="IReadOnlySet{T}"/>.
/// </summary>
/// <remarks>
/// Call <see cref="ReadOnlyWrappedSet.Wrap{T}(IReadOnlySet{T})"/> for a view of a set, or
/// <see cref="ReadOnlyWrappedSet.CreateRange{T}(IEnumerable{T}, IEqualityComparer{T})"/> to copy items.
/// </remarks>
/// <typeparam name="T">The type of element stored in the set.</typeparam>
[CollectionBuilder(typeof(ReadOnlyWrappedSet), nameof(ReadOnlyWrappedSet.Create))]
public class ReadOnlyWrappedSet<T> : IReadOnlySet<T>
{
    /// <summary>
    /// An empty <see cref="ReadOnlyWrappedSet{T}"/>.
    /// </summary>
    public static readonly ReadOnlyWrappedSet<T> Empty = new(new HashSet<T>());

    private readonly IReadOnlySet<T> _inner;

    internal IReadOnlySet<T> InnerSet => _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyWrappedSet{T}"/>.
    /// </summary>
    public ReadOnlyWrappedSet()
    {
        _inner = Empty;
    }

    /// <summary>
    /// Initializes a derived set with a copy of the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// The new set uses the default comparer. An argument whose declared type implements <see cref="IReadOnlySet{T}"/>
    /// selects the overload that wraps the set. To copy a set, or to choose the comparer, pass that overload a new
    /// <see cref="HashSet{T}"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    protected ReadOnlyWrappedSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var items = BackingSet.Unwrap(set);
        _inner = items is IReadOnlyCollection<T> { Count: 0 } ? Empty : new HashSet<T>(items);
    }

    /// <summary>
    /// Initializes a derived set that is a view of <paramref name="set"/>, and shows later changes to it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    protected internal ReadOnlyWrappedSet(IReadOnlySet<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _inner = set;
    }

    /// <summary>
    /// Gets a value indicating whether the set is empty.
    /// </summary>
    public bool IsEmpty => _inner.Count == 0;

    /// <inheritdoc/>
    public int Count => _inner.Count;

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
        return _inner.IsProperSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        return _inner.IsProperSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        return _inner.IsSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        return _inner.IsSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        return _inner.Overlaps(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        return _inner.SetEquals(BackingSet.UnwrapFor(_inner, other));
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
