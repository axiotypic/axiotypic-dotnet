// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests the methods of <see cref="CholeskyFactorization"/> that report a matrix that is not positive definite as a
/// result.
/// </summary>
public sealed class CholeskyTryCreateTests
{
    // From order 72 the factorization uses blocks.
    public static TheoryData<int> Orders => [1, 5, 71, 72, 100];

    // The last scale is below the diagonal entries that the factorization takes without scales.
    public static MatrixTheoryData<int, int, double> Pivots => new([71, 100], [0, 1, 27, 28, 70],
        [1, Math.ScaleB(1, -1020)]);

    // The matrix is A = n I + 1, so each pivot is above n. It is symmetric, with whole numbers.
    private static double[] CreateMatrix(int order, double scale = 1) =>
        [.. Enumerable.Range(0, order * order).Select(i => scale * (i % (order + 1) == 0 ? order + 1 : 1))];

    private static ReadOnlyTensorSpan<double> View(double[] matrix, int order) => new(matrix, [order, order]);

    private static void AssertNotPositiveDefinite(double[] matrix, int order)
    {
        Assert.False(CholeskyFactorization.TryCreate(View(matrix, order), out var factor));
        Assert.Null(factor);
        foreach (var triangle in new[] { Triangle.Lower, Triangle.Upper })
        {
            Assert.False(CholeskyFactorization.TryCreate(View(matrix, order), triangle, out factor));
            Assert.Null(factor);
        }

        Assert.Throws<NumericsArgumentException>(nameof(matrix), () => CholeskyFactorization.Create(View(matrix, order)));
    }

    private static void AssertInvalid(string message, double[] matrix, int order)
    {
        // An error leaves the caller's variable as it was.
        var existing = CholeskyFactorization.Create(View([1], 1));
        var factor = existing;
        var exception = Assert.Throws<NumericsArgumentException>(nameof(matrix),
            () => CholeskyFactorization.TryCreate(View(matrix, order), out factor));
        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
        Assert.Same(existing, factor);
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void APositiveDefiniteMatrixGivesTheFactorOfCreate(int order)
    {
        var matrix = CreateMatrix(order);
        var expected = CholeskyFactorization.Create(View(matrix, order));
        Assert.True(CholeskyFactorization.TryCreate(View(matrix, order), out var factor));
        Assert.Equal(expected.GetL().ToRowMajor(), factor.GetL().ToRowMajor());
        Assert.Equal(expected.EstimateReciprocalConditionNumber(), factor.EstimateReciprocalConditionNumber());
        Assert.Equal(CreateMatrix(order), matrix);

        // The entry above the diagonal belongs to the triangle that is not read.
        if (order > 1)
        {
            matrix[1] = double.NaN;
        }

        Assert.True(CholeskyFactorization.TryCreate(View(matrix, order), Triangle.Lower, out factor));
        Assert.Equal(expected.GetL().ToRowMajor(), factor.GetL().ToRowMajor());
    }

    [Theory]
    [MemberData(nameof(Pivots))]
    public void AMatrixThatIsNotPositiveDefiniteGivesNoFactor(int order, int pivot, double scale)
    {
        var matrix = CreateMatrix(order, scale);
        matrix[pivot * (order + 1)] = 0;
        AssertNotPositiveDefinite(matrix, order);
        matrix[pivot * (order + 1)] = -scale;
        AssertNotPositiveDefinite(matrix, order);
    }

    [Fact]
    public void ASingularMatrixGivesNoFactor()
    {
        // The factor is (1, 0), (2, 0), without rounding.
        AssertNotPositiveDefinite([1, 2, 2, 4], 2);
        Assert.True(CholeskyFactorization.TryCreate(View([1, 2, 2, 5], 2), out var factor));
        Assert.Equal([1, 0, 2, 1], factor.GetL().ToRowMajor());
    }

    [Theory]
    [InlineData(3)]
    [InlineData(100)]
    public void AnEntryOfTheFactorThatWouldOverflowGivesNoFactor(int order)
    {
        var matrix = CreateMatrix(order);
        matrix[0] = double.Epsilon;
        matrix[1] = matrix[order] = double.MaxValue;
        AssertNotPositiveDefinite(matrix, order);

        // The row after the failed one is not symmetric.
        matrix[2 * order + 1]++;
        AssertInvalid("The matrix must be symmetric.", matrix, order);
    }

    [Theory]
    [InlineData(71, 50, 40)]
    [InlineData(71, 50, 60)]
    [InlineData(71, 0, 70)]
    [InlineData(100, 50, 40)]
    [InlineData(100, 50, 60)]
    [InlineData(100, 0, 99)]
    public void AMatrixThatIsNotSymmetricIsAnErrorWhereverItsPivotFails(int order, int pivot, int row)
    {
        // Below order 72, a small diagonal entry stops the first pass before its pivot, and another one fails at a pivot.
        foreach (var diagonal in new[] { -1, 0.01 })
        {
            var matrix = CreateMatrix(order);
            matrix[pivot * (order + 1)] = diagonal;
            Assert.False(CholeskyFactorization.TryCreate(View(matrix, order), out _));
            matrix[row * order + 2]++;
            AssertInvalid("The matrix must be symmetric.", matrix, order);

            // One triangle has no such error.
            Assert.False(CholeskyFactorization.TryCreate(View(matrix, order), Triangle.Lower, out _));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-1)]
    public void ASmallMatrixThatIsNotSymmetricIsAnError(double diagonal) =>
        AssertInvalid("The matrix must be symmetric.", [diagonal, 0, 1, 1], 2);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnEntryThatIsNotFiniteIsAnErrorAfterAFailedPivot(double value)
    {
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.TryCreate(View([-1, 0, 0, value], 2), out _));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.TryCreate(View([-1, 0, 0, value], 2), Triangle.Upper, out _));
    }

    [Fact]
    public void AnInvalidShapeOrTriangleIsAnError()
    {
        double[] values = [1, 0, 0, 1, 0, 0];
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(values, [2, 3]), out _));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => CholeskyFactorization.TryCreate(ReadOnlyTensorSpan<double>.Empty, out _));
        Assert.Throws<NumericsArgumentException>("matrix", () =>
            CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(values, [2, 3]), Triangle.Lower, out _));
        Assert.Throws<ArgumentOutOfRangeException>("triangle", () =>
            CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>([1.0], [1, 1]), (Triangle)2, out _));
    }
}
