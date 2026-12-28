// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests <see cref="CholeskyFactorization.Create{T}(in ReadOnlyTensorSpan{T})"/> on each side of order 72, from which it
/// uses blocks.
/// </summary>
public class CholeskyBlockTests
{
    private const string NotSymmetric = "The matrix must be symmetric.";
    private const string NotPositiveDefinite = "The matrix must be positive definite.";

    // The factor has small whole numbers, and powers of two on the diagonal. Every step is then exact, however the sums
    // are rounded or split.
    private static (double[] Factor, double[] Matrix) CreateExact(int order)
    {
        var rng = new Pcg64Dxsm((ulong)order);
        var factor = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                factor[i * order + j] = Math.Floor(7 * rng.NextDouble()) - 3;
            }

            factor[i * order + i] = 1 << (int)(3 * rng.NextDouble());
        }

        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = 0.0;
                for (var k = 0; k <= j; k++)
                {
                    sum += factor[i * order + k] * factor[j * order + k];
                }

                matrix[i * order + j] = matrix[j * order + i] = sum;
            }
        }

        return (factor, matrix);
    }

    private static CholeskyFactorization Create(double[] matrix, int order) =>
        CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [order, order]));

    [Theory]
    // The first block takes from 24 to 47 columns and the others take 24. Rows below a block are solved 64 at a time.
    [InlineData(71)]
    [InlineData(72)]
    [InlineData(73)]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    [InlineData(95)]
    [InlineData(96)]
    [InlineData(153)]
    // Sums of more than 128 terms, and blocks with more than 64 rows, are split again in the matrix product.
    [InlineData(260)]
    public void AWholeNumberFactorIsRecoveredExactly(int order)
    {
        var (expected, matrix) = CreateExact(order);
        var factor = Create(matrix, order);
        Assert.Equal(expected, factor.GetL().ToRowMajor());

        // The second half of the solve reads the mirror image of the factor.
        var x = Enumerable.Range(0, order).Select(i => (double)(i % 7 - 3)).ToArray();
        var rightHandSide = new double[order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                rightHandSide[i] += matrix[i * order + j] * x[j];
            }
        }

        Assert.Equal(x, factor.Solve(rightHandSide));
    }

    [Theory]
    [InlineData(500)]
    [InlineData(-500)]
    public void AFactorNearTheLimitsOfTheRangeIsExact(int exponent)
    {
        const int Order = 100;
        var (expected, matrix) = CreateExact(Order);
        var scaled = Array.ConvertAll(matrix, value => Math.ScaleB(value, 2 * exponent));
        Assert.Equal(Array.ConvertAll(expected, value => Math.ScaleB(value, exponent)),
            Create(scaled, Order).GetL().ToRowMajor());
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(40, 39)]
    [InlineData(64, 31)]
    [InlineData(99, 0)]
    [InlineData(99, 98)]
    public void AMatrixThatIsNotSymmetricIsRejected(int row, int column)
    {
        const int Order = 100;
        var (_, matrix) = CreateExact(Order);
        matrix[row * Order + column]++;
        AssertRejected(matrix, Order, NotSymmetric);
        matrix[row * Order + column]--;
        matrix[column * Order + row]++;
        AssertRejected(matrix, Order, NotSymmetric);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(27)]
    [InlineData(28)]
    [InlineData(60)]
    [InlineData(99)]
    public void AMatrixThatIsNotPositiveDefiniteIsRejected(int pivot)
    {
        // At order 100 the first block has 28 columns. The pivot becomes zero, and then negative.
        const int Order = 100;
        var (factor, matrix) = CreateExact(Order);
        matrix[pivot * Order + pivot] -= factor[pivot * Order + pivot] * factor[pivot * Order + pivot];
        AssertRejected(matrix, Order, NotPositiveDefinite);
        matrix[pivot * Order + pivot]--;
        AssertRejected(matrix, Order, NotPositiveDefinite);
    }

    [Theory]
    [InlineData(3, 9)]
    [InlineData(3, 60)]
    [InlineData(30, 40)]
    [InlineData(30, 76)]
    [InlineData(30, 99)]
    public void AMatrixWhoseFactorWouldOverflowIsRejected(int pivot, int other)
    {
        const int Order = 100;
        foreach (var (diagonal, coupling) in new[] { (1e-300, 1e200), (double.Epsilon, double.MaxValue) })
        {
            var matrix = new double[Order * Order];
            for (var i = 0; i < Order; i++)
            {
                matrix[i * (Order + 1)] = 1;
            }

            matrix[pivot * (Order + 1)] = diagonal;
            matrix[pivot * Order + other] = matrix[other * Order + pivot] = coupling;
            AssertRejected(matrix, Order, NotPositiveDefinite);

            // The next row has the same coupling, so that later sums combine infinities.
            matrix[(other - 1) * Order + pivot] = matrix[pivot * Order + other - 1] = -coupling;
            AssertRejected(matrix, Order, NotPositiveDefinite);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(double.Epsilon)]
    public void AProductBelowTheRangeDoesNotChangeThePivotDecision(double otherDiagonal)
    {
        // At order 72 the second block starts at row 24. In units of the smallest number, the product of the first
        // entries of rows 24 and 25 of L is a half. Rounded to zero before the subtraction, it reverses both decisions.
        // The leading minors are 4, 3 and -3, and then 4, 3 and 2.
        const int Order = 72;
        var matrix = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            matrix[i * (Order + 1)] = otherDiagonal;
        }

        SetTiny([4, 1, 2, 1, 1, -1, 2, -1, 3]);
        AssertRejected(matrix, Order, NotPositiveDefinite);
        SetTiny([4, 1, 2, 1, 1, 1, 2, 1, 2]);
        Assert.True(Create(matrix, Order).GetLDiagonal(25) > 0);

        void SetTiny(double[] block)
        {
            int[] rows = [0, 24, 25];
            for (var i = 0; i < block.Length; i++)
            {
                matrix[rows[i / 3] * Order + rows[i % 3]] = block[i] * double.Epsilon;
            }
        }
    }

    [Theory]
    [InlineData(71)]
    [InlineData(100)]
    public void TheFirstFaultByRowIsReported(int order)
    {
        var (_, matrix) = CreateExact(order);
        matrix[50 * (order + 1)] = -1;
        matrix[60 * order + 2]++;
        AssertRejected(matrix, order, NotPositiveDefinite);
        matrix[40 * order + 39]++;
        AssertRejected(matrix, order, NotSymmetric);
    }

    private static void AssertRejected(double[] matrix, int order, string message)
    {
        var exception = Assert.Throws<NumericsArgumentException>(nameof(matrix), () => Create(matrix, order));
        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
    }
}
