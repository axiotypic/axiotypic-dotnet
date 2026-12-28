// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>Tests the shapes of the matrices that the factorizations return, and that they multiply as documented.</summary>
public sealed class FactorMatrixTests
{
    private const double Tolerance = 1e-13;

    // Square, tall and wide.
    public static TheoryData<int, int> Shapes => new() { { 1, 1 }, { 4, 4 }, { 5, 3 }, { 3, 5 }, { 6, 1 }, { 1, 6 } };

    private static NumericMatrix<double> CreateMatrix(int rows, int columns)
    {
        var rng = new Pcg64Dxsm((ulong)(10 * rows + columns));
        return new([.. Enumerable.Range(0, rows * columns).Select(_ => 2 * rng.NextDouble() - 1)], rows, columns);
    }

    private static NumericMatrix<double> Multiply(NumericMatrix<double> left, NumericMatrix<double> right)
    {
        var product = new NumericMatrix<double>(left.RowCount, right.ColumnCount);
        Matrix.Multiply(left.AsReadOnlyTensorSpan(), right.AsReadOnlyTensorSpan(), product.AsTensorSpan());
        return product;
    }

    private static NumericMatrix<double> Transpose(NumericMatrix<double> matrix)
    {
        var result = new NumericMatrix<double>(matrix.ColumnCount, matrix.RowCount);
        for (var i = 0; i < matrix.RowCount; i++)
        {
            for (var j = 0; j < matrix.ColumnCount; j++)
            {
                result[j, i] = matrix[i, j];
            }
        }

        return result;
    }

    private static NumericMatrix<double> Diagonal(ReadOnlySpan<double> values, int rows, int columns)
    {
        var result = new NumericMatrix<double>(rows, columns);
        for (var i = 0; i < values.Length; i++)
        {
            result[i, i] = values[i];
        }

        return result;
    }

    private static void AssertShape(int rows, int columns, NumericMatrix<double> matrix) =>
        Assert.Equal((rows, columns), (matrix.RowCount, matrix.ColumnCount));

    private static void AssertClose(NumericMatrix<double> expected, NumericMatrix<double> actual)
    {
        AssertShape(expected.RowCount, expected.ColumnCount, actual);
        Assert.All(expected.ToRowMajor().Zip(actual.ToRowMajor()),
            pair => Assert.Equal(pair.First, pair.Second, Tolerance));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void LuFactorsMultiplyToThePermutedRows(int rows, int columns)
    {
        var matrix = CreateMatrix(rows, columns);
        var lu = LuFactorization.Create(matrix.AsReadOnlyTensorSpan());
        var inner = Math.Min(rows, columns);
        AssertShape(rows, inner, lu.GetL());
        AssertShape(inner, columns, lu.GetU());
        var expected = new NumericMatrix<double>(rows, columns);
        for (var i = 0; i < rows; i++)
        {
            matrix.RowSpan(lu.RowPermutation[i]).CopyTo(expected.RowSpan(i));
        }

        AssertClose(expected, Multiply(lu.GetL(), lu.GetU()));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void QrFactorsMultiplyToTheMatrix(int rows, int columns)
    {
        var matrix = CreateMatrix(rows, columns);
        var qr = QrFactorization.Create(matrix.AsReadOnlyTensorSpan());
        var inner = Math.Min(rows, columns);
        AssertShape(rows, inner, qr.GetQ());
        AssertShape(inner, columns, qr.GetR());
        AssertClose(matrix, Multiply(qr.GetQ(), qr.GetR()));
        AssertShape(rows, rows, qr.GetQ(full: true));
        AssertShape(rows, columns, qr.GetR(full: true));
        AssertClose(matrix, Multiply(qr.GetQ(full: true), qr.GetR(full: true)));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void SvdFactorsMultiplyToTheMatrix(int rows, int columns)
    {
        var matrix = CreateMatrix(rows, columns);
        var svd = SvdFactorization.Create(matrix.AsReadOnlyTensorSpan());
        var inner = Math.Min(rows, columns);
        var thin = Diagonal(svd.SingularValues, inner, inner);
        AssertShape(rows, inner, svd.GetU());
        AssertShape(inner, columns, svd.GetVT());
        AssertClose(matrix, Multiply(Multiply(svd.GetU(), thin), svd.GetVT()));
        AssertShape(rows, rows, svd.GetU(full: true));
        AssertShape(columns, columns, svd.GetVT(full: true));
        var full = Diagonal(svd.SingularValues, rows, columns);
        AssertClose(matrix, Multiply(Multiply(svd.GetU(full: true), full), svd.GetVT(full: true)));

        // A P A = A holds for a pseudoinverse P of any shape.
        AssertShape(columns, rows, svd.GetPseudoInverse());
        AssertClose(matrix, Multiply(Multiply(matrix, svd.GetPseudoInverse()), matrix));
    }

    [Fact]
    public void SymmetricFactorsMultiplyToTheMatrix()
    {
        // The product X Xᵀ of a random 4 by 5 matrix is positive definite.
        const int Order = 4;
        var root = CreateMatrix(Order, Order + 1);
        var matrix = Multiply(root, Transpose(root));
        var lower = CholeskyFactorization.Create(matrix.AsReadOnlyTensorSpan(), Triangle.Lower).GetL();
        AssertClose(matrix, Multiply(lower, Transpose(lower)));
        var eigen = SymmetricEigenDecomposition.Create(matrix.AsReadOnlyTensorSpan(), Triangle.Lower);
        var vectors = eigen.GetEigenvectors();
        AssertClose(matrix, Multiply(Multiply(vectors, Diagonal(eigen.Eigenvalues, Order, Order)), Transpose(vectors)));
    }
}
