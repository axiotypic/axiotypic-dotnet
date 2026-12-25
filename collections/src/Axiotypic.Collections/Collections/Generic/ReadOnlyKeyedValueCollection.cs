// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// An ordered sequence of values with lookup by key. Equality compares the sequence of values.
/// </summary>
/// <remarks>
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// <see cref="ICollection{T}"/> is implemented explicitly to support deserialization. Its <c>Add</c> and <c>Clear</c>
/// can change the collection unless a derived class created it as read-only. Its <c>Remove</c> always throws
/// <see cref="NotSupportedException"/>. <c>Add</c> throws <see cref="ArgumentException"/> if the key is already there,
/// so a repeated key in JSON fails with that exception.
/// </remarks>
public abstract class ReadOnlyKeyedValueCollection<TKey, TValue>
    : ICollection<TValue>,
      IReadOnlyCollection<TValue>,
      IEquatable<ReadOnlyKeyedValueCollection<TKey, TValue>>
    where TKey : notnull
{
    // Dictionary<TKey, TValue> enumerates in insertion order until an entry is removed. Nothing here removes a single
    // entry, so its values are also the sequence.
    private readonly Dictionary<TKey, TValue> _dictionary;
    private readonly bool _isReadOnly;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyKeyedValueCollection{TKey, TValue}"/>.
    /// </summary>
    protected ReadOnlyKeyedValueCollection() : this(isReadOnly: false)
    {
    }

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyKeyedValueCollection{TKey, TValue}"/> that can reject changes,
    /// for an instance that callers share.
    /// </summary>
    /// <param name="isReadOnly">
    /// If <c>true</c>, <see cref="ICollection{T}.Add"/> and <see cref="ICollection{T}.Clear"/> throw
    /// <see cref="NotSupportedException"/>. If <c>false</c>, they change the collection, as they do after the
    /// constructor without parameters.
    /// </param>
    /// <remarks>A copy of a read-only instance can be changed.</remarks>
    protected ReadOnlyKeyedValueCollection(bool isReadOnly)
    {
        _dictionary = [];
        _isReadOnly = isReadOnly;
    }

    /// <summary>
    /// Copies the keys and values of a collection of the same runtime type. For other sources,
    /// derives each key with <see cref="GetKeyForItem"/>.
    /// </summary>
    /// <exception cref="ArgumentException">Two items have the same key.</exception>
    protected ReadOnlyKeyedValueCollection(IEnumerable<TValue> list)
    {
        ArgumentNullException.ThrowIfNull(list);

        // A copy constructor may still need to initialize the selector after this constructor returns.
        _dictionary = list is ReadOnlyKeyedValueCollection<TKey, TValue> other && other.GetType() == GetType()
            ? new(other._dictionary)
            : list.ToDictionary(GetKeyForItem);
    }

    /// <inheritdoc/>
    public int Count => _dictionary.Count;

    /// <summary>
    /// Gets the value associated with the specified key.
    /// </summary>
    public TValue this[TKey key] => _dictionary[key];

    /// <summary>
    /// Gets a read-only collection of the keys for items in this collection.
    /// </summary>
    public IReadOnlyCollection<TKey> Keys => field ??= new KeyCollection(_dictionary);

    // Dictionary.Keys exposes the dictionary through ICollection.SyncRoot, allowing callers
    // to insert values under keys that do not match GetKeyForItem. Keep lookup and iteration live.
    private sealed class KeyCollection(Dictionary<TKey, TValue> dictionary) : IReadOnlyCollection<TKey>, ICollection<TKey>, ICollection
    {
        public int Count => dictionary.Count;
        public bool IsReadOnly => true;
        public bool Contains(TKey item) => dictionary.ContainsKey(item);
        public void CopyTo(TKey[] array, int arrayIndex) => dictionary.Keys.CopyTo(array, arrayIndex);
        void ICollection.CopyTo(Array array, int index) => ((ICollection)dictionary.Keys).CopyTo(array, index);
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        public IEnumerator<TKey> GetEnumerator() => dictionary.Keys.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        void ICollection<TKey>.Add(TKey item) => throw ReadOnlyGuard.Error();
        void ICollection<TKey>.Clear() => throw ReadOnlyGuard.Error();
        bool ICollection<TKey>.Remove(TKey item) => throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// When implemented in a derived class, returns the key for the specified item.
    /// </summary>
    /// <remarks>When deriving keys, the sequence constructor calls this method before the derived constructor body runs.</remarks>
    protected abstract TKey GetKeyForItem(TValue item);

    /// <summary>
    /// Attempts to get the item associated with the specified key.
    /// </summary>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue item)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _dictionary.TryGetValue(key, out item);
    }

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.

    bool ICollection<TValue>.IsReadOnly => _isReadOnly;

    void ICollection<TValue>.Add(TValue item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);

        _dictionary.Add(GetKeyForItem(item), item);
    }

    void ICollection<TValue>.Clear()
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);

        _dictionary.Clear();
    }

    bool ICollection<TValue>.Remove(TValue item)
    {
        throw ReadOnlyGuard.Error();
    }

#pragma warning restore CA1033

    /// <inheritdoc/>
    public bool Contains(TValue item)
    {
        if (item is null)
        {
            // GetKeyForItem may refuse null, so look for a stored null without it.
            return _dictionary.ContainsValue(item);
        }

        return _dictionary.TryGetValue(GetKeyForItem(item), out var existing)
            && EqualityComparer<TValue>.Default.Equals(existing, item);
    }

    /// <summary>
    /// Determines whether the collection contains an item with the specified key.
    /// </summary>
    public bool ContainsKey(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _dictionary.ContainsKey(key);
    }

    /// <inheritdoc/>
    public void CopyTo(TValue[] array, int arrayIndex)
    {
        _dictionary.Values.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public virtual bool Equals(ReadOnlyKeyedValueCollection<TKey, TValue>? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || Count != other.Count)
        {
            return false;
        }

        NestingGuard.EnsureStack<TValue>(Count);
        var left = _dictionary.Values.GetEnumerator();
        var right = other._dictionary.Values.GetEnumerator();
        while (left.MoveNext() && right.MoveNext())
        {
            if (!EqualityComparer<TValue>.Default.Equals(left.Current, right.Current))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ReadOnlyKeyedValueCollection<TKey, TValue>);
    }

    /// <summary>
    /// Indicates whether the two collections contain the same sequence of values.
    /// </summary>
    public static bool operator ==(ReadOnlyKeyedValueCollection<TKey, TValue>? left, ReadOnlyKeyedValueCollection<TKey, TValue>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two collections do not contain the same sequence of values.
    /// </summary>
    public static bool operator !=(ReadOnlyKeyedValueCollection<TKey, TValue>? left, ReadOnlyKeyedValueCollection<TKey, TValue>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        NestingGuard.EnsureStack<TValue>(Count);
        var hash = new HashCode();

        foreach (var i in _dictionary.Values)
        {
            hash.Add(i);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public IEnumerator<TValue> GetEnumerator()
    {
        return _dictionary.Values.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_dictionary.Values).GetEnumerator();
    }

    /// <summary>
    /// Creates a mutable copy of the dictionary.
    /// </summary>
    public Dictionary<TKey, TValue> ToDictionary()
    {
        return new(_dictionary);
    }
}
