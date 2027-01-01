// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// An <see cref="IReadOnlySet{T}"/> that defines equality based on the equality of the items it contains.
/// </summary>
/// <remarks>
/// Equality requires equal element comparers as well as equal contents.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// A derived class cannot override this equality. To compare by another rule, use an <see cref="IEqualityComparer{T}"/>.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// All interface members that would change the collection throw <see cref="NotSupportedException"/>.
/// </remarks>
[CollectionBuilder(typeof(ReadOnlyValueSet), nameof(ReadOnlyValueSet.Create))]
[JsonConverter(typeof(JsonReadOnlyValueSetConverter<>))]
public class ReadOnlyValueSet<T> : IReadOnlySet<T>, IEquatable<ReadOnlyValueSet<T>>, ICollection<T>, ISet<T>
{
    /// <summary>
    /// An empty <see cref="ReadOnlyValueSet{T}"/> that every caller shares and that rejects changes.
    /// </summary>
    public static readonly ReadOnlyValueSet<T> Empty = new();
    private readonly HashSet<T> _set;

    internal HashSet<T> InnerSet => _set;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public ReadOnlyValueSet()
    {
        _set = [];
    }

    internal ReadOnlyValueSet(HashSet<T> set)
    {
        _set = set;
    }

    /// <summary>
    /// Initializes a derived collection that takes over the specified set or copies it.
    /// </summary>
    /// <remarks>
    /// After <see cref="CollectionOwnership.Transfer"/>, do not use <paramref name="set"/> again. A later change to it
    /// would also change this collection and its hash code.
    /// </remarks>
    /// <param name="set">The set that holds the items. Both choices keep its comparer.</param>
    /// <param name="ownership">Whether to copy the items or to store them in <paramref name="set"/> itself.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ownership"/> is not a defined value.</exception>
    protected ReadOnlyValueSet(HashSet<T> set, CollectionOwnership ownership)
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
    /// Initializes a new <see cref="ReadOnlyValueSet{T}"/> containing the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// Keeps the comparer of another <see cref="ReadOnlyValueSet{T}"/>. For any other source, including a
    /// <see cref="HashSet{T}"/>, the new set uses the default comparer.
    /// </remarks>
    public ReadOnlyValueSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        _set = new(BackingSet.Unwrap(set), (set as ReadOnlyValueSet<T>)?._set.Comparer);
    }

    /// <inheritdoc/>
    public int Count => _set.Count;

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.

    bool ICollection<T>.IsReadOnly => true;

    void ICollection<T>.Add(T item)
    {
        throw ReadOnlyGuard.Error();
    }

    void ICollection<T>.Clear()
    {
        throw ReadOnlyGuard.Error();
    }

    bool ICollection<T>.Remove(T item)
    {
        throw ReadOnlyGuard.Error();
    }

    bool ISet<T>.Add(T item)
    {
        throw ReadOnlyGuard.Error();
    }

    void ISet<T>.ExceptWith(IEnumerable<T> other)
    {
        throw ReadOnlyGuard.Error();
    }

    void ISet<T>.IntersectWith(IEnumerable<T> other)
    {
        throw ReadOnlyGuard.Error();
    }

    void ISet<T>.SymmetricExceptWith(IEnumerable<T> other)
    {
        throw ReadOnlyGuard.Error();
    }

    void ISet<T>.UnionWith(IEnumerable<T> other)
    {
        throw ReadOnlyGuard.Error();
    }

#pragma warning restore CA1033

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
    public sealed override bool Equals(object? obj)
    {
        return obj is ReadOnlyValueSet<T> set && Equals(set);
    }

    /// <summary>
    /// Indicates whether the two sets have equal comparers and contain the same elements.
    /// </summary>
    public static bool operator ==(ReadOnlyValueSet<T>? left, ReadOnlyValueSet<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two sets have different comparers or different elements.
    /// </summary>
    public static bool operator !=(ReadOnlyValueSet<T>? left, ReadOnlyValueSet<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public sealed override int GetHashCode()
    {
        return ValueSet.ContentHashCode(_set);
    }

    /// <inheritdoc/>
    public bool Equals(ReadOnlyValueSet<T>? other)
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

    private static ReadOnlyValueSet<T> Copy(IEnumerable<T> collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return collection is ICollection<T> { Count: 0 } ? Empty : new(collection);
    }

#pragma warning disable CA2225 // Languages without these operators can use the constructors, which copy too.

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
    /// Creates a <see cref="ReadOnlyValueSet{T}"/> containing the elements of the specified hash set that are distinct
    /// under the default comparer, which the new set uses.
    /// </summary>
    public static explicit operator ReadOnlyValueSet<T>(HashSet<T> collection)
    {
        return Copy(BackingSet.Unwrap(collection));
    }

#pragma warning restore CA2225
}
