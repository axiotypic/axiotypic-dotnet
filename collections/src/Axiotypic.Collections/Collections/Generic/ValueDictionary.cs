// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A dictionary where equality is based on the equality of its contents.
/// </summary>
/// <remarks>
/// Keys and values use default equality; iteration order does not affect equality or hashing.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// </remarks>
public sealed class ValueDictionary<TKey, TValue>
    : IDictionary<TKey, TValue>,
      IReadOnlyDictionary<TKey, TValue>,
      IEquatable<ValueDictionary<TKey, TValue>>
    where TKey : notnull
{
    /// <summary>
    /// An empty <see cref="ValueDictionary{TKey, TValue}"/>.
    /// </summary>
    public static readonly ValueDictionary<TKey, TValue> Empty = new(isReadOnly: true);

    private readonly Dictionary<TKey, TValue> _inner;
    private readonly bool _isReadOnly;

    internal Dictionary<TKey, TValue> InnerDictionary => _inner;

    private ValueDictionary(bool isReadOnly)
    {
        _inner = [];
        _isReadOnly = isReadOnly;
    }

    /// <summary>
    /// Initializes a new, empty <see cref="ValueDictionary{TKey, TValue}"/>.
    /// </summary>
    public ValueDictionary() : this(isReadOnly: false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="ValueDictionary{TKey, TValue}"/> containing the entries of <paramref name="collection"/>.
    /// </summary>
    /// <remarks>Lookups use the default comparer, whatever comparer the source has.</remarks>
    public ValueDictionary(IEnumerable<KeyValuePair<TKey, TValue>> collection)
    {
#pragma warning disable IDE0028 // Simplify collection initialization
        _inner = new(collection);
#pragma warning restore IDE0028 // Simplify collection initialization
    }

    /// <summary>
    /// Initializes a new <see cref="ValueDictionary{TKey, TValue}"/> containing the entries of <paramref name="source"/>.
    /// </summary>
    /// <remarks>Lookups use the default comparer, whatever comparer the source has.</remarks>
    public ValueDictionary(IDictionary<TKey, TValue> source)
    {
#pragma warning disable IDE0028 // Simplify collection initialization
        _inner = new(source);
#pragma warning restore IDE0028 // Simplify collection initialization

    }

    /// <inheritdoc/>
    public TValue this[TKey key]
    {
        get => _inner[key];
        set
        {
            EnsureNotReadOnly();
            _inner[key] = value;
        }
    }

    // A dictionary view exposes its backing dictionary as ICollection.SyncRoot. Keep Empty isolated.
    /// <inheritdoc/>
    public ICollection<TKey> Keys => _isReadOnly ? Array.Empty<TKey>() : _inner.Keys;

    /// <inheritdoc/>
    public ICollection<TValue> Values => _isReadOnly ? Array.Empty<TValue>() : _inner.Values;

    IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;

    IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

    /// <inheritdoc/>
    public int Count => _inner.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => _isReadOnly;

    private void EnsureNotReadOnly()
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only dictionary.");
        }
    }

    /// <inheritdoc/>
    public void Add(TKey key, TValue value)
    {
        EnsureNotReadOnly();
        _inner.Add(key, value);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item)
    {
        EnsureNotReadOnly();
        ((IDictionary<TKey, TValue>)_inner).Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        EnsureNotReadOnly();
        _inner.Clear();
    }

    /// <inheritdoc/>
    public bool Contains(KeyValuePair<TKey, TValue> item)
    {
        return _inner.Contains(item);
    }

    /// <inheritdoc/>
    public bool ContainsKey(TKey key)
    {
        return _inner.ContainsKey(key);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        ((ICollection<KeyValuePair<TKey, TValue>>)_inner).CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is ValueDictionary<TKey, TValue> other && Equals(other);
    }

    /// <inheritdoc/>
    public bool Equals(ValueDictionary<TKey, TValue>? other)
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.Equals((IDictionary<TKey, TValue>)this, other);
    }

    /// <summary>
    /// Gets the object to use in a <c>lock</c> statement to synchronize access to the dictionary.
    /// </summary>
    public object SyncRoot => this;

    /// <summary>
    /// Indicates whether the two dictionaries contain the same set of entries.
    /// </summary>
    public static bool operator ==(ValueDictionary<TKey, TValue>? left, ValueDictionary<TKey, TValue>? right)
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.Equals((IDictionary<TKey, TValue>?)left, right);
    }

    /// <summary>
    /// Indicates whether the two dictionaries do not contain the same set of entries.
    /// </summary>
    public static bool operator !=(ValueDictionary<TKey, TValue>? left, ValueDictionary<TKey, TValue>? right)
    {
        return !DictionaryEqualityComparer<TKey, TValue>.Default.Equals((IDictionary<TKey, TValue>?)left, right);
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        return _inner.GetEnumerator();
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.GetHashCode((IDictionary<TKey, TValue>)this);
    }

    /// <inheritdoc/>
    public bool Remove(TKey key)
    {
        EnsureNotReadOnly();
        return _inner.Remove(key);
    }

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item)
    {
        EnsureNotReadOnly();
        return ((ICollection<KeyValuePair<TKey, TValue>>)_inner).Remove(item);
    }

    /// <summary>
    /// Returns a string representation of the dictionary produced by <see cref="CollectionWriter"/>.
    /// </summary>
    public override string ToString()
    {
        return CollectionWriter.WriteToString(this);
    }

    /// <inheritdoc/>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        return _inner.TryGetValue(key, out value);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_inner).GetEnumerator();
    }

    /// <summary>
    /// Returns a snapshot of the current entries.
    /// </summary>
    public ReadOnlyValueDictionary<TKey, TValue> AsReadOnly()
    {
        return new(this);
    }
}
