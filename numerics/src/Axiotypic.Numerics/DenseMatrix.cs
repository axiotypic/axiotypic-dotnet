// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>Validation and owned storage shared by the dense factorizations.</summary>
internal static class DenseMatrix
{
    private const string RangeExceeded = "The calculation exceeded the range of double precision.";
    private const string NonFiniteEntries = "All entries must be finite.";
    private const string ComplexEntries = "All entries must be real. At least one has an imaginary part.";

    // A zero factor cannot lose range in multiplication. Return zero if there are no nonzero factors.
    public static double SmallestNonzero(ReadOnlySpan<double> values)
    {
        var smallest = double.PositiveInfinity;
        foreach (var value in values)
        {
            if (value != 0)
            {
                smallest = Math.Min(smallest, Math.Abs(value));
            }
        }

        return double.IsPositiveInfinity(smallest) ? 0 : smallest;
    }

    // A view also holds its shape. These methods take it by reference, because copies of it slow down small matrices.
    public static (int Rows, int Columns) Shape<T>(in ReadOnlyTensorSpan<T> matrix, bool square = false,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        var (rows, columns) = TensorViews.Dimensions(matrix, name);
        if (rows == 0 || columns == 0 || (square && rows != columns))
        {
            throw new NumericsArgumentException(
                square ? "Expected a nonempty square matrix." : "Expected a nonempty matrix.", name);
        }

        return (rows, columns);
    }

    public static double[] Copy<T>(in ReadOnlyTensorSpan<T> matrix, int rows, int columns, bool columnMajor = false,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
        where T : struct, INumberBase<T>
    {
        var result = new double[checked(rows * columns)];
        CopyTo(matrix, rows, columns, result, columnMajor, name);
        return result;
    }

    /// <summary>Copies one triangle of a square matrix, with its mirror image in place of the other triangle.</summary>
    /// <remarks>The other triangle is not read, so its entries can be anything.</remarks>
    public static double[] CopyTriangle<T>(in ReadOnlyTensorSpan<T> matrix, int order, Triangle triangle,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
        where T : struct, INumberBase<T>
    {
        CheckTriangle(triangle);
        var result = new double[checked(order * order)];
        CopyTriangleRows(matrix, order, triangle, 0, order, result, name);
        CopyMirrorImage(result, order, triangle);
        return result;
    }

    public static void CheckTriangle(Triangle triangle) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)triangle, (uint)Triangle.Upper, nameof(triangle));

    /// <summary>Copies the part of the given rows that is in one triangle, and leaves the rest of the result.</summary>
    public static void CopyTriangleRows<T>(in ReadOnlyTensorSpan<T> matrix, int order, Triangle triangle, int first,
        int last, Span<double> result, [CallerArgumentExpression(nameof(matrix))] string? name = null)
        where T : struct, INumberBase<T>
    {
        for (var i = first; i < last; i++)
        {
            var (start, length) = triangle == Triangle.Lower ? (0, i + 1) : (i, order - i);
            var destination = result.Slice(i * order + start, length);
            if (typeof(T) == typeof(double) && matrix.TryGetSpan([i, start], length, out var row))
            {
                SpanViews.As<T, double>(row).CopyTo(destination);
                CheckEntries(destination, name);
                continue;
            }

            for (var j = 0; j < length; j++)
            {
                destination[j] = Read(matrix[i, start + j], name);
            }
        }
    }

    // Goes through the matrix a tile at a time, because a column has each entry in another cache line.
    public static void CopyMirrorImage(Span<double> matrix, int order, Triangle source)
    {
        const int TileWidth = 16;
        for (var top = 0; top < order; top += TileWidth)
        {
            var bottom = Math.Min(order, top + TileWidth);
            for (var left = 0; left <= top; left += TileWidth)
            {
                for (var i = top; i < bottom; i++)
                {
                    for (var j = left; j < Math.Min(i, left + TileWidth); j++)
                    {
                        if (source == Triangle.Lower)
                        {
                            matrix[j * order + i] = matrix[i * order + j];
                        }
                        else
                        {
                            matrix[i * order + j] = matrix[j * order + i];
                        }
                    }
                }
            }
        }
    }

