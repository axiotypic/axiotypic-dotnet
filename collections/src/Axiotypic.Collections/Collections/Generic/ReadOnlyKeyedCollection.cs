// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A read-only wrapper around a <see cref="KeyedCollection{TKey, TItem}"/> that exposes both index- and key-based lookup.
/// </summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TItem">The item type.</typeparam>
/// <remarks>
/// With <see cref="int"/> keys, <c>collection[0]</c> gets the first item and <c>collection[key: 0]</c> looks up the
/// key 0. <see cref="KeyedCollection{TKey, TItem}"/> uses the key for both.
/// </remarks>
public class ReadOnlyKeyedCollection<TKey, TItem> : IList<TItem>, IList, IReadOnlyList<TItem>
    where TKey : notnull
{
    private readonly KeyedCollection<TKey, TItem> _innerCollection;

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyKeyedCollection{TKey, TItem}"/> wrapping the specified keyed collection.
    /// </summary>
    public ReadOnlyKeyedCollection(KeyedCollection<TKey, TItem> collection)
    {
        _innerCollection = collection ?? throw new ArgumentNullException(nameof(collection));
    }

    /// <summary>
    /// Gets the item at the specified position. The setter always throws <see cref="NotSupportedException"/>.
    /// </summary>
    public TItem this[int index]
    {
        get => _innerCollection[index];
        set => throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// Gets the item with the specified key. The setter always throws <see cref="NotSupportedException"/>.
    /// </summary>
    public TItem this[TKey key]
    {
        get => _innerCollection[key];
        set => throw ReadOnlyGuard.Error();
    }

    void ICollection<TItem>.Add(TItem item)
    {
        throw ReadOnlyGuard.Error();
    }

    /// <inheritdoc/>
    public bool Contains(TItem item)
    {
        return _innerCollection.Contains(item);
    }

    void ICollection<TItem>.CopyTo(TItem[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        _innerCollection.CopyTo(array, arrayIndex);
    }

    /// <summary>
    /// Gets a value indicating whether the collection has a fixed size. Always <see langword="true"/>.
    /// </summary>
    public bool IsFixedSize => true;

    /// <summary>
    /// Gets a value indicating whether the collection is read-only. Always <see langword="true"/>.
    /// </summary>
    public bool IsReadOnly => true;

    bool ICollection<TItem>.Remove(TItem item)
    {
        throw ReadOnlyGuard.Error();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc/>
    public IEnumerator<TItem> GetEnumerator()
    {
        return _innerCollection.GetEnumerator();
    }

    /// <inheritdoc/>
    public int Count => _innerCollection.Count;

    /// <summary>
    /// Gets a value indicating whether access to the underlying collection is synchronized (thread-safe).
    /// </summary>
    public bool IsSynchronized => ((ICollection)_innerCollection).IsSynchronized;

    /// <summary>
    /// Gets an object that can be used to synchronize access to the underlying collection.
    /// </summary>
    /// <remarks>
    /// This is the wrapped collection's synchronization object, which may be its backing list.
    /// Use it only for locking. Direct list changes bypass the key index.
    /// </remarks>
    public object SyncRoot => ((ICollection)_innerCollection).SyncRoot;

    object? IList.this[int index]
    {
        get => this[index];
        set => throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// Determines whether the underlying keyed collection contains an item with the specified key.
    /// </summary>
    public bool Contains(TKey key)
    {
        return _innerCollection.Contains(key);
    }

    /// <inheritdoc/>
    public int IndexOf(TItem item)
    {
        return _innerCollection.IndexOf(item);
    }

    /// <summary>
    /// Always throws <see cref="NotSupportedException"/> because this view is read-only.
    /// </summary>
    public void Clear()
    {
        throw ReadOnlyGuard.Error();
    }

    void IList<TItem>.Insert(int index, TItem item)
    {
        throw ReadOnlyGuard.Error();
    }

    void IList<TItem>.RemoveAt(int index)
    {
        throw ReadOnlyGuard.Error();
    }

    int IList.Add(object? value)
    {
        throw ReadOnlyGuard.Error();
    }

    bool IList.Contains(object? value) => ((IList)_innerCollection).Contains(value);

    int IList.IndexOf(object? value) => ((IList)_innerCollection).IndexOf(value);

    void IList.Insert(int index, object? value)
    {
        throw ReadOnlyGuard.Error();
    }

    void IList.Remove(object? value)
    {
        throw ReadOnlyGuard.Error();
    }

    void IList.RemoveAt(int index)
    {
        throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// Copies the elements of the underlying keyed collection to <paramref name="array"/>, starting at <paramref name="index"/>.
    /// </summary>
    protected virtual void CopyTo(Array array, int index)
    {
        CopyDestination.Validate(array, index);
        ((ICollection)_innerCollection).CopyTo(array, index);
    }

    void ICollection.CopyTo(Array array, int index)
    {
        CopyTo(array, index);
    }
}
