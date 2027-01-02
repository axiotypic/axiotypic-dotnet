// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// An <see cref="ISet{T}"/> that defines equality based on the equality of the items it contains.
/// </summary>
/// <remarks>
/// Equality requires equal element comparers as well as equal contents.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// A derived class cannot override this equality. To compare by another rule, use an <see cref="IEqualityComparer{T}"/>.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// </remarks>
[CollectionBuilder(typeof(ValueSet), nameof(ValueSet.Create))]
public class ValueSet<T> : ISet<T>, IEquatable<ValueSet<T>>
{
    private readonly HashSet<T> _set;

    internal HashSet<T> InnerSet => _set;

    /// <summary>
    /// Initializes a new, empty <see cref="ValueSet{T}"/>.
    /// </summary>
    public ValueSet()
    {
        _set = [];
    }

    /// <summary>
    /// Initializes a new, empty <see cref="ValueSet{T}"/> that compares items with <paramref name="comparer"/>.
    /// </summary>
    /// <param name="comparer">Compares items. Null selects the default comparer.</param>
    public ValueSet(IEqualityComparer<T>? comparer)
    {
        _set = new(comparer);
    }

    internal ValueSet(HashSet<T> set)
    {
        _set = set;
    }

    /// <summary>
    /// Initializes a derived collection that takes over the specified set or copies it.
    /// </summary>
    /// <remarks>
    /// After <see cref="CollectionOwnership.Transfer"/>, do not use <paramref name="set"/> again. The two would share
    /// their items, so a change to either would show in both.
    /// </remarks>
    /// <param name="set">The set that holds the items. Both choices keep its comparer.</param>
    /// <param name="ownership">Whether to copy the items or to store them in <paramref name="set"/> itself.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ownership"/> is not a defined value.</exception>
    protected ValueSet(HashSet<T> set, CollectionOwnership ownership)
    {
        ArgumentNullException.ThrowIfNull(set);
        _set = ownership switch
        {
            CollectionOwnership.Copy => new(BackingSet.Unwrap(set), set.Comparer),
            CollectionOwnership.Transfer => set,
            _ => throw new ArgumentOutOfRangeException(nameof(ownership), ownership, null),
        };
    }

    /// <summary>
    /// Initializes a new <see cref="ValueSet{T}"/> containing the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// Keeps the comparer of another <see cref="ValueSet{T}"/>. For any other source, including a
    /// <see cref="HashSet{T}"/>, the new set uses the default comparer.
    /// </remarks>
    public ValueSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        _set = new(BackingSet.Unwrap(set), (set as ValueSet<T>)?._set.Comparer);
    }

    /// <summary>
    /// Initializes a new <see cref="ValueSet{T}"/> containing the elements of <paramref name="set"/> that are distinct
    /// under <paramref name="comparer"/>.
    /// </summary>
    /// <remarks>If the comparer treats several elements as equal, the new set keeps the first.</remarks>
    /// <param name="set">The elements to copy.</param>
    /// <param name="comparer">
    /// Compares items. Null selects the default comparer, even if <paramref name="set"/> is another
    /// <see cref="ValueSet{T}"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    public ValueSet(IEnumerable<T> set, IEqualityComparer<T>? comparer)
    {
        ArgumentNullException.ThrowIfNull(set);

        _set = new(BackingSet.Unwrap(set), comparer);
    }

    /// <summary>
    /// Gets the comparer that lookups, equality and hashing use for items.
    /// </summary>
    public IEqualityComparer<T> Comparer => _set.Comparer;

    /// <summary>
    /// Makes a shallow copy of the current items. Changes to the set leave the snapshot intact.
    /// Items of reference types are shared.
    /// </summary>
    /// <remarks>The snapshot keeps the <see cref="Comparer"/>.</remarks>
    public ReadOnlyValueSet<T> CreateSnapshot()
    {
        return new(this, Comparer);
    }

    /// <inheritdoc/>
    public int Count => _set.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    public bool Add(T item)
    {
        return _set.Add(item);
    }

    void ICollection<T>.Add(T item)
    {
        _ = _set.Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _set.Clear();
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        return _set.Remove(item);
    }

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _set.Contains(item);
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        _set.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        return _set.GetEnumerator();
    }

    /// <inheritdoc/>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        return _set.IsProperSubsetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        return _set.IsProperSupersetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        return _set.IsSubsetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        return _set.IsSupersetOf(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        return _set.Overlaps(other);
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        return _set.SetEquals(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void ExceptWith(IEnumerable<T> other)
    {
        _set.ExceptWith(other);
    }

    /// <inheritdoc/>
    public void IntersectWith(IEnumerable<T> other)
    {
        _set.IntersectWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        _set.SymmetricExceptWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void UnionWith(IEnumerable<T> other)
    {
        _set.UnionWith(BackingSet.ForUnion(_set, other));
    }

    /// <inheritdoc/>
    public sealed override bool Equals(object? obj)
    {
        return obj is ValueSet<T> set && Equals(set);
    }

    /// <summary>
    /// Indicates whether the two sets have equal comparers and contain the same elements.
    /// </summary>
    public static bool operator ==(ValueSet<T>? left, ValueSet<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two sets have different comparers or different elements.
    /// </summary>
    public static bool operator !=(ValueSet<T>? left, ValueSet<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public sealed override int GetHashCode()
    {
        return ValueSet.ContentHashCode(_set);
    }

    /// <inheritdoc/>
    public bool Equals(ValueSet<T>? other)
    {
        return other is not null && ValueSet.ContentEquals(_set, other._set);
    }

    /// <summary>
    /// Returns a string representation of the set produced by <see cref="CollectionWriter"/>.
    /// </summary>
    public override string ToString()
    {
        return CollectionWriter.WriteToString(this);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_set).GetEnumerator();
    }
}
