// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests <see cref="CholeskyFactorization.GetInverse"/> and <see cref="LuFactorization.GetInverse"/>, which find 32 columns
/// at a time.
/// </summary>
public sealed class InverseTests
{
    public static TheoryData<int> Orders => [1, 2, 3, 31, 32, 33, 64, 67];

    private static ReadOnlyTensorSpan<double> View(double[] matrix, int order) => new(matrix, [order, order]);

    private static double[] CreateRandom(int order)
    {
        var rng = new Pcg64Dxsm((ulong)order);
        return [.. Enumerable.Range(0, order * order).Select(_ => 2 * rng.NextDouble() - 1)];
    }

    // X Xᵀ + I for a random X, with triangles that agree exactly.
    private static double[] CreatePositiveDefinite(int order)
    {
        var root = View(CreateRandom(order), order);
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix[i * order + i] = 1;
        }

        Matrix.SymmetricRankK(root, new TensorSpan<double>(matrix, [order, order]), 1, 1, transpose: true);
        return matrix;
    }

    private static void AssertInverse(double[] matrix, NumericMatrix<double> inverse, double tolerance)
    {
        var order = inverse.RowCount;
        Assert.Equal(order, inverse.ColumnCount);
        var product = new NumericMatrix<double>(order, order);
        Matrix.Multiply(View(matrix, order), inverse.AsReadOnlyTensorSpan(), product.AsTensorSpan());
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                Assert.Equal(i == j ? 1 : 0, product[i, j], tolerance);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void CholeskyInverseIsExactForWholeNumbers(int order)
    {
        // For L with ones on its diagonal and -1 below each of them, every entry on or below the diagonal of L⁻¹ is one.
        // The entry (i, j) of L⁻ᵀ L⁻¹ counts the rows from the larger index on. No step rounds.
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix[i * order + i] = i == 0 ? 1 : 2;
            if (i > 0)
            {
                matrix[i * order + i - 1] = matrix[(i - 1) * order + i] = -1;
            }
        }

        var inverse = CholeskyFactorization.Create(View(matrix, order)).GetInverse();
        Assert.Equal((order, order), (inverse.RowCount, inverse.ColumnCount));
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                Assert.Equal(order - Math.Max(i, j), inverse[i, j]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void CholeskyInverseIsSymmetricAndMultipliesToTheIdentity(int order)
    {
        var matrix = CreatePositiveDefinite(order);
        var inverse = CholeskyFactorization.Create(View(matrix, order)).GetInverse();
        AssertInverse(matrix, inverse, 1e-12);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                Assert.Equal(inverse[i, j], inverse[j, i]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void LuInverseIsTheSolutionForTheIdentity(int order)
    {
        var matrix = CreateRandom(order);
        var lu = LuFactorization.Create(View(matrix, order));
        var inverse = lu.GetInverse();
        AssertInverse(matrix, inverse, 1e-10);
        var solution = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            solution[i * order + i] = 1;
        }

        lu.SolveMany(View(solution, order), new TensorSpan<double>(solution, [order, order]));
        Assert.Equal(solution, inverse.ToRowMajor());
    }

    [Fact]
    public void LuInverseRestoresTheOrderOfTheRows()
    {
        var lu = LuFactorization.Create(View([0, 0, 4, 2, 0, 0, 0, 8, 0], 3));
        Assert.Equal<double[]>([0, 0.5, 0, 0, 0, 0.125, 0.25, 0, 0], lu.GetInverse().ToRowMajor());
    }

    [Fact]
    public void PivotedCholeskyInverseHasTheOrderOfThePermutation()
    {
        const int order = 40;
        var matrix = CreatePositiveDefinite(order);
        var (factor, permutation) = CholeskyFactorization.CreatePivoted(View(matrix, order), 0);
        Assert.NotEqual(Enumerable.Range(0, order), permutation);
        var pivoted = factor.GetInverse();
        var inverse = new NumericMatrix<double>(order, order);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                inverse[permutation[i], permutation[j]] = pivoted[i, j];
            }
        }

        AssertInverse(matrix, inverse, 1e-12);
    }

    // Multiplies the entries by powers of two from 2⁻⁵⁰⁰ to 2⁵⁰⁰, one for each row or column. That rounds
    // nothing.
    private static double[] ChangeUnits(ReadOnlySpan<double> matrix, int order, bool rows, bool columns)
    {
        static int Exponent(int i) => 100 * (i % 11) - 500;
        var result = new double[matrix.Length];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                var exponent = (rows ? Exponent(i) : 0) + (columns ? Exponent(j) : 0);
                result[i * order + j] = Math.ScaleB(matrix[i * order + j], exponent);
            }
        }

        return result;
    }

    [Fact]
    public void InversesKeepTheirDigitsForVeryDifferentUnits()
    {
        // A change of the units of the rows or columns of the inverse undoes one of the columns or rows of the matrix.
        const int order = 40;
        var matrix = CreatePositiveDefinite(order);
        var expected = CholeskyFactorization.Create(View(matrix, order)).GetInverse().ToRowMajor();
        var changed = ChangeUnits(matrix, order, rows: true, columns: true);
        var inverse = CholeskyFactorization.Create(View(changed, order)).GetInverse().ToRowMajor();
        Assert.Equal(expected, ChangeUnits(inverse, order, rows: true, columns: true));

        // Other units for the rows could change the pivots.
        expected = LuFactorization.Create(View(matrix, order)).GetInverse().ToRowMajor();
        changed = ChangeUnits(matrix, order, rows: false, columns: true);
        inverse = LuFactorization.Create(View(changed, order)).GetInverse().ToRowMajor();
        Assert.Equal(expected, ChangeUnits(inverse, order, rows: true, columns: false));
    }

    [Fact]
    public void CholeskyInverseKeepsATinyIntermediateUntilTheSecondSolve()
    {
        // The first column of L⁻¹ ends in -2⁻¹¹³⁵. Dividing by the second diagonal brings it back into range.
        var cross = Math.ScaleB(1, -560);
        double[] matrix = [Math.ScaleB(1, 900), cross, cross, Math.ScaleB(1, -650)];
        var inverse = CholeskyFactorization.Create(View(matrix, 2)).GetInverse();

        Assert.Equal(Math.ScaleB(-1, -810), inverse[1, 0]);
        Assert.Equal(inverse[1, 0], inverse[0, 1]);
        AssertInverse(matrix, inverse, 0d);
    }

    [Fact]
    public void LuInverseKeepsATinyIntermediateAcrossTheTwoSolves()
    {
        // The two multipliers of L are 2⁻⁵⁵⁰. Their product in L⁻¹ underflows before division by 2⁻¹⁰⁰⁰.
        double[] matrix =
        [
            Math.ScaleB(1, 500), 0, 0,
            Math.ScaleB(1, -50), 1, 0,
            0, Math.ScaleB(1, -550), Math.ScaleB(1, -1000),
        ];
        var inverse = LuFactorization.Create(View(matrix, 3)).GetInverse();

        Assert.Equal(Math.ScaleB(1, -100), inverse[2, 0]);
        Assert.Equal(Math.ScaleB(-1, 450), inverse[2, 1]);
        Assert.Equal(Math.ScaleB(1, 1000), inverse[2, 2]);
    }

    [Fact]
    public void LuInverseKeepsATinyEntryUntilTheUpperSolveFinishes()
    {
        // In the one-column tail, x[31] rounds to zero but the first row still needs its value, -2⁻¹²⁰⁰.
        const int order = 33;
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix[i * order + i] = 1;
        }

        matrix[0] = Math.ScaleB(1, -900);
        matrix[31] = matrix[31 * order + 32] = Math.ScaleB(1, -200);
        matrix[31 * order + 31] = matrix[32 * order + 32] = Math.ScaleB(1, 500);
        var inverse = LuFactorization.Create(View(matrix, order)).GetInverse();

        Assert.Equal(0d, inverse[31, 32]);
        Assert.Equal(Math.ScaleB(1, -500), inverse[0, 32]);
    }

    [Fact]
    public void BothInversesRecoverTheCornersOfAWellConditionedMatrix()
    {
        // After dividing by d, the off-diagonals are 2⁻⁶⁵⁰. Each corner of the inverse rounds to (2⁻⁶⁵⁰)² / d.
        var d = Math.ScaleB(1, -300);
        var t = Math.ScaleB(1, -950);
        var matrix = View([d, t, 0, t, d, t, 0, t, d], 3);
        var cholesky = CholeskyFactorization.Create(matrix).GetInverse();
        var lu = LuFactorization.Create(matrix).GetInverse();
        var expected = Math.ScaleB(1, -1000);

        Assert.Equal(expected, cholesky[0, 2]);
        Assert.Equal(expected, cholesky[2, 0]);
        Assert.Equal(expected, lu[0, 2]);
        Assert.Equal(expected, lu[2, 0]);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void LuInverseAllowsAnIntermediateLargerThanDoubleMaxValue()
    {
        // Elimination doubles the last column on each step, starting at 1/16. Forward substitution
        // for the first column ends at 2¹⁰²⁴. The last pivot is 2¹⁰²¹, so the quotient is exactly 8.
        const int order = 1026;
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            var row = matrix.AsSpan(i * order, order);
            row[..i].Fill(-1);
            row[i] = 1;
            row[^1] = 1.0 / 16;
        }

        var inverse = LuFactorization.Create(View(matrix, order)).GetInverse();
        Assert.Equal(8d, inverse[order - 1, 0]);
        Assert.Equal(4d, inverse[order - 1, 1]);
        Assert.Equal(0.5, inverse[0, 0]);
    }

    [Fact]
    public void ChangingAnInverseDoesNotChangeTheFactorization()
    {
        double[] matrix = [4, 2, 2, 5];
        double[] expected = [0.3125, -0.125, -0.125, 0.25];
        var cholesky = CholeskyFactorization.Create(View(matrix, 2));
        var lu = LuFactorization.Create(View(matrix, 2));
        cholesky.GetInverse().AsTensorSpan().Clear();
        lu.GetInverse().AsTensorSpan().Clear();
        Assert.Equal(expected, cholesky.GetInverse().ToRowMajor());
        Assert.Equal(expected, lu.GetInverse().ToRowMajor());
    }

    [Fact]
    public void LuInverseRequiresASquareMatrixWithNonzeroPivots()
    {
        var wide = LuFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5, 6], [2, 3]));
        Assert.Throws<InvalidOperationException>(() => wide.GetInverse());
        var singular = LuFactorization.Create(View([1, 2, 2, 4], 2));
        Assert.True(singular.HasZeroPivot);
        Assert.Throws<InvalidOperationException>(() => singular.GetInverse());
    }

    [Fact]
    public void AnEntryBeyondTheRangeOfDoublePrecisionThrows()
    {
        double[] matrix = [1, 0, 0, double.Epsilon];
        var cholesky = CholeskyFactorization.Create(View(matrix, 2));
        Assert.Throws<OverflowException>(() => cholesky.GetInverse());
        var lu = LuFactorization.Create(View(matrix, 2));
        Assert.Throws<OverflowException>(() => lu.GetInverse());
    }
}
