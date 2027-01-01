// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.InteropServices;
using Axiotypic.Collections.Memory;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A list-backed collection that exposes mutation, search, sort and slicing helpers and that
/// implements <see cref="IList{T}"/>, <see cref="IReadOnlyList{T}"/> and <see cref="IList"/>.
/// </summary>
/// <typeparam name="T">The type of element stored in the collection.</typeparam>
public class ListCollection<T> : IList<T>, IReadOnlyList<T>, IList
{
    /// <summary>
    /// An empty <see cref="ListCollection{T}"/> that every caller shares and that rejects changes.
    /// </summary>
    public static readonly ListCollection<T> Empty = new([], isReadOnly: true);

    private readonly List<T> _items;
    private readonly bool _isReadOnly;

    /// <summary>
    /// Initializes a new, empty <see cref="ListCollection{T}"/>.
    /// </summary>
    public ListCollection()
    {
        _items = [];
    }

    /// <summary>
    /// Initializes a new, empty <see cref="ListCollection{T}"/> with room for the specified number of items.
    /// </summary>
    /// <param name="capacity">
    /// The number of items that the list can hold before it must grow. <see cref="Count"/> starts at zero.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is negative.</exception>
    public ListCollection(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _items = new(capacity);
    }

    /// <summary>
    /// Initializes a new <see cref="ListCollection{T}"/> containing the elements copied from the specified sequence.
    /// </summary>
    /// <param name="collection">The sequence whose elements are copied to the new collection.</param>
    public ListCollection(IEnumerable<T> collection)
    {
        _items = new(collection);
    }

    /// <summary>
    /// Initializes a new <see cref="ListCollection{T}"/> that wraps the specified <see cref="List{T}"/> as its backing store.
    /// </summary>
    /// <remarks>
    /// The new collection and <paramref name="collection"/> share their items, so a change to either shows in both.
    /// To copy the items, cast the argument to <see cref="IEnumerable{T}"/>.
    /// </remarks>
    /// <param name="collection">The list to wrap.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is null.</exception>
#pragma warning disable CA1002 // The point of this member is to take over a list without a copy.
    protected ListCollection(List<T> collection)
#pragma warning restore CA1002
        : this(collection, isReadOnly: false)
    {
    }

    private protected ListCollection(List<T> collection, bool isReadOnly)
    {
        ArgumentNullException.ThrowIfNull(collection);
        _items = collection;
        _isReadOnly = isReadOnly;
    }

    /// <inheritdoc/>
    public T this[int index]
    {
        get => _items[index];
        set
        {
            ReadOnlyGuard.ThrowIf(_isReadOnly);
            _items[index] = value;
        }
    }

    /// <inheritdoc/>
    public int Count => _items.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => _isReadOnly;

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.

    bool IList.IsFixedSize => _isReadOnly;

    bool ICollection.IsSynchronized => ((ICollection)_items).IsSynchronized;

#pragma warning restore CA1033

    /// <summary>
    /// Gets the object to use in a <c>lock</c> statement to synchronize access to the collection.
    /// </summary>
    public object SyncRoot => this;

    object? IList.this[int index]
    {
        get => this[index];
        set
        {
            ReadOnlyGuard.ThrowIf(_isReadOnly);
            ((IList)_items)[index] = value;
        }
    }

    /// <inheritdoc/>
    public void Add(T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Add(item);
    }

    /// <summary>
    /// Adds the elements of the specified sequence to the end of the collection.
    /// </summary>
    /// <remarks>The sequence can read from this collection. A query runs before the list changes.</remarks>
    /// <param name="collection">The sequence whose elements should be added.</param>
    public void AddRange(IEnumerable<T> collection)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        ArgumentNullException.ThrowIfNull(collection);

