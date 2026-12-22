// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Scratch storage reused for every replicate within a resampling operation.</summary>
internal readonly ref struct ResampleBuffer<T>(int length) : IDisposable
{
    private readonly T[] _buffer = ArrayPool<T>.Shared.Rent(length);

    public Span<T> Values => _buffer.AsSpan(0, length);

    public void Dispose()
    {
        ArrayPool<T>.Shared.Return(_buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
    }
}
