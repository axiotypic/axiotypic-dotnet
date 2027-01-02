// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A read-only live view over a <see cref="KeyedCollection{TKey, TItem}"/> that exposes both positional and keyed
/// lookup.
/// </summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TItem">The item type.</typeparam>
/// <remarks>
/// <see cref="Contains"/> checks item membership, whereas <see cref="ContainsKey"/> and <see cref="TryGetValue"/>
/// look up by key.
/// <para>
/// With <see cref="int"/> keys, <c>view[0]</c> and <c>view[index: 0]</c> read the first position, while
/// <c>view[key: 0]</c> looks up key 0. <see cref="KeyedCollection{TKey, TItem}"/> uses the key for <c>[0]</c>.
/// </para>
/// <para>
/// The public surface exposes no write operations. Mutation members required by <see cref="IList{T}"/>,
/// <see cref="ICollection{T}"/> and <see cref="IList"/> are implemented explicitly and throw
/// <see cref="NotSupportedException"/> without changing the wrapped collection.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// using System.Collections.ObjectModel;
/// using Axiotypic.Collections.Generic;
///
/// var source = new Numbers { 77, 0 };
/// var view = new ReadOnlyKeyedCollection&lt;int, int&gt;(source);
/// int first = view[index: 0]; // 77
/// int byKey = view[key: 0];   // 0
/// bool hasKey = view.ContainsKey(0); // true
/// bool found = view.TryGetValue(0, out int item); // true, item == 0
///
/// sealed class Numbers : KeyedCollection&lt;int, int&gt;
/// {
///     protected override int GetKeyForItem(int item) =&gt; item;
/// }
/// </code>
/// <code language="fsharp">
/// open System.Collections.ObjectModel
/// open Axiotypic.Collections.Generic
///
/// type Numbers() =
///     inherit KeyedCollection&lt;int, int&gt;()
///     override _.GetKeyForItem item = item
///
/// let source = Numbers()
/// source.Add 77
/// source.Add 0
/// let view = ReadOnlyKeyedCollection&lt;int, int&gt;(source)
/// let first = view.Item(index = 0) // 77
/// let byKey = view.Item(key = 0)   // 0
/// let hasKey = view.ContainsKey 0  // true
/// let found, item = view.TryGetValue 0 // true, 0
/// </code>
/// </example>
public class ReadOnlyKeyedCollection<TKey, TItem> : IList<TItem>, IList, IReadOnlyList<TItem>
    where TKey : notnull
{
    private readonly KeyedCollection<TKey, TItem> _innerCollection;

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyKeyedCollection{TKey, TItem}"/> wrapping the specified keyed collection.
    /// </summary>
    /// <remarks>The view reflects later changes made through <paramref name="collection"/>.</remarks>
    public ReadOnlyKeyedCollection(KeyedCollection<TKey, TItem> collection)
    {
        _innerCollection = collection ?? throw new ArgumentNullException(nameof(collection));
    }

    /// <summary>
    /// Gets the item at the specified zero-based position.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="TKey"/> is <see cref="int"/>, <c>view[0]</c> and <c>view[index: 0]</c> read by
    /// position. Use <c>view[key: 0]</c> or <see cref="TryGetValue"/> to look up by key.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is less than zero or greater than or equal to <see cref="Count"/>.
    /// </exception>
    public TItem this[int index] => _innerCollection[index];

    /// <summary>
    /// Gets the item with the specified key.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="TKey"/> is <see cref="int"/>, pass the argument by name (<c>view[key: 0]</c> in C# or
    /// <c>view.Item(key = 0)</c> in F#) or call <see cref="TryGetValue"/> so the call does not select positional
    /// indexing.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No item in the collection has <paramref name="key"/>.</exception>
    public TItem this[TKey key] => _innerCollection[key];

    TItem IList<TItem>.this[int index]
    {
        get => this[index];
        set => throw ReadOnlyGuard.Error();
    }

    void ICollection<TItem>.Add(TItem item)
    {
        throw ReadOnlyGuard.Error();
    }

    void ICollection<TItem>.Clear()
    {
        throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// Determines whether the collection contains the specified item.
    /// </summary>
    /// <remarks>
    /// This checks item membership in the wrapped collection. To look up by key, use <see cref="ContainsKey"/> or
    /// <see cref="TryGetValue"/>.
    /// </remarks>
    public bool Contains(TItem item)
    {
        return _innerCollection.Contains(item);
    }

    /// <summary>
    /// Determines whether the collection contains an item with the specified key.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public bool ContainsKey(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _innerCollection.Contains(key);
    }

    /// <summary>
    /// Attempts to get the item with the specified key.
    /// </summary>
    /// <param name="key">The key of the item to get.</param>
    /// <param name="item">
    /// When this method returns <see langword="true"/>, the item with the specified key; otherwise, the default value
    /// for <typeparamref name="TItem"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the collection contains an item with <paramref name="key"/>; otherwise,
    /// <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TItem item)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _innerCollection.TryGetValue(key, out item);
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

    /// <inheritdoc/>
    public int IndexOf(TItem item)
    {
        return _innerCollection.IndexOf(item);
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

    void IList.Clear()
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
