// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Validation and owned storage shared by the dense factorizations.</summary>
internal static class DenseMatrix
{
    // The gap between 1 and the next double.
    public const double MachineEpsilon = 2.2204460492503131e-16;

    public static (int Rows, int Columns) Shape<T>(ReadOnlyTensorSpan<T> matrix, bool square = false,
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

    public static double[] Copy<T>(ReadOnlyTensorSpan<T> matrix, int rows, int columns, bool columnMajor = false,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
        where T : struct, INumberBase<T>
    {
        var result = new double[checked(rows * columns)];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                result[columnMajor ? j * rows + i : i * columns + j] = Read(matrix[i, j], name);
            }
        }

        return result;
    }

    public static double Read<T>(T value, string? name) where T : struct, INumberBase<T>
    {
        var number = NumericsNumberHelper.ConvertInputChecked<T, double>(value);
        if (!double.IsFinite(number))
        {
            throw new NumericsArgumentException("All entries must be finite.", name);
        }

        return number;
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

        foreach (var value in vector)
        {
            if (!double.IsFinite(value))
            {
                throw new NumericsArgumentException("All vector entries must be finite.", vectorName);
            }
        }
    }

    public static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("The calculation exceeded the range of double precision.");

    /// <summary>Returns the Euclidean norm, rescaling when the squares overflow or underflow.</summary>
    public static double Norm(ReadOnlySpan<double> values)
    {
        var squares = TensorPrimitives.Dot(values, values);
        if (double.IsNormal(squares))
        {
            return Math.Sqrt(squares);
        }

        var maximum = Math.Abs(TensorPrimitives.MaxMagnitude(values));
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
