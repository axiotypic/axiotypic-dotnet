// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class MatrixExtensions
{
    // These are extensions because a second Add on the matrix types themselves would break existing callers. F# could no
    // longer infer the type of an operand such as m in (fun acc m -> acc.Add m), nor C# the type of var add = matrix.Add.

    /// <summary>Adds <paramref name="other"/> to <paramref name="matrix"/> and returns a new matrix containing the result.</summary>
    /// <exception cref="ArgumentException">The matrices have different dimensions.</exception>
    public static NumericMatrix<T> Add<T>(this ReadOnlyNumericMatrix<T> matrix, ReadOnlyNumericMatrix<T> other)
        where T : struct, INumber<T>
    {
        GuardMatrix.EnsureSameDimensions(matrix.Span, other.Span, nameof(other));
        var destination = new NumericMatrix<T>(matrix.RowCount, matrix.ColumnCount);
        Matrix.Add(matrix, other, destination);
        return destination;
    }

    /// <inheritdoc cref="Add{T}(ReadOnlyNumericMatrix{T}, ReadOnlyNumericMatrix{T})"/>
    public static NumericMatrix<T> Add<T>(this NumericMatrix<T> matrix, ReadOnlyNumericMatrix<T> other)
        where T : struct, INumber<T> => Add((ReadOnlyNumericMatrix<T>)matrix, other);
}
