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
/// Builds an array in a caller's span, an owned array or an array rented from the shared pool.
/// </summary>
/// <remarks>
/// <para>
/// Pass the builder with <c>ref</c> and dispose it once. A copy can return the same rented array twice. C# makes a copy
/// when you call a method that changes the builder through an <c>in</c> or <c>ref readonly</c> parameter.
/// The builder clears arrays that contain references before it returns them. It does not erase other data.
/// </para>
/// <para>
/// <see cref="WrittenSpan"/> borrows the builder's storage. <see cref="ToArray"/>, <see cref="ToMemory"/> and
/// <see cref="ToReadOnlyMemory"/> copy the items. <see cref="DrainToMemory"/> hands them over and empties the builder.
/// These rules are the same for every kind of storage. No member returns memory over a rented array.
/// </para>
/// </remarks>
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
    /// <param name="capacity">The initial capacity. The pool may provide a larger array.</param>
    /// <param name="rentFromPool">Whether the buffer should be rented from the shared ArrayPool.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is negative.</exception>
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
    /// Gets a written item by its zero-based index.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or at least <see cref="Count"/>.</exception>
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
    /// Adds an item to the backing array, resizing it if necessary.
    /// </summary>
    /// <param name="item">The item to add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        if (_count == Capacity)
        {
            ReturnToPool(Grow(checked(_count + 1)));
        }

        UncheckedAdd(item);
    }

    /// <summary>
    /// Adds each item in <paramref name="items"/> to the backing array, resizing it as necessary.
    /// </summary>
    /// <remarks>If enumeration throws, the builder keeps the items already added.</remarks>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="items"/> is null.</exception>
    // ArraySegment<T> is a sequence and also converts to a span. Prefer the span, so that the call is not ambiguous.
    [OverloadResolutionPriority(-1)]
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        // Copy an array or a list at once. A subclass of List<T> can enumerate different items.
        if (items.GetType() == typeof(T[]))
        {
            AddRange(new ReadOnlySpan<T>((T[])items));
        }
        else if (items.GetType() == typeof(List<T>))
        {
            AddRange(CollectionsMarshal.AsSpan((List<T>)items));
        }
        else
        {
            foreach (var item in items)
            {
                Add(item);
            }
        }
    }

    /// <summary>
    /// Copies every item in <paramref name="items"/> to the backing array, resizing it at most once.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public void AddRange(T[] items)
    {
        // Without this overload, C# would convert a null array to an empty span and add nothing.
        ArgumentNullException.ThrowIfNull(items);
        AddRange(new ReadOnlySpan<T>(items));
    }

    /// <summary>
    /// Copies every item in an array of a more derived type, resizing the backing array at most once.
    /// </summary>
    /// <typeparam name="TItem">The type of the items, such as <see cref="string"/> for a builder of objects.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public void AddRange<TItem>(TItem[] items) where TItem : class?, T
    {
        // C# prefers the span to T[] for such an array, so this overload also keeps the check for null.
        ArgumentNullException.ThrowIfNull(items);
        AddRange(new ReadOnlySpan<T>(items));
    }

    /// <summary>
    /// Copies every item in <paramref name="items"/> to the backing array, resizing it at most once.
    /// </summary>
    /// <remarks>
    /// The items can overlap the builder's own storage, as <see cref="WrittenSpan"/> does. The builder adds the values
    /// that they had before the call.
    /// </remarks>
    public void AddRange(scoped ReadOnlySpan<T> items)
    {
        // The items can lie in the array that growth replaces. Return it only after copying them, because the pool
        // can clear it or lend it to another thread.
        var replaced = items.Length > Capacity - _count ? Grow(checked(_count + items.Length)) : null;
        items.CopyTo(_buffer[_count..]);
        _count += items.Length;
        ReturnToPool(replaced);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UncheckedAdd(T item)
    {
        Debug.Assert(_count < Capacity);
        _buffer[_count++] = item;
    }

    // Moves the items to a larger array. Returns the rented array that it replaced, if any, for the caller to return.
    private T[]? Grow(int minimum)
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

        var replaced = _pooledBuffer;
        T[] newBuffer;
        if (_rentFromPool)
        {
            newBuffer = _pooledBuffer = ArrayPool<T>.Shared.Rent(newCapacity);
        }
        else
        {
            newBuffer = _ownedBuffer = new T[newCapacity];
        }

        WrittenSpan.CopyTo(newBuffer);
        _buffer = newBuffer;
        return replaced;
    }

    /// <summary>
    /// Gets a span over the <see cref="Count"/> items written so far, without copying them.
    /// </summary>
    /// <remarks>
    /// Use the span only until the builder next grows, drains or is disposed. After that, another caller can rent the
    /// array that it refers to.
    /// </remarks>
    public readonly ReadOnlySpan<T> WrittenSpan => _buffer[.._count];

    /// <summary>
    /// Copies the written items to a new array. Later changes to the array or the builder do not affect each other.
    /// </summary>
    public readonly T[] ToArray() => WrittenSpan.ToArray();

    /// <summary>
    /// Copies the written items to new memory, as <see cref="ToArray"/> does, whatever storage the builder uses.
    /// </summary>
    /// <remarks>To avoid the copy when you no longer need the builder, use <see cref="DrainToMemory"/>.</remarks>
    public readonly Memory<T> ToMemory() => ToArray();

    /// <summary>
    /// Copies the written items to new read-only memory, as <see cref="ToArray"/> does, whatever storage the builder uses.
    /// </summary>
    /// <remarks>To avoid the copy when you no longer need the builder, use <see cref="DrainToMemory"/>.</remarks>
    public readonly ReadOnlyMemory<T> ToReadOnlyMemory() => ToArray();

    /// <summary>
    /// Hands the written items to the caller and empties the builder.
    /// </summary>
    /// <returns>Memory that the builder no longer uses. It stays valid after the builder is disposed.</returns>
    /// <remarks>
    /// An array that the builder allocated changes hands without a copy, and can be longer than the result. Items in a
    /// rented array or a caller's span are copied, and a rented array goes back to the pool. Afterward the builder has
    /// no capacity. If you add items again, it allocates or rents a new array as it did before.
    /// <para>
    /// Call this on the builder's own variable or on a <c>ref</c> parameter. Through an <c>in</c> or
    /// <c>ref readonly</c> parameter, C# drains a copy. The original then still uses the same array, and can return a
    /// rented one a second time. Use <see cref="ToMemory"/> there.
    /// </para>
    /// </remarks>
    public Memory<T> DrainToMemory()
    {
        var items = _ownedBuffer is null ? ToMemory() : _ownedBuffer.AsMemory(0, _count);
        var rentFromPool = _rentFromPool;
        Dispose();
        _rentFromPool = rentFromPool;
        return items;
    }

    /// <summary>
    /// Returns any rented array and resets the builder. Adding items again uses owned storage.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        var toReturn = _pooledBuffer;
        this = default;
        ReturnToPool(toReturn);
    }

    private static void ReturnToPool(T[]? buffer)
    {
        // The zero-capacity constructor uses an empty array without renting it.
        if (buffer is { Length: > 0 })
        {
            ArrayPool<T>.Shared.Return(buffer, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }
}
