// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests the methods of <see cref="CholeskyFactorization"/> and <see cref="SymmetricEigenDecomposition"/> that read one
/// triangle of a matrix.
/// </summary>
public sealed class TriangleInputTests
{
    private static readonly Triangle[] s_triangles = [Triangle.Lower, Triangle.Upper];

    // From order 72 the Cholesky factorization uses blocks. The unread entries hold the last value.
    public static MatrixTheoryData<int, Triangle, double> Matrices => new([1, 2, 7, 17, 40, 100], s_triangles,
        [double.NaN, double.NegativeInfinity, 1e300]);

    public static MatrixTheoryData<int, Triangle> Orders => new([3, 20], s_triangles);

    public static MatrixTheoryData<Triangle, double, bool> InvalidEntries => new(s_triangles,
        [double.NaN, double.PositiveInfinity], [false, true]);

    // Each triangle gives another positive definite matrix.
    private static double[] CreateDifferentTriangles(int order)
    {
        var rng = new Pcg64Dxsm((ulong)order);
        var matrix = new double[order * order];
        for (var i = 0; i < matrix.Length; i++)
        {
            matrix[i] = i % (order + 1) == 0 ? order + rng.NextDouble() : 2 * rng.NextDouble() - 1;
        }

        return matrix;
    }

    // Written without the tiles and spans of the library.
    private static double[] Symmetrize(double[] matrix, int order, Triangle triangle) =>
        [.. matrix.Select((_, index) =>
        {
            var (row, column) = (Math.Max(index / order, index % order), Math.Min(index / order, index % order));
            return triangle == Triangle.Lower ? matrix[row * order + column] : matrix[column * order + row];
        })];

    // Replaces the entries of the other triangle.
    private static double[] Hide(double[] matrix, int order, Triangle triangle, double value) =>
        [.. matrix.Select((entry, index) => index / order == index % order
            || index / order > index % order == (triangle == Triangle.Lower) ? entry : value)];

    private static ReadOnlyTensorSpan<double> View(double[] matrix, int order) => new(matrix, [order, order]);

    private static void AssertSameCholesky(CholeskyFactorization expected, CholeskyFactorization actual)
    {
        Assert.Equal(expected.GetL().ToRowMajor(), actual.GetL().ToRowMajor());
        double[] rightHandSide = [.. Enumerable.Range(0, expected.Order).Select(i => (double)(i % 5 - 2))];
        Assert.Equal(expected.Solve(rightHandSide), actual.Solve(rightHandSide));
        Assert.Equal(expected.EstimateReciprocalConditionNumber(), actual.EstimateReciprocalConditionNumber());
    }

    [Theory]
    [MemberData(nameof(Matrices))]
    public void AResultIsThatOfTheSymmetricMatrix(int order, Triangle triangle, double other)
    {
        var values = CreateDifferentTriangles(order);
        var symmetric = View(Symmetrize(values, order, triangle), order);
        var matrix = View(Hide(values, order, triangle, other), order);
        AssertSameCholesky(CholeskyFactorization.Create(symmetric), CholeskyFactorization.Create(matrix, triangle));
        var (expected, expectedPermutation) = CholeskyFactorization.CreatePivoted(symmetric, 1e-12);
        var (actual, permutation) = CholeskyFactorization.CreatePivoted(matrix, 1e-12, triangle);
        Assert.Equal(expectedPermutation, permutation);
        AssertSameCholesky(expected, actual);
        var expectedEigen = SymmetricEigenDecomposition.Create(symmetric);
        var eigen = SymmetricEigenDecomposition.Create(matrix, triangle);
        Assert.Equal(expectedEigen.Eigenvalues.ToArray(), eigen.Eigenvalues.ToArray());
        Assert.Equal(expectedEigen.GetEigenvectors().ToRowMajor(), eigen.GetEigenvectors().ToRowMajor());
        Assert.Equal(expectedEigen.Eigenvalues.ToArray(),
            SymmetricEigenDecomposition.ComputeEigenvalues(matrix, triangle));
    }

