// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Collections.Memory;

// Adapted from https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/System/Collections/Generic/ArrayBuilder.cs
// and https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/System/Text/ValueStringBuilder.cs
// Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Holds the defaults that every <see cref="ArrayBuilder{T}"/> shares.
/// </summary>
public static class ArrayBuilder
{
    internal const int DefaultOwnedCapacity = 256;
    internal const int DefaultRentedCapacity = 1024;
    internal const string RefStructDiagnosticId = "AXIOTYPIC001";
}

/// <summary>
/// Supports the construction of arrays using stack-allocated, pooled and owned buffers.
/// Pass this struct by reference to avoid copying its buffer ownership state.
/// </summary>
[Experimental(ArrayBuilder.RefStructDiagnosticId,
    UrlFormat = "https://github.com/axiotypic/axiotypic-dotnet/blob/main/collections/src/Axiotypic.Collections/Memory/ArrayBuilder.cs")]
public ref struct ArrayBuilder<T>
{
    private T[]? _pooledBuffer;
    private T[]? _ownedBuffer;
    private Span<T> _buffer;
    private int _count;
    private bool _rentFromPool;

    /// <summary>
    /// Initializes a new <see cref="ArrayBuilder{T}"/> with the default owned capacity.
    /// </summary>
    public ArrayBuilder() : this(false) { }

    /// <summary>
    /// Initializes a new <see cref="ArrayBuilder{T}"/> with a default capacity, optionally renting
    /// the backing buffer from <see cref="ArrayPool{T}.Shared"/>.
    /// </summary>
    /// <param name="rentFromPool">Whether the buffer should be rented from the shared <see cref="ArrayPool{T}"/>.</param>
    public ArrayBuilder(bool rentFromPool)
        : this(rentFromPool ? ArrayBuilder.DefaultRentedCapacity : ArrayBuilder.DefaultOwnedCapacity, rentFromPool) { }

    /// <summary>
    /// Initializes the <see cref="ArrayBuilder{T}"/> with a specified capacity.
    /// </summary>
    /// <param name="capacity">The capacity of the array to allocate.</param>
    /// <param name="rentFromPool">Whether the buffer should be rented from the shared ArrayPool.</param>
    public ArrayBuilder(int capacity, bool rentFromPool = false)
    {
        Guard.IsGreaterThanOrEqualTo(capacity, 0);

        if (rentFromPool)
        {
            _buffer = _pooledBuffer = capacity == 0 ? [] : ArrayPool<T>.Shared.Rent(capacity);
        }
        else
        {
            _buffer = _ownedBuffer = capacity == 0 ? [] : new T[capacity];
        }

        _rentFromPool = rentFromPool;
    }

    /// <summary>
    /// Initializes the <see cref="ArrayBuilder{T}"/> with a specified initial buffer.
    /// </summary>
    /// <param name="initialBuffer">The initial buffer used to back the builder.</param>
    public ArrayBuilder(Span<T> initialBuffer) : this(initialBuffer, false) { }

    /// <summary>
    /// Initializes the <see cref="ArrayBuilder{T}"/> with a specified initial buffer.
    /// </summary>
    /// <param name="initialBuffer">The initial buffer used to back the builder.</param>
    /// <param name="rentFromPool">Whether new buffers should be rented from the shared ArrayPool.</param>
    public ArrayBuilder(Span<T> initialBuffer, bool rentFromPool)
    {
        _buffer = initialBuffer;
        _rentFromPool = rentFromPool;
    }

    /// <summary>
    /// Gets the number of items this instance can store without resizing.
    /// </summary>
    public readonly int Capacity => _buffer.Length;

    /// <summary>
    /// Gets the number of items currently stored in the builder.
    /// </summary>
    public readonly int Count => _count;

    /// <summary>
    /// Gets the item at a certain index in the array.
    /// </summary>
    /// <param name="index">The index into the array.</param>
    public readonly T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Guard.IsInRange(index, 0, _count);
            return _buffer[index];
        }
    }

    /// <summary>
    /// Indicates if a buffer has been allocated by the builder. This will be false
    /// if an initial buffer was provided and its capacity has not been exceeded.
    /// </summary>
    public readonly bool BufferAllocated => _ownedBuffer is not null || _pooledBuffer is not null;

    /// <summary>
    /// Adds an item to the backing array, resizing it if necessary.
    /// </summary>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        if (_count == Capacity)
        {
            EnsureCapacity(_count + 1);
        }

        UncheckedAdd(item);
    }

    /// <summary>
    /// Adds each item in <paramref name="items"/> to the backing array, resizing it as necessary.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        // Copy an array or a list at once. A subclass of List<T> can enumerate different items.
        if (items.GetType() == typeof(T[]))
        {
            AddSpan((T[])items);
        }
        else if (items.GetType() == typeof(List<T>))
        {
            AddSpan(CollectionsMarshal.AsSpan((List<T>)items));
        }
        else
        {
            foreach (var item in items)
            {
                Add(item);
            }
        }
    }

    private void AddSpan(ReadOnlySpan<T> items)
    {
        if (items.Length > Capacity - _count)
        {
            EnsureCapacity(checked(_count + items.Length));
        }

        items.CopyTo(_buffer[_count..]);
        _count += items.Length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UncheckedAdd(T item)
    {
        Debug.Assert(_count < Capacity);
        _buffer[_count++] = item;
    }

    private void EnsureCapacity(int minimum)
    {
        Debug.Assert(minimum > Capacity);

        var capacity = Capacity;
        var newCapacity = capacity == 0
            ? ArrayBuilder.DefaultOwnedCapacity
            : (int)Math.Min((uint)capacity * 2, (uint)Array.MaxLength);

        if ((uint)newCapacity < (uint)minimum)
        {
            newCapacity = minimum;
        }

        T[]? oldPooled = null;

        T[] newBuffer;
        if (_rentFromPool)
        {
            oldPooled = _pooledBuffer;
            newBuffer = _pooledBuffer = ArrayPool<T>.Shared.Rent(newCapacity);
        }
        else
        {
            newBuffer = _ownedBuffer = new T[newCapacity];
        }

        if (_count > 0)
        {
            _buffer[.._count].CopyTo(newBuffer);
        }

        _buffer = newBuffer;

        if (oldPooled is not null)
        {
            ArrayPool<T>.Shared.Return(oldPooled, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    /// <summary>
    /// Copies the contents of this builder to a new array.
    /// </summary>
    public readonly T[] ToArray() => Buffer.ToArray();

    /// <summary>
    /// If the buffer is owned (rather than rented from the pool), returns a <see cref="Memory{T}"/>
    /// over the owned array, otherwise returns a <see cref="Memory{T}"/> over a new array into which
    /// the items are copied.
    /// </summary>
    public readonly Memory<T> ToMemory()
    {
        return _ownedBuffer is null ? ToArray() : _ownedBuffer.AsMemory(0, _count);
    }

    /// <summary>
    /// If the buffer is owned (rather than rented from the pool), returns a <see cref="ReadOnlyMemory{T}"/>
    /// over the owned array, otherwise returns a <see cref="ReadOnlyMemory{T}"/> over a new array into which
    /// the items are copied.
    /// </summary>
    public readonly ReadOnlyMemory<T> ToReadOnlyMemory() => ToMemory();

    /// <summary>
    /// Gets a span over the <see cref="Count"/> items written so far.
    /// Use it only until the next resize or disposal, when pooled storage may be returned.
    /// </summary>
    public readonly ReadOnlySpan<T> Buffer => _buffer[.._count];

    /// <summary>
    /// Returns any pooled buffer to <see cref="ArrayPool{T}.Shared"/> and resets the builder.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        var toReturn = _pooledBuffer;
        this = default; // for safety, to avoid using pooled array if this instance is erroneously appended to again
        if (toReturn != null)
        {
            ArrayPool<T>.Shared.Return(toReturn, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }
}
