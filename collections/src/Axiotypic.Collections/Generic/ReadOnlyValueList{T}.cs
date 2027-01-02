// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A read-only list with an order and an index. Two lists are equal when their items match in order.
/// </summary>
/// <typeparam name="T">The type of element stored in the collection.</typeparam>
/// <remarks>
/// All interface members that would change the collection throw <see cref="NotSupportedException"/>.
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// A derived class cannot override this equality. To compare by another rule, use an <see cref="IEqualityComparer{T}"/>.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// </remarks>
[CollectionBuilder(typeof(ReadOnlyValueList), nameof(ReadOnlyValueList.Create))]
[JsonConverter(typeof(JsonReadOnlyValueListConverter<>))]
[SuppressMessage("Naming", "CA1710:Identifiers should have correct suffix",
    Justification = "A general list, not a collection of one kind of item. List says that the items have an order and an index.")]
public class ReadOnlyValueList<T>
    : IReadOnlyList<T>,
      ICollection<T>,
      IList,
      IEquatable<ReadOnlyValueList<T>>
{
    /// <summary>
    /// An empty <see cref="ReadOnlyValueList{T}"/> that every caller shares and that rejects changes.
    /// </summary>
    // The collection expression [] would call the builder, which returns this field.
    public static readonly ReadOnlyValueList<T> Empty = new();

    internal readonly List<T> _items;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyValueList{T}"/>.
    /// </summary>
    public ReadOnlyValueList()
    {
        _items = [];
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyValueList{T}"/> containing the elements of <paramref name="list"/>.
    /// </summary>
    public ReadOnlyValueList(IEnumerable<T> list)
    {
        ArgumentNullException.ThrowIfNull(list);
        _items = ListCopy.Create(list);
    }

    /// <summary>
    /// Takes ownership of the list without copying it.
    /// </summary>
    internal ReadOnlyValueList(List<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items;
    }

    /// <summary>
    /// Initializes a derived collection that takes over the specified list or copies it.
    /// </summary>
    /// <remarks>
    /// After <see cref="CollectionOwnership.Transfer"/>, do not use <paramref name="items"/> again. A later change to
    /// it would also change this collection and its hash code.
    /// </remarks>
    /// <param name="items">The list that holds the items.</param>
    /// <param name="ownership">Whether to copy the items or to store them in <paramref name="items"/> itself.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ownership"/> is not a defined value.</exception>
#pragma warning disable CA1002 // The point of this member is to take over a list without a copy.
    protected ReadOnlyValueList(List<T> items, CollectionOwnership ownership)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = ownership switch
        {
            CollectionOwnership.Copy => CopyItems(items),
            CollectionOwnership.Transfer => items,
            _ => throw new ArgumentOutOfRangeException(nameof(ownership), ownership, null),
        };
    }
#pragma warning restore CA1002

    private static List<T> CopyItems(List<T> items)
    {
        if (items.GetType() == typeof(List<T>))
        {
            return [.. items];
        }

        // The List<T> constructor passes its new array to CopyTo. A subclass could keep that array and change the copy.
        // It can also enumerate different items.
        List<T> copy = [];
        foreach (var item in (IEnumerable<T>)items)
        {
            copy.Add(item);
        }

        return copy;
    }

    /// <inheritdoc/>
    public int Count => _items.Count;

    /// <inheritdoc/>
    public T this[int index] => _items[index];

    /// <summary>
    /// Returns the zero-based index of the first occurrence of <paramref name="item"/>, or -1 if not found.
    /// </summary>
    public int IndexOf(T item)
    {
        return _items.IndexOf(item);
    }

#pragma warning disable CA1033 // A derived class can cast itself to the interface, as other callers do.

    bool ICollection<T>.IsReadOnly => true;

    bool IList.IsFixedSize => true;

    bool IList.IsReadOnly => true;

    bool ICollection.IsSynchronized => ((IList)_items).IsSynchronized;

    object ICollection.SyncRoot => this;

    object? IList.this[int index]
    {
        get => this[index];
        set => throw ReadOnlyGuard.Error();
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlySpan{T}"/> over the underlying storage of the collection.
    /// </summary>
    public ReadOnlySpan<T> AsSpan()
    {
        return CollectionsMarshal.AsSpan(_items);
    }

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

#pragma warning restore CA1033

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _items.Contains(item);
    }

    /// <inheritdoc/>
    public void CopyTo(T[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        _items.CopyTo(array, arrayIndex);
    }

    /// <inheritdoc/>
    public bool Equals(ReadOnlyValueList<T>? other)
    {
        return ReferenceEquals(this, other) || (other is not null && ReadOnlyValueList.ContentEquals(AsSpan(), other.AsSpan()));
    }

    /// <inheritdoc/>
    public sealed override bool Equals(object? obj)
    {
        return Equals(obj as ReadOnlyValueList<T>);
    }

    /// <summary>
    /// Indicates whether the two collections contain the same sequence of elements.
    /// </summary>
    public static bool operator ==(ReadOnlyValueList<T>? left, ReadOnlyValueList<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two collections do not contain the same sequence of elements.
    /// </summary>
    public static bool operator !=(ReadOnlyValueList<T>? left, ReadOnlyValueList<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public sealed override int GetHashCode()
    {
        return ReadOnlyValueList.ContentHashCode(AsSpan());
    }

    /// <summary>
    /// Returns an enumerator that iterates through the collection.
    /// </summary>
    public Enumerator GetEnumerator()
    {
        return new(this);
    }

    /// <summary>
    /// Returns a string representation of the collection produced by <see cref="CollectionWriter"/>.
    /// </summary>
    public override string ToString()
    {
        return CollectionWriter.WriteToString(this);
    }

    IEnumerator<T> IEnumerable<T>.GetEnumerator()
    {
        return GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    int IList.Add(object? value)
    {
        throw ReadOnlyGuard.Error();
    }

    void IList.Clear()
    {
        throw ReadOnlyGuard.Error();
    }

    bool IList.Contains(object? value) => ((IList)_items).Contains(value);

    int IList.IndexOf(object? value) => ((IList)_items).IndexOf(value);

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

    void ICollection.CopyTo(Array array, int index)
    {
        CopyDestination.Validate(array, index);
        ((IList)_items).CopyTo(array, index);
    }

    /// <summary>
    /// An enumerator over a <see cref="ReadOnlyValueList{T}"/>.
    /// </summary>
    public struct Enumerator : IEnumerator<T>
    {
        private List<T>.Enumerator _inner;

        /// <summary>
        /// Initializes a new enumerator that iterates the specified collection.
        /// </summary>
        public Enumerator(ReadOnlyValueList<T> collection)
        {
            ArgumentNullException.ThrowIfNull(collection);
            _inner = collection._items.GetEnumerator();
        }

        /// <inheritdoc/>
        public bool MoveNext()
        {
            return _inner.MoveNext();
        }

        void IEnumerator.Reset()
        {
            throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public T Current => _inner.Current;

        object? IEnumerator.Current
        {
            get
            {
                // Only the non-generic getter checks the position. Call it without boxing the enumerator.
                return GetCurrent(ref _inner);

                static object? GetCurrent<TEnumerator>(ref TEnumerator enumerator) where TEnumerator : struct, IEnumerator
                    => enumerator.Current;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _inner.Dispose();
        }
    }
}