    // Fills the result, which has one place for each entry. An invalid entry leaves it partly written.
    public static void CopyTo<T>(in ReadOnlyTensorSpan<T> matrix, int rows, int columns, Span<double> result,
        bool columnMajor = false, [CallerArgumentExpression(nameof(matrix))] string? name = null)
        where T : struct, INumberBase<T>
    {
        if (CopyRows(matrix, rows, columns, columnMajor, result, name))
        {
            return;
        }

        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                result[columnMajor ? j * rows + i : i * columns + j] = Read(matrix[i, j], name);
            }
        }
    }

    // Reads rows of adjacent entries as spans, as a dense, padded or broadcast view provides.
    // Entries are read in the order of the element loop. Returns false when the rows are not adjacent.
    private static bool CopyRows<T>(in ReadOnlyTensorSpan<T> matrix, int rows, int columns, bool columnMajor,
        Span<double> result, string? name) where T : struct, INumberBase<T>
    {
        var isDouble = typeof(T) == typeof(double);
        ReadOnlySpan<T> all = default;
        var dense = matrix.IsDense && matrix.TryGetSpan([0, 0], result.Length, out all);
        if (isDouble && dense)
        {
            if (columnMajor)
            {
                Transpose(SpanViews.As<T, double>(all), rows, columns, result);
            }
            else
            {
                SpanViews.As<T, double>(all).CopyTo(result);
            }
        }
        else
        {
            for (var i = 0; i < rows; i++)
            {
                ReadOnlySpan<T> row;
                if (dense)
                {
                    row = all.Slice(i * columns, columns);
                }
                else if (!matrix.TryGetSpan([i, 0], columns, out row))
                {
                    // Every row has the same layout, so this happens only for the first row.
                    return false;
                }

                if (isDouble && !columnMajor)
                {
                    SpanViews.As<T, double>(row).CopyTo(result.Slice(i * columns, columns));
                    continue;
                }

                for (var j = 0; j < columns; j++)
                {
                    result[columnMajor ? j * rows + i : i * columns + j] =
                        isDouble ? double.CreateTruncating(row[j]) : Read(row[j], name);
                }
            }
        }

        // A double needs no conversion, so one check of the copy finds any entry that Read rejects.
        if (isDouble)
        {
            CheckEntries(result, name);
        }

        return true;
    }

    // Writes a row-major matrix in column-major order. A block of rows stays in cache
    // while each column receives a run of adjacent entries.
    internal static void Transpose(ReadOnlySpan<double> source, int rows, int columns, Span<double> destination)
    {
        const int BlockRows = 16;
        for (var first = 0; first < rows; first += BlockRows)
        {
            var count = Math.Min(BlockRows, rows - first);
            var block = source.Slice(first * columns, count * columns);
            for (var j = 0; j < columns; j++)
            {
                var column = destination.Slice(j * rows + first, count);
                for (var k = 0; k < column.Length; k++)
                {
                    column[k] = block[k * columns + j];
                }
            }
        }
    }

    public static double Read<T>(T value, string? name) where T : struct, INumberBase<T>
    {
        var number = NumericsNumberHelper.ConvertInputChecked<T, double>(value);
        if (!double.IsFinite(number))
        {
            throw InvalidEntry(value, name);
        }

        return number;
    }

    // A finite complex number becomes NaN if it has an imaginary part.
    private static NumericsArgumentException InvalidEntry<T>(T value, string? name) where T : struct, INumberBase<T> =>
        new(T.IsFinite(value) && !T.IsRealNumber(value) ? ComplexEntries : NonFiniteEntries, name);

    public static void CheckEntries(ReadOnlySpan<double> values, string? name)
    {
        if (!VectorKernels.AllFinite(values))
        {
            throw new NumericsArgumentException(NonFiniteEntries, name);
        }
    }

    public static void CheckVectors(ReadOnlySpan<double> vector, int rows, Span<double> destination, int columns,
        [CallerArgumentExpression(nameof(vector))] string? vectorName = null)
    {
        if (vector.Length != rows)
        {
            throw new NumericsArgumentException("The input length must equal the row count.", vectorName);
        }

        if (destination.Length < columns)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        if (!VectorKernels.AllFinite(vector))
        {
            throw new NumericsArgumentException("All vector entries must be finite.", vectorName);
        }
    }

    public static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException(RangeExceeded);

    /// <summary>Throws <see cref="OverflowException"/> when any value is not finite.</summary>
    public static void CheckResults(ReadOnlySpan<double> values)
    {
        if (!VectorKernels.AllFinite(values))
        {
            throw new OverflowException(RangeExceeded);
        }
    }

    // Even a normal sum can lose precision if individual products round in the subnormal range.
    // Above this magnitude, the combined error from underflow is negligible for any span length.
    internal const double SmallProductSum = 1e-290;

    /// <summary>Returns the Euclidean norm, rescaling when the squares overflow or underflow.</summary>
    public static double Norm(ReadOnlySpan<double> values)
    {
        var squares = PinnedPrimitives.Dot(values, values);
        if (squares > SmallProductSum && double.IsFinite(squares))
        {
            return Math.Sqrt(squares);
        }

        var maximum = VectorKernels.MaxAbs(values);
        if (maximum == 0 || !double.IsFinite(maximum))
        {
            return maximum;
        }

        squares = 0;
        foreach (var value in values)
        {
            var scaled = value / maximum;
            squares += scaled * scaled;
        }

        return maximum * Math.Sqrt(squares);
    }

    public static int[] IdentityPermutation(int size)
    {
        var indices = new int[size];
        for (var i = 0; i < size; i++)
        {
            indices[i] = i;
        }

        return indices;
    }
}
