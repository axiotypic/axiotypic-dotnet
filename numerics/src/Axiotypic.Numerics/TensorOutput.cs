// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>Gives a span kernel a writable vector. Scatter a strided result only after the kernel succeeds.</summary>
internal readonly ref struct TensorOutput<T> : IDisposable
{
    private readonly TensorSpan<T> _destination;
    private readonly T[]? _rented;

    public TensorOutput(
        TensorSpan<T> destination,
        bool copyInput = false,
        [CallerArgumentExpression(nameof(destination))] string? name = null)
    {
        var length = TensorViews.VectorLength<T>(destination, name);
        if (length == 0)
        {
            return;
        }

        TensorViews.ValidateDestination(destination, name);
        if (destination.TryGetSpan([0], length, out Span<T> span))
        {
            Values = span;
            return;
        }

        _destination = destination;
        _rented = ArrayPool<T>.Shared.Rent(length);
        Values = _rented.AsSpan(0, length);
        if (copyInput)
        {
            destination.FlattenTo(Values);
        }
    }

    public Span<T> Values { get; }

    public void Commit()
    {
        if (_rented is null)
        {
            return;
        }

        if (!TensorViews.TryGetStorageRange(_destination.Strides, Values.Length, out var step, out var size))
        {
            for (var i = 0; i < Values.Length; i++)
            {
                _destination[i] = Values[i];
            }

            return;
        }

        // SAFETY: Values has the validated vector length. The range ends at its last element,
        // and only the positions selected by the destination stride are written.
        Span<T> storage;
        unsafe
        {
            storage = MemoryMarshal.CreateSpan(ref _destination[0], size);
        }

        for (var i = 0; i < Values.Length; i++)
        {
            storage[i * step] = Values[i];
        }
    }

    public void Dispose()
    {
        if (_rented is not null)
        {
            ArrayPool<T>.Shared.Return(_rented, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }
}
