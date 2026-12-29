// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

internal static class TensorViews
{
    public static int VectorLength<T>(
        ReadOnlyTensorSpan<T> values, [CallerArgumentExpression(nameof(values))] string? name = null)
    {
        if (values.Rank != 1)
        {
            throw new NumericsArgumentException("Expected a rank-one tensor.", name);
        }

        return checked((int)values.FlattenedLength);
    }

    // A single stored value can represent a long broadcast vector. Check both lengths before gathering either.
    public static void ValidateWeights<T>(ReadOnlyTensorSpan<T> sample, ReadOnlyTensorSpan<double> weights)
    {
        var length = VectorLength(sample);
        if (length == 0)
        {
            EmptySequenceException.Throw();
        }

        if (VectorLength(weights) != length)
        {
            throw new NumericsArgumentException("Give one weight for each value.", nameof(weights));
        }
    }

    public static (int Rows, int Columns) Dimensions<T>(
        in ReadOnlyTensorSpan<T> values, [CallerArgumentExpression(nameof(values))] string? name = null)
    {
        if (values.Rank != 2)
        {
            throw new NumericsArgumentException("Expected a rank-two tensor.", name);
        }

        return (checked((int)values.Lengths[0]), checked((int)values.Lengths[1]));
    }

    // Advance in logical row-major order, optionally holding the reduced dimension at zero.
    public static bool Advance(Span<nint> index, ReadOnlySpan<nint> lengths, int dimension = -1)
    {
        for (var i = index.Length - 1; i >= 0; i--)
        {
            if (i == dimension)
            {
                continue;
            }

            if (++index[i] < lengths[i])
            {
                return true;
            }

            index[i] = 0;
        }

        return false;
    }

    /// <summary>Views storage as a matrix with these steps from one row, and from one column, to the next.</summary>
    public static ReadOnlyTensorSpan<double> AsMatrix(
        ReadOnlySpan<double> values, int rows, int columns, int rowStep, int columnStep)
    {
        // The constructor rejects a step other than zero along a dimension of length one.
        return new ReadOnlyTensorSpan<double>(
            values, [rows, columns], [rows == 1 ? 0 : rowStep, columns == 1 ? 0 : columnStep]);
    }

    // The physical range of a nonempty vector ends at (length - 1) * stride.
    // A sparse vector can cover more storage than a span can address, even if its logical length fits.
    public static bool TryGetStorageRange(ReadOnlySpan<nint> strides, int length, out int step, out int size)
    {
        var stride = strides[0];
        if (length <= 1 || stride < 0 || stride > (int.MaxValue - 1) / (length - 1))
        {
            step = size = 0;
            return false;
        }

        step = checked((int)stride);
        size = checked(((length - 1) * step) + 1);
        return true;
    }

    // Read a single vector. The other dimensions stay fixed at their current coordinates.
    public static ReadOnlySpan<T> ReadLane<T>(scoped in ReadOnlyTensorSpan<T> source, scoped Span<nint> index,
        int dimension, Span<T> scratch)
    {
        var length = checked((int)source.Lengths[dimension]);
        index[dimension] = 0;
        if (length == 1)
        {
            return new ReadOnlySpan<T>(in source[index]);
        }

        if (TryGetStorageRange(source.Strides[dimension..], length, out var step, out var size))
        {
            // SAFETY: the vector starts at coordinate zero and the range ends at its last
            // logical element. A unit stride is contiguous even on a transposed tensor.
            ReadOnlySpan<T> storage;
            unsafe
            {
                storage = MemoryMarshal.CreateReadOnlySpan(in source[index], size);
            }

            if (step == 1)
            {
                return storage;
            }

            for (var i = 0; i < length; i++)
            {
                scratch[i] = storage[i * step];
            }
        }
        else
        {
            // A sparse vector can span more than Int32.MaxValue elements of storage.
            for (var i = 0; i < length; i++)
            {
                index[dimension] = i;
                scratch[i] = source[index];
            }

            index[dimension] = 0;
        }

        return scratch[..length];
    }

    public static void ValidateDestination<T>(
        TensorSpan<T> destination, [CallerArgumentExpression(nameof(destination))] string? name = null)
    {
        if (destination.IsEmpty || destination.IsDense)
        {
            return;
        }

        // TensorSpan permits broadcasting. Each write must have its own storage.
        for (var i = 0; i < destination.Rank; i++)
        {
            if (destination.Lengths[i] > 1 && destination.Strides[i] == 0)
            {
                throw new NumericsArgumentException("Destination elements must be distinct.", name);
            }
        }
    }
}

/// <summary>
/// Borrows the logical sample as a span. Gather a strided vector once so every pass of a numerical
/// kernel sees exactly the same values, in the same order, as it would for a contiguous sample.
/// </summary>
internal readonly ref struct TensorSample<T> : IDisposable
{
    private readonly T[]? _rented;

    public TensorSample(ReadOnlyTensorSpan<T> source, [CallerArgumentExpression(nameof(source))] string? name = null)
    {
        var length = TensorViews.VectorLength(source, name);
        if (length == 0)
        {
            return;
        }

        if (source.TryGetSpan([0], length, out var span))
        {
            Values = span;
            return;
        }

        _rented = ArrayPool<T>.Shared.Rent(length);
        var buffer = _rented.AsSpan(0, length);
        Values = TensorViews.ReadLane(source, [0], 0, buffer);
    }

    public ReadOnlySpan<T> Values { get; }

    public void Dispose()
    {
        if (_rented is not null)
        {
            ArrayPool<T>.Shared.Return(_rented, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }
}