    [Fact]
    public void EachTriangleGivesItsOwnResult()
    {
        // The factors are (2, 0), (1, 2) and (2, 0), (-1, 2).
        int[] definite = [4, -2, 2, 5];
        var matrix = new ReadOnlyTensorSpan<int>(definite, [2, 2]);
        Assert.Equal([2, 0, 1, 2], CholeskyFactorization.Create(matrix, Triangle.Lower).GetL().ToRowMajor());
        Assert.Equal([2, 0, -1, 2], CholeskyFactorization.Create(matrix, Triangle.Upper).GetL().ToRowMajor());

        // The eigenvalues of (2, b), (b, 2) are 2 - |b| and 2 + |b|.
        var indefinite = new ReadOnlyTensorSpan<float>([2, 3, 1, 2], [2, 2]);
        Assert.Equal([1, 3], SymmetricEigenDecomposition.ComputeEigenvalues(indefinite, Triangle.Lower));
        Assert.Equal([-1, 5], SymmetricEigenDecomposition.ComputeEigenvalues(indefinite, Triangle.Upper));
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void EveryLayoutGivesTheSameResult(int order, Triangle triangle)
    {
        var values = CreateDifferentTriangles(order);
        var expected = CholeskyFactorization.Create(View(values, order), triangle).GetL().ToRowMajor();

        // Rows with a gap, and entries with a gap.
        foreach (var (rowStride, stride) in new[] { (order + 3, 1), (2 * order, 2) })
        {
            var storage = new double[order * rowStride];
            Array.Fill(storage, double.NaN);
            for (var i = 0; i < values.Length; i++)
            {
                storage[i / order * rowStride + i % order * stride] = values[i];
            }

            var view = new ReadOnlyTensorSpan<double>(storage, [order, order], [rowStride, stride]);
            Assert.Equal(expected, CholeskyFactorization.Create(view, triangle).GetL().ToRowMajor());
        }

        // Swapping the axes turns one triangle into the other.
        var transposed = new ReadOnlyTensorSpan<double>(values, [order, order], [1, order]);
        var other = triangle == Triangle.Lower ? Triangle.Upper : Triangle.Lower;
        Assert.Equal(expected, CholeskyFactorization.Create(transposed, other).GetL().ToRowMajor());
    }

    [Fact]
    public void AProductThatIsSymmetricExceptForRoundingIsAccepted()
    {
        // F P Fᵀ + I, as a Kalman filter computes the covariance of a prediction.
        const int Order = 4;
        var rng = new Pcg64Dxsm(4);
        var rejected = 0;
        for (var trial = 0; trial < 50; trial++)
        {
            var f = new double[Order * Order];
            var root = new double[Order * Order];
            for (var i = 0; i < f.Length; i++)
            {
                (f[i], root[i]) = (2 * rng.NextDouble() - 1, 2 * rng.NextDouble() - 1);
            }

            var p = new double[Order * Order];
            var product = new double[Order * Order];
            var sum = new double[Order * Order];
            Matrix.Gram(View(root, Order), new TensorSpan<double>(p, [Order, Order]));
            Matrix.Multiply(View(f, Order), View(p, Order), new TensorSpan<double>(product, [Order, Order]));
            Matrix.Multiply(View(product, Order), View(f, Order), new TensorSpan<double>(sum, [Order, Order]), 1, 0,
                transposeRight: true);
            for (var i = 0; i < Order; i++)
            {
                sum[i * (Order + 1)]++;
            }

            rejected += Rejects(sum) ? 1 : 0;
            var lower = CholeskyFactorization.Create(View(sum, Order), Triangle.Lower).GetL().ToRowMajor();
            var upper = CholeskyFactorization.Create(View(sum, Order), Triangle.Upper).GetL().ToRowMajor();
            Assert.All(lower.Zip(upper), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
        }

        // The matrices test nothing if their triangles agree exactly.
        Assert.InRange(rejected, 25, 50);

        static bool Rejects(double[] matrix)
        {
            try
            {
                CholeskyFactorization.Create(View(matrix, Order));
                return false;
            }
            catch (NumericsArgumentException)
            {
                return true;
            }
        }
    }

    [Theory]
    [MemberData(nameof(InvalidEntries))]
    public void AnInvalidEntryOfTheTriangleIsRejected(Triangle triangle, double value, bool onDiagonal)
    {
        const int Order = 20;
        var values = CreateDifferentTriangles(Order);
        var (row, column) = onDiagonal ? (18, 18) : triangle == Triangle.Lower ? (18, 1) : (1, 18);
        values[row * Order + column] = value;
        Check(matrix => CholeskyFactorization.Create(matrix, triangle));
        Check(matrix => CholeskyFactorization.CreatePivoted(matrix, 0, triangle));
        Check(matrix => SymmetricEigenDecomposition.Create(matrix, triangle));
        Check(matrix => SymmetricEigenDecomposition.ComputeEigenvalues(matrix, triangle));

        void Check(Action<ReadOnlyTensorSpan<double>> action) =>
            Assert.Throws<NumericsArgumentException>("matrix", () => action(View(values, Order)));
    }

    [Fact]
    public void AMatrixThatIsNotPositiveDefiniteIsRejected()
    {
        double[] values = [1, 0, 2, 1];
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.Create(View(values, 2), Triangle.Lower));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.CreatePivoted(View(values, 2), 0, Triangle.Lower));
        Assert.Equal([1, 0, 0, 1], CholeskyFactorization.Create(View(values, 2), Triangle.Upper).GetL().ToRowMajor());
    }

    [Theory]
    [InlineData((Triangle)(-1))]
    [InlineData((Triangle)2)]
    public void AnUnknownTriangleIsRejected(Triangle triangle)
    {
        double[] values = [1, 0, 0, 1];
        Assert.Throws<ArgumentOutOfRangeException>(nameof(triangle),
            () => CholeskyFactorization.Create(View(values, 2), triangle));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(triangle),
            () => CholeskyFactorization.CreatePivoted(View(values, 2), 0, triangle));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(triangle),
            () => SymmetricEigenDecomposition.Create(View(values, 2), triangle));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(triangle),
            () => SymmetricEigenDecomposition.ComputeEigenvalues(View(values, 2), triangle));
    }
}