        if (collection is ICollection<T>)
        {
            _items.AddRange(collection);
        }
        else
        {
            InsertQuery(Count, collection);
        }
    }

    /// <summary>
    /// Makes a shallow copy of the current items, just like <see cref="CreateSnapshot"/>.
    /// </summary>
    public ReadOnlyListCollection<T> AsReadOnly()
    {
        return CreateSnapshot();
    }

    /// <summary>
    /// Makes a shallow copy of the current items. Changes to the list leave the snapshot intact.
    /// Items of reference types are shared.
    /// </summary>
    public ReadOnlyListCollection<T> CreateSnapshot()
    {
        return ReadOnlyListCollection.Create(AsSpan());
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlySpan{T}"/> over the underlying storage of the collection.
    /// Do not add or remove items while using this span.
    /// </summary>
    public ReadOnlySpan<T> AsSpan()
    {
        return CollectionsMarshal.AsSpan(_items);
    }

    /// <summary>
    /// Searches the entire sorted collection for the specified item using the default comparer.
    /// </summary>
    /// <param name="item">The item to locate.</param>
    /// <returns>The index of a match or the bitwise complement of the insertion index, which can be the end of the search range.</returns>
    public int BinarySearch(T item)
    {
        return BinarySearch(0, Count, item, null);
    }

    /// <summary>
    /// Searches the entire sorted collection for the specified item using the specified comparer.
    /// </summary>
    /// <param name="item">The item to locate.</param>
    /// <param name="comparer">The comparer to use, or <see langword="null"/> for the default.</param>
    /// <returns>The index of a match or the bitwise complement of the insertion index, which can be the end of the search range.</returns>
    public int BinarySearch(T item, IComparer<T>? comparer)
    {
        return BinarySearch(0, Count, item, comparer);
    }

    /// <summary>
    /// Searches a range of the sorted collection for the specified item using the specified comparer.
    /// </summary>
    /// <param name="index">The starting index of the range to search.</param>
    /// <param name="count">The length of the range to search.</param>
    /// <param name="item">The item to locate.</param>
    /// <param name="comparer">The comparer to use, or <see langword="null"/> for the default.</param>
    /// <returns>The index of a match or the bitwise complement of the insertion index, which can be the end of the search range.</returns>
    public int BinarySearch(int index, int count, T item, IComparer<T>? comparer)
    {
        return _items.BinarySearch(index, count, item, comparer);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Clear();
    }

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _items.Contains(item);
    }

    /// <summary>
    /// Determines whether the collection contains an element equal to <paramref name="item"/> using the specified comparer.
    /// </summary>
    /// <param name="item">The item to locate.</param>
    /// <param name="comparer">The comparer to use, or <see langword="null"/> for the default.</param>
    public bool Contains(T item, IEqualityComparer<T>? comparer)
    {
        return _items.Contains(item, comparer);
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        _items.CopyTo(array, arrayIndex);
    }

    /// <summary>
    /// Ensures that the capacity of the underlying list is at least <paramref name="capacity"/>.
    /// </summary>
    /// <param name="capacity">The minimum required capacity.</param>
    /// <returns>The new capacity of the underlying list.</returns>
    public int EnsureCapacity(int capacity)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return _items.EnsureCapacity(capacity);
    }

    /// <summary>
    /// Returns the first element that matches the specified predicate, or the default value of <typeparamref name="T"/> if no match is found.
    /// </summary>
    public T? Find(Predicate<T> match)
    {
        return _items.Find(match);
    }

    /// <summary>
    /// Returns the zero-based index of the first element that matches the specified predicate, or -1 if no match is found.
    /// </summary>
    public int FindIndex(Predicate<T> match)
    {
        return _items.FindIndex(match);
    }

    /// <summary>
    /// Returns the zero-based index of the first matching element starting at <paramref name="startIndex"/>, or -1 if no match is found.
    /// </summary>
    public int FindIndex(int startIndex, Predicate<T> match)
    {
        return _items.FindIndex(startIndex, match);
    }

    /// <summary>
    /// Returns the zero-based index of the first matching element within the specified range, or -1 if no match is found.
    /// </summary>
    public int FindIndex(int startIndex, int count, Predicate<T> match)
    {
        return _items.FindIndex(startIndex, count, match);
    }

    /// <summary>
    /// Returns the zero-based index of the last element that matches the specified predicate, or -1 if no match is found.
    /// </summary>
    public int FindLastIndex(Predicate<T> match)
    {
        return _items.FindLastIndex(match);
    }

    /// <summary>
    /// Returns the zero-based index of the last matching element at or before <paramref name="startIndex"/>, or -1 if no match is found.
    /// </summary>
    public int FindLastIndex(int startIndex, Predicate<T> match)
    {
        return _items.FindLastIndex(startIndex, match);
    }

    /// <summary>
    /// Returns the zero-based index of the last matching element within the specified range, or -1 if no match is found.
    /// </summary>
    public int FindLastIndex(int startIndex, int count, Predicate<T> match)
    {
        return _items.FindLastIndex(startIndex, count, match);
    }

    /// <summary>
    /// Returns a new <see cref="ListCollection{T}"/> containing all elements that match the specified predicate.
    /// </summary>
    public ListCollection<T> FindAll(Predicate<T> match)
    {
        // The new collection wraps this list. A collection expression would copy it.
        return new(_items.FindAll(match));
    }

    /// <summary>
    /// Performs the specified action on each element of the collection.
    /// </summary>
    public void ForEach(Action<T> action)
    {
        _items.ForEach(action);
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    /// <inheritdoc/>
    public int IndexOf(T item)
    {
        return _items.IndexOf(item);
    }

    /// <summary>
    /// Returns the zero-based index of the first occurrence of <paramref name="item"/> starting at <paramref name="index"/>, or -1 if not found.
    /// </summary>
    public int IndexOf(T item, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return _items.IndexOf(item, index);
    }

    /// <inheritdoc/>
    public void Insert(int index, T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Insert(index, item);
    }

    /// <summary>
    /// Inserts the elements of the specified sequence into the collection at <paramref name="index"/>.
    /// </summary>
    /// <remarks>The sequence can read from this collection. A query runs before the list changes.</remarks>
    public void InsertRange(int index, IEnumerable<T> collection)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);

        // List<T> handles self-insertion. A view could read from the gap that InsertRange opens.
        var source = collection switch
        {
            T[] => collection,
            List<T> list when list.GetType() == typeof(List<T>) => list,
            ListCollection<T> list when list.GetType() == typeof(ListCollection<T>) || list is ValueCollection<T> => list._items,
            ReadOnlyListCollection<T> list when list.GetType() == typeof(ReadOnlyListCollection<T>) => list._items,
            ReadOnlyValueCollection<T> list when list.GetType() == typeof(ReadOnlyValueCollection<T>) => list._items,
            ICollection<T> when index == Count => collection,
            _ => null,
        };

        if (source is not null)
        {
            _items.InsertRange(index, source);
        }
        else if (collection is ICollection<T> view)
        {
            InsertView(index, view);
        }
        else
        {
            InsertQuery(index, collection);
        }
    }

    private void InsertView(int index, ICollection<T> collection)
    {
        // AddRange copies a counted source past the last item before it updates Count.
        // This keeps the original items visible and never passes a rented array to a caller's CopyTo.
        var count = Count;
        _items.AddRange(collection);
        if (Count == count)
        {
            return;
        }

        // Swap the old tail and the appended items. Save only the shorter of the two.
        var items = CollectionsMarshal.AsSpan(_items)[index..];
        var tail = items[..(count - index)];
        var added = items[tail.Length..];
#pragma warning disable AXIOTYPIC001 // Only this scope owns the builder and its rented buffer.
        using var buffer = new ArrayBuilder<T>(Math.Min(tail.Length, added.Length), rentFromPool: true);
#pragma warning restore AXIOTYPIC001
        if (tail.Length < added.Length)
        {
            buffer.AddSpan(tail);
            added.CopyTo(items);
            buffer.Buffer.CopyTo(items[added.Length..]);
        }
        else
        {
            buffer.AddSpan(added);
            tail.CopyTo(items[added.Length..]);
            buffer.Buffer.CopyTo(items);
        }
    }

    private void InsertQuery(int index, IEnumerable<T> collection)
    {
        // An iterator can read from this list or throw partway through. Finish it before making room.
#pragma warning disable AXIOTYPIC001 // Only this scope owns the builder and its rented buffers.
        using var builder = new ArrayBuilder<T>(capacity: 0, rentFromPool: true);
#pragma warning restore AXIOTYPIC001
        builder.AddRange(collection);
        _items.InsertRange(index, builder.Buffer);
    }

    /// <summary>
    /// Returns the zero-based index of the last occurrence of <paramref name="item"/>, or -1 if not found.
    /// </summary>
    public int LastIndexOf(T item)
    {
        return _items.LastIndexOf(item);
    }

    /// <summary>
    /// Returns the zero-based index of the last occurrence of <paramref name="item"/> at or before <paramref name="index"/>, or -1 if not found.
    /// </summary>
    public int LastIndexOf(T item, int index)
    {
        return _items.LastIndexOf(item, index);
    }

    /// <summary>
    /// Returns the zero-based index of the last occurrence of <paramref name="item"/> within the specified range, or -1 if not found.
    /// </summary>
    public int LastIndexOf(T item, int index, int count)
    {
        return _items.LastIndexOf(item, index, count);
    }

    /// <inheritdoc/>
    public bool Remove(T item)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return _items.Remove(item);
    }

    /// <summary>
    /// Removes all elements that match the specified predicate.
    /// </summary>
    /// <returns>The number of elements removed.</returns>
    public int RemoveAll(Predicate<T> match)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return _items.RemoveAll(match);
    }

    /// <inheritdoc/>
    public void RemoveAt(int index)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.RemoveAt(index);
    }

    /// <summary>
    /// Removes a range of elements from the collection.
    /// </summary>
    /// <param name="index">The zero-based starting index of the range.</param>
    /// <param name="count">The number of elements to remove.</param>
    public void RemoveRange(int index, int count)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.RemoveRange(index, count);
    }

    /// <summary>
    /// Reverses the order of the elements in the entire collection.
    /// </summary>
    public void Reverse()
    {
        Reverse(0, Count);
    }

    /// <summary>
    /// Reverses the order of the elements in the specified range of the collection.
    /// </summary>
    public void Reverse(int index, int count)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Reverse(index, count);
    }

    /// <summary>
    /// Returns a new <see cref="ListCollection{T}"/> containing the specified range of elements.
    /// </summary>
    /// <param name="start">The zero-based starting index of the range.</param>
    /// <param name="length">The number of elements in the range.</param>
    public ListCollection<T> Slice(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        // The new collection wraps this list. A collection expression would copy it.
        return new(_items.GetRange(start, length));
    }

    /// <summary>
    /// Sorts the elements of the entire collection using the default comparer.
    /// </summary>
    public void Sort()
    {
        Sort(0, Count, null);
    }

    /// <summary>
    /// Sorts the elements of the entire collection using the specified comparer.
    /// </summary>
    public void Sort(IComparer<T>? comparer)
    {
        Sort(0, Count, comparer);
    }

    /// <summary>
    /// Sorts the elements within the specified range using the specified comparer.
    /// </summary>
    public void Sort(int index, int count, IComparer<T>? comparer)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Sort(index, count, comparer);
    }

    /// <summary>
    /// Sorts the elements of the entire collection using the specified <see cref="Comparison{T}"/>.
    /// </summary>
    public void Sort(Comparison<T> comparison)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        _items.Sort(comparison);
    }

    /// <summary>
    /// Returns a new array containing all elements of the collection.
    /// </summary>
    public T[] ToArray()
    {
        return [.. _items];
    }

    /// <summary>
    /// Returns a string representation of the collection produced by <see cref="CollectionWriter"/>.
    /// </summary>
    public override string ToString()
    {
        return CollectionWriter.WriteToString(this);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    int IList.Add(object? value)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        return ((IList)_items).Add(value);
    }

    bool IList.Contains(object? value) => ((IList)_items).Contains(value);

    int IList.IndexOf(object? value) => ((IList)_items).IndexOf(value);

    void IList.Insert(int index, object? value)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        ((IList)_items).Insert(index, value);
    }

    void IList.Remove(object? value)
    {
        ReadOnlyGuard.ThrowIf(_isReadOnly);
        ((IList)_items).Remove(value);
    }

    void ICollection.CopyTo(Array array, int index)
    {
        CopyDestination.Validate(array, index);
        ((ICollection)_items).CopyTo(array, index);
    }
}
