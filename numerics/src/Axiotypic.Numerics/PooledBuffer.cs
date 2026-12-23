// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Scratch storage rented from <see cref="ArrayPool{T}.Shared"/>. It is not cleared before use.</summary>
internal readonly ref struct PooledBuffer<T>(int length) : IDisposable
{
    private readonly T[] _buffer = ArrayPool<T>.Shared.Rent(length);

    public Span<T> Values => _buffer.AsSpan(0, length);

    public void Dispose()
    {
        // A number type can hold a reference, as BigInteger does, and the pool would keep it alive.
        ArrayPool<T>.Shared.Return(_buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
    }
}
