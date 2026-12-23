// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// An <see cref="IReadOnlySet{T}"/> that defines equality based on the equality of the items it contains.
/// </summary>
/// <remarks>
/// Equality requires equal element comparers as well as equal contents.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// <see cref="ICollection{T}"/> and <see cref="ISet{T}"/> are implemented explicitly to support deserialization.
/// From .NET 11, System.Text.Json deserializes any <see cref="IReadOnlySet{T}"/> that is not also an
/// <see cref="ISet{T}"/> with a converter that can create only the interface, so without <see cref="ISet{T}"/>
/// this type would fail to deserialize there. The explicit <see cref="ISet{T}.Add"/>,
/// <see cref="ICollection{T}.Add"/> and <see cref="ICollection{T}.Clear"/> members can mutate the set;
/// the other mutators throw <see cref="NotSupportedException"/>.
/// </remarks>
[CollectionBuilder(typeof(ReadOnlyValueSet), nameof(ReadOnlyValueSet.Create))]
public class ReadOnlyValueSet<T> : IReadOnlySet<T>, IEquatable<ReadOnlyValueSet<T>>, ICollection<T>, ISet<T>
{
    /// <summary>
    /// An empty <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public static readonly ReadOnlyValueSet<T> Empty = new(isReadOnly: true);
    private readonly HashSet<T> _set;
    private readonly bool _isReadOnly;

    internal HashSet<T> InnerSet => _set;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public ReadOnlyValueSet()
    {
        _set = [];
    }

    private ReadOnlyValueSet(bool isReadOnly)
    {
        _set = [];
        _isReadOnly = isReadOnly;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal ReadOnlyValueSet(HashSet<T> set)
    {
        Debug.Assert(set is not null);
        _set = set;
    }

    /// <summary>
    /// Provides a method for derived types to directly set the backing store. <paramref name="noCopy"/> must be <c>true</c>.
    /// </summary>
    /// <param name="set">The set to use as the backing store.</param>
    /// <param name="noCopy">Must be true.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="noCopy"/> is <c>false</c>.</exception>
    protected ReadOnlyValueSet(HashSet<T> set, bool noCopy)
    {
        ArgumentNullException.ThrowIfNull(set);
        Guard.IsTrue(noCopy);
        _set = set;
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// Keeps the comparer of another <see cref="ReadOnlyValueSet{T}"/>. For any other source, including a
    /// <see cref="HashSet{T}"/>, the new set uses the default comparer.
    /// </remarks>
    public ReadOnlyValueSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        _set = set is ReadOnlyValueSet<T> other
            ? new(other._set, other._set.Comparer)
            : new(BackingSet.Unwrap(set), comparer: null);
    }

    /// <inheritdoc/>
    public int Count => _set.Count;

#pragma warning disable CA1033 // Interface methods should be callable by child types

    bool ICollection<T>.IsReadOnly => _isReadOnly; // JsonSerialization

    void ICollection<T>.Add(T item)
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
        }

        _ = _set.Add(item); // JsonSerialization
    }

    void ICollection<T>.Clear()
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
        }

        _set.Clear(); // JsonSerialization
    }

    bool ICollection<T>.Remove(T item)
    {
        ThrowHelper.ThrowNotSupportedException("Cannot remove items from a read-only collection.");
        return false;
    }

    bool ISet<T>.Add(T item)
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
        }

        return _set.Add(item); // JsonSerialization
    }

    void ISet<T>.ExceptWith(IEnumerable<T> other)
    {
        ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
    }

    void ISet<T>.IntersectWith(IEnumerable<T> other)
    {
        ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
    }

    void ISet<T>.SymmetricExceptWith(IEnumerable<T> other)
    {
        ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
    }

    void ISet<T>.UnionWith(IEnumerable<T> other)
    {
        ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only set.");
    }

#pragma warning restore CA1033 // Interface methods should be callable by child types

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
    public override bool Equals(object? obj)
    {
        return obj is ReadOnlyValueSet<T> readOnlyValueSet && Equals(readOnlyValueSet);
    }

    /// <summary>
    /// Indicates whether the two sets have equal comparers and contain the same elements.
    /// </summary>
    public static bool operator ==(ReadOnlyValueSet<T>? left, ReadOnlyValueSet<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two sets do not have equal comparers and contain the same elements.
    /// </summary>
    public static bool operator !=(ReadOnlyValueSet<T>? left, ReadOnlyValueSet<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return ValueSet.ContentHashCode(_set);
    }

    /// <inheritdoc/>
    public virtual bool Equals(ReadOnlyValueSet<T>? other)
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

    private static ReadOnlyValueSet<T> Copy(ICollection<T> collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return collection.Count == 0 ? Empty : new(collection);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of the specified array.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(T[] collection)
    {
        return Copy(collection);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(ReadOnlyListCollection<T> collection)
    {
        return Copy(collection);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(ListCollection<T> collection)
    {
        return Copy(collection);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(System.Collections.ObjectModel.ReadOnlyCollection<T> collection)
    {
        return Copy(collection);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(System.Collections.ObjectModel.Collection<T> collection)
    {
        return Copy(collection);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the elements of the specified hash set.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(HashSet<T> collection)
    {
        return Copy(collection);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates
}
