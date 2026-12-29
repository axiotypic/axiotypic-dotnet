// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Statistics;

/// <summary>
/// Reads a table of counts from a matrix or a tensor in place, even if the tensor is transposed or the matrix padded.
/// </summary>
internal readonly ref struct CountTable<T> where T : struct, INumber<T>
{
    private readonly ReadOnlySpan2D<T> _matrix;
    private readonly ReadOnlyTensorSpan<T> _tensor;

    public CountTable(ReadOnlyNumericMatrix<T> observed)
    {
        _matrix = observed.Span;
        RowCount = observed.RowCount;
        ColumnCount = observed.ColumnCount;
    }

    public CountTable(ReadOnlyTensorSpan<T> observed)
    {
        _tensor = observed;
        (RowCount, ColumnCount) = TensorViews.Dimensions(observed);
    }

    public int RowCount { get; }

    public int ColumnCount { get; }

    public T this[int row, int column] => _tensor.Rank == 2 ? _tensor[row, column] : _matrix[row, column];
}
