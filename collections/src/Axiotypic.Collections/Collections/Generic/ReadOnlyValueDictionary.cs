// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A dictionary where equality is based on the equality of its contents.
/// </summary>
/// <remarks>
/// Equality and hashing use default key and value equality, independently of the lookup comparer and iteration order.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// <see cref="IDictionary{TKey,TValue}"/> is implemented explicitly to support deserialization. Its <c>Add</c>,
/// <c>Clear</c> and indexer can change the dictionary, and so can the <c>TryAdd</c> extension method, which needs no
/// cast. Its <c>Remove</c> throws <see cref="NotSupportedException"/>.
/// </remarks>
[SuppressMessage("Design", "CA1033:Interface methods should be callable by child types", Justification = "Required")]
public class ReadOnlyValueDictionary<TKey, TValue>
    : IReadOnlyDictionary<TKey, TValue>,
      IDictionary<TKey, TValue>,
      IEquatable<ReadOnlyValueDictionary<TKey, TValue>>
    where TKey : notnull
{
    /// <summary>
    /// An empty <see cref="ReadOnlyValueDictionary{TKey, TValue}"/>.
    /// </summary>
    public static readonly ReadOnlyValueDictionary<TKey, TValue> Empty = new(isReadOnly: true);

    private readonly Dictionary<TKey, TValue> _inner;
    private readonly bool _isReadOnly;

    internal Dictionary<TKey, TValue> InnerDictionary => _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyValueDictionary{TKey, TValue}"/>.
    /// </summary>
    public ReadOnlyValueDictionary()
    {
        _inner = [];
    }

    private ReadOnlyValueDictionary(bool isReadOnly)
    {
        _inner = [];
        _isReadOnly = isReadOnly;
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of <paramref name="collection"/>.
    /// </summary>
    /// <remarks>
    /// Without a <paramref name="comparer"/>, keeps the comparer of another <see cref="ReadOnlyValueDictionary{TKey, TValue}"/>.
    /// For any other source, including a <see cref="Dictionary{TKey, TValue}"/>, lookups use the default comparer.
    /// </remarks>
    public ReadOnlyValueDictionary(IEnumerable<KeyValuePair<TKey, TValue>> collection, IEqualityComparer<TKey>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(collection);
        if (collection is ReadOnlyValueDictionary<TKey, TValue> other)
        {
            comparer ??= other._inner.Comparer;
            // A subclass may expose different entries through its enumerator.
            if (other.GetType() == typeof(ReadOnlyValueDictionary<TKey, TValue>))
            {
                collection = other._inner;
            }
        }
        else if (collection is ValueDictionary<TKey, TValue> dictionary)
        {
            // Dictionary<TKey, TValue> copies another one without rehashing each key.
            collection = dictionary.InnerDictionary;
        }

        _inner = new(collection, comparer);
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of <paramref name="source"/>.
    /// </summary>
    /// <remarks>
    /// Without a <paramref name="comparer"/>, keeps the comparer of another <see cref="ReadOnlyValueDictionary{TKey, TValue}"/>.
    /// For any other source, including a <see cref="Dictionary{TKey, TValue}"/>, lookups use the default comparer.
    /// </remarks>
    public ReadOnlyValueDictionary(IDictionary<TKey, TValue> source, IEqualityComparer<TKey>? comparer = null)
        : this((source ?? throw new ArgumentNullException(nameof(source))).AsEnumerable(), comparer)
    {
    }

    /// <inheritdoc/>
    public TValue this[TKey key] => _inner[key];

    TValue IDictionary<TKey, TValue>.this[TKey key]
    {
        get => _inner[key];
        set
        {
            EnsureMutable();
            _inner[key] = value;
        }
    }

    // A dictionary view exposes its backing dictionary as ICollection.SyncRoot. Keep Empty isolated.
    private ICollection<TKey> KeyCollection => _isReadOnly ? Array.Empty<TKey>() : _inner.Keys;

    private ICollection<TValue> ValueCollection => _isReadOnly ? Array.Empty<TValue>() : _inner.Values;

    /// <inheritdoc/>
    public IEnumerable<TKey> Keys => KeyCollection;

    /// <inheritdoc/>
    public IEnumerable<TValue> Values => ValueCollection;

    /// <inheritdoc/>
    public int Count => _inner.Count;

    ICollection<TKey> IDictionary<TKey, TValue>.Keys => KeyCollection;

    ICollection<TValue> IDictionary<TKey, TValue>.Values => ValueCollection;

    bool ICollection<KeyValuePair<TKey, TValue>>.IsReadOnly
        => _isReadOnly || ((ICollection<KeyValuePair<TKey, TValue>>)_inner).IsReadOnly;

    /// <inheritdoc/>
    public bool ContainsKey(TKey key)
    {
        return _inner.ContainsKey(key);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is ReadOnlyValueDictionary<TKey, TValue> other && Equals(other);
    }

    /// <inheritdoc/>
    public virtual bool Equals(ReadOnlyValueDictionary<TKey, TValue>? other)
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.Equals(this, other);
    }

    /// <summary>
    /// Indicates whether the two dictionaries contain the same set of entries.
    /// </summary>
    public static bool operator ==(ReadOnlyValueDictionary<TKey, TValue>? left, ReadOnlyValueDictionary<TKey, TValue>? right)
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.Equals(left, right);
    }

    /// <summary>
    /// Indicates whether the two dictionaries do not contain the same set of entries.
    /// </summary>
    public static bool operator !=(ReadOnlyValueDictionary<TKey, TValue>? left, ReadOnlyValueDictionary<TKey, TValue>? right)
    {
        return !DictionaryEqualityComparer<TKey, TValue>.Default.Equals(left, right);
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        return _inner.GetEnumerator();
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return DictionaryEqualityComparer<TKey, TValue>.Default.GetHashCode(this);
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

    private void EnsureMutable()
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowNotSupportedException("Cannot modify a read-only dictionary.");
        }
    }

    void IDictionary<TKey, TValue>.Add(TKey key, TValue value)
    {
        EnsureMutable();
        _inner.Add(key, value);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item)
    {
        EnsureMutable();
        ((ICollection<KeyValuePair<TKey, TValue>>)_inner).Add(item);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.Clear()
    {
        EnsureMutable();
        _inner.Clear();
    }

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item)
    {
        return _inner.Contains(item);
    }

    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
    {
        ((ICollection<KeyValuePair<TKey, TValue>>)_inner).CopyTo(array, arrayIndex);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_inner).GetEnumerator();
    }

    bool IDictionary<TKey, TValue>.Remove(TKey key)
    {
        throw new NotSupportedException("Cannot remove entries from a read-only dictionary.");
    }

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item)
    {
        throw new NotSupportedException("Cannot remove entries from a read-only dictionary.");
    }

    private static ReadOnlyValueDictionary<TKey, TValue> Copy(IEnumerable<KeyValuePair<TKey, TValue>> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of the specified array.
    /// </summary>
    public static explicit operator ReadOnlyValueDictionary<TKey, TValue>(KeyValuePair<TKey, TValue>[] value)
    {
        return Copy(value);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueDictionary<TKey, TValue>(ListCollection<KeyValuePair<TKey, TValue>> value)
    {
        return Copy(value);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of the specified collection.
    /// </summary>
    public static explicit operator ReadOnlyValueDictionary<TKey, TValue>(System.Collections.ObjectModel.Collection<KeyValuePair<TKey, TValue>> value)
    {
        return Copy(value);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> containing the entries of the specified dictionary.
    /// </summary>
    public static explicit operator ReadOnlyValueDictionary<TKey, TValue>(Dictionary<TKey, TValue> value)
    {
        return Copy(value);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates
}
