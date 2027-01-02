// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A set that keeps its items in the set that it wraps, or in a <see cref="HashSet{T}"/> of its own.
/// </summary>
/// <remarks>
/// Call <see cref="WrappedSet.Wrap{T}(ISet{T})"/> to share the items of a set, or
/// <see cref="WrappedSet.CreateRange{T}(IEnumerable{T}, IEqualityComparer{T})"/> to copy them.
/// Equality is by reference. Use <see cref="ValueSet{T}"/> for a set that compares its contents.
/// </remarks>
/// <typeparam name="T">The type of element stored in the set.</typeparam>
[CollectionBuilder(typeof(WrappedSet), nameof(WrappedSet.Create))]
public class WrappedSet<T> : ISet<T>, IReadOnlySet<T>
{
    private readonly ISet<T> _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="WrappedSet{T}"/>.
    /// </summary>
    public WrappedSet()
    {
        _inner = new HashSet<T>();
    }

    /// <summary>
    /// Initializes a derived set with a copy of the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// The new set uses the default comparer. An argument whose declared type implements <see cref="ISet{T}"/> selects
    /// the overload that wraps the set. To copy a set, or to choose the comparer, pass that overload a new
    /// <see cref="HashSet{T}"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    protected WrappedSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _inner = new HashSet<T>(BackingSet.Unwrap(set));
    }

    /// <summary>
    /// Initializes a derived set that keeps its items in <paramref name="set"/>. A change to either shows in both.
    /// </summary>
    /// <remarks>
    /// Copies a <see cref="ReadOnlyValueSet{T}"/> instead, and keeps its comparer, so that the derived set can change.
    /// <see cref="WrappedSet.Wrap{T}(ISet{T})"/> does not make this exception.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    protected WrappedSet(ISet<T> set) : this(set, copyReadOnlyValueSet: true)
    {
    }

    internal WrappedSet(ISet<T> set, bool copyReadOnlyValueSet)
    {
        ArgumentNullException.ThrowIfNull(set);
        _inner = copyReadOnlyValueSet && set is ReadOnlyValueSet<T> values
            ? new HashSet<T>(BackingSet.Unwrap(set), values.InnerSet.Comparer)
            : set;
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
        // A view of the inner set could find other items, because a subclass can replace the members of ISet<T> and
        // inherit those of IReadOnlySet<T>. This set sends the members of both to ISet<T>.
        return ReadOnlyWrappedSet.Wrap(this);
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
        // The inner set rejects the change, so do not read items that can have side effects or never end.
        if (_inner.IsReadOnly)
        {
            return other;
        }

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
        _inner.UnionWith(BackingSet.ForUnion(_inner, other));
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
