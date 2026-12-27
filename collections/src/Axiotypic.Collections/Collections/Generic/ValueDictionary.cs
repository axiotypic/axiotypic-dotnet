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
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// </remarks>
public sealed class ValueDictionary<TKey, TValue>
    : IDictionary<TKey, TValue>,
      IReadOnlyDictionary<TKey, TValue>,
      IEquatable<ValueDictionary<TKey, TValue>>
    where TKey : notnull
{
    /// <summary>
    /// An empty <see cref="ValueDictionary{TKey, TValue}"/> that every caller shares and that rejects changes.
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
    /// <exception cref="ArgumentException">Two entries have keys that the new dictionary treats as equal.</exception>
    public ValueDictionary(IEnumerable<KeyValuePair<TKey, TValue>> collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        _inner = new(BackingDictionary.Find(collection) ?? collection);
    }

    /// <summary>
    /// Initializes a new <see cref="ValueDictionary{TKey, TValue}"/> containing the entries of <paramref name="source"/>.
    /// </summary>
    /// <remarks>Lookups use the default comparer, whatever comparer the source has.</remarks>
    /// <exception cref="ArgumentException">Two entries have keys that the new dictionary treats as equal.</exception>
    public ValueDictionary(IDictionary<TKey, TValue> source)
        : this((source ?? throw new ArgumentNullException(nameof(source))).AsEnumerable())
    {
    }

    /// <inheritdoc/>
    public TValue this[TKey key]
    {
        get => _inner[key];
        set
        {
            ReadOnlyGuard.ThrowIf(_isReadOnly);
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

    /// <inheritdoc/>
    public void Add(TKey key, TValue value)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _inner.Add(key, value);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        ((IDictionary<TKey, TValue>)_inner).Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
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
        CopyDestination.Validate(array, arrayIndex);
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
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two dictionaries do not contain the same set of entries.
    /// </summary>
    public static bool operator !=(ValueDictionary<TKey, TValue>? left, ValueDictionary<TKey, TValue>? right)
    {
        return !(left == right);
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
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return _inner.Remove(key);
    }

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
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
    /// Makes a shallow copy of the current entries, just like <see cref="CreateSnapshot"/>.
    /// </summary>
    public ReadOnlyValueDictionary<TKey, TValue> AsReadOnly()
    {
        return CreateSnapshot();
    }

    /// <summary>
    /// Makes a shallow copy of the current entries. Changes to the dictionary leave the snapshot intact.
    /// Keys and values of reference types are shared.
    /// </summary>
    public ReadOnlyValueDictionary<TKey, TValue> CreateSnapshot()
    {
        return new(this);
    }
}
