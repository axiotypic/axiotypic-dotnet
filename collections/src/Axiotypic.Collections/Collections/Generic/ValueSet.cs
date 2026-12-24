// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A set of initialization methods for instances of <see cref="ValueSet{T}"/>.
/// </summary>
public static class ValueSet
{
    /// <summary>
    /// Creates a <see cref="ValueSet{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The elements to store in the set.</param>
    /// <returns>A <see cref="ValueSet{T}"/> containing the specified items.</returns>
    public static ValueSet<T> Create<T>(ReadOnlySpan<T> items)
    {
        return new(Set.CreateHashSet(items));
    }

    internal static bool ContentEquals<T>(HashSet<T> left, HashSet<T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count || !left.Comparer.Equals(right.Comparer))
        {
            return false;
        }

        // Comparing the backing sets lets HashSet use the same-comparer path without a temporary bitmap.
        NestingGuard.EnsureStack<T>(left.Count);
        return left.SetEquals(right);
    }

    internal static int ContentHashCode<T>(HashSet<T> items)
    {
        NestingGuard.EnsureStack<T>(items.Count);
        var hash = 0;
        var comparer = items.Comparer;
        foreach (var item in items)
        {
            // Mix each hash first, so that structured hashes do not cancel each other. Then add rather than XOR,
            // because two different items can have the same hash, and XOR would cancel the pair.
            hash = unchecked(hash + HashCode.Combine(item is null ? 0 : comparer.GetHashCode(item)));
        }

        return HashCode.Combine(items.Count, hash);
    }
}

/// <summary>
/// An <see cref="ISet{T}"/> that defines equality based on the equality of the items it contains.
/// </summary>
/// <remarks>
/// Equality requires equal element comparers as well as equal contents.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// </remarks>
[CollectionBuilder(typeof(ValueSet), nameof(ValueSet.Create))]
public class ValueSet<T> : ISet<T>, IEquatable<ValueSet<T>>
{
    /// <summary>
    /// An empty <see cref="ValueSet{T}"/> that every caller shares and that rejects changes.
    /// </summary>
    public static readonly ValueSet<T> Empty = new(isReadOnly: true);

    private readonly HashSet<T> _set;
    private readonly bool _isReadOnly;

    internal HashSet<T> InnerSet => _set;

    /// <summary>
    /// Initializes a new, empty <see cref="ValueSet{T}"/>.
    /// </summary>
    public ValueSet() : this(isReadOnly: false)
    {
    }

    internal ValueSet(HashSet<T> set)
    {
        _set = set;
    }

    private ValueSet(bool isReadOnly)
    {
        _set = [];
        _isReadOnly = isReadOnly;
    }

    /// <summary>
    /// Provides a method for derived types to directly set the backing store. <paramref name="noCopy"/> must be <c>true</c>.
    /// </summary>
    /// <param name="set">The set to use as the backing store.</param>
    /// <param name="noCopy">Must be true.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="noCopy"/> is <c>false</c>.</exception>
    protected ValueSet(HashSet<T> set, bool noCopy)
    {
        ArgumentNullException.ThrowIfNull(set);
        Guard.IsTrue(noCopy);
        _set = set;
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

    /// <inheritdoc/>
    public int Count => _set.Count;

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.
    bool ICollection<T>.IsReadOnly => _isReadOnly;
#pragma warning restore CA1033

    /// <inheritdoc/>
    public bool Add(T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return _set.Add(item);
    }

    void ICollection<T>.Add(T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _ = _set.Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _set.Clear();
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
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
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _set.ExceptWith(other);
    }

    /// <inheritdoc/>
    public void IntersectWith(IEnumerable<T> other)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _set.IntersectWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _set.SymmetricExceptWith(BackingSet.Unwrap(other));
    }

    /// <inheritdoc/>
    public void UnionWith(IEnumerable<T> other)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _set.UnionWith(other);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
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
    public override int GetHashCode()
    {
        return ValueSet.ContentHashCode(_set);
    }

    /// <inheritdoc/>
    public virtual bool Equals(ValueSet<T>? other)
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
