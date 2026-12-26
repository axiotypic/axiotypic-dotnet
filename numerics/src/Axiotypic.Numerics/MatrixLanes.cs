// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Reads the rows of a matrix as spans, copying them when their elements are not adjacent.</summary>
internal readonly ref struct MatrixLanes<T>
{
    // Limits a pooled copy of doubles to 8 MiB.
    public const int MaxCopiedElements = 1_048_576;

    private readonly ReadOnlyTensorSpan<T> _matrix;
    private readonly ReadOnlySpan<T> _rows;
    private readonly T[]? _scratch;

    // With reread, copy every row at the start if they fit. Otherwise copy a row each time it is read.
    public MatrixLanes(ReadOnlyTensorSpan<T> matrix, bool reread,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        (Count, Length) = Dimensions(matrix, name);
        _matrix = matrix;
        var elements = (long)Count * Length;
        if (Count == 0 || (elements <= int.MaxValue && matrix.TryGetSpan([0, 0], (int)elements, out _rows))
            || matrix.Strides[1] == 1)
        {
            return;
        }

        if (!reread || elements > MaxCopiedElements)
        {
            _scratch = ArrayPool<T>.Shared.Rent(Length);
            return;
        }

        _scratch = ArrayPool<T>.Shared.Rent((int)elements);
        _rows = _scratch.AsSpan(0, (int)elements);
        for (var i = 0; i < Count; i++)
        {
            // A row of one element is returned as a view of the matrix, so copy whatever comes back.
            var row = _scratch.AsSpan(i * Length, Length);
            TensorViews.ReadLane(_matrix, [i, 0], 1, row).CopyTo(row);
        }
    }

    public int Count { get; }
    public int Length { get; }

    // Every row in order, or empty if the rows are apart and were not copied.
    public ReadOnlySpan<T> Rows => _rows;

    public static (int Rows, int Columns) Dimensions(ReadOnlyTensorSpan<T> matrix,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        if (matrix.Rank != 2 || matrix.Lengths[1] == 0)
        {
            throw new NumericsArgumentException("Expected a rank-two tensor with nonempty rows.", name);
        }

        return (checked((int)matrix.Lengths[0]), checked((int)matrix.Lengths[1]));
    }

    public ReadOnlySpan<T> Get(int index)
    {
        if (!_rows.IsEmpty)
        {
            return _rows.Slice(index * Length, Length);
        }

        if (_scratch is null)
        {
            return _matrix.GetSpan([index, 0], Length);
        }

        return TensorViews.ReadLane(_matrix, [index, 0], 1, _scratch);
    }

    public void Dispose()
    {
        if (_scratch is not null)
        {
            ArrayPool<T>.Shared.Return(_scratch, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }
}
