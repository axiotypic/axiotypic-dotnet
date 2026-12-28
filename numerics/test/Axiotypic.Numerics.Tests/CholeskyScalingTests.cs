// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests <see cref="CholeskyFactorization"/> on matrices with diagonal entries below 1e-302, whose rows it scales. A
/// scale of 2⁻¹⁰⁷⁴ makes every whole number a multiple of the smallest positive double.
/// </summary>
public class CholeskyScalingTests
{
    private const string NotFinite = "All entries must be finite.";
    private const string NotPositiveDefinite = "The matrix must be positive definite.";
    private const string NotSymmetric = "The matrix must be symmetric.";

    private static ReadOnlyTensorSpan<double> View(double[] matrix) =>
        new(matrix, [(int)Math.Sqrt(matrix.Length), (int)Math.Sqrt(matrix.Length)]);

    private static double[] Create(double[] matrix) => CholeskyFactorization.Create(View(matrix)).GetL().ToRowMajor();

    private static (double[] Factor, int[] Permutation) CreatePivoted(double[] matrix)
    {
        var (factor, permutation) = CholeskyFactorization.CreatePivoted(View(matrix), 0);
        return (factor.GetL().ToRowMajor(), permutation);
    }

    private static bool Accepts(Action factor)
    {
        try
        {
            factor();
            return true;
        }
        catch (NumericsArgumentException)
        {
            return false;
        }
    }

    // Multiplies row and column i by two to the power of the given exponent.
    private static double[] ScaleRowsAndColumns(double[] matrix, int[] exponents) =>
        [.. matrix.Select((value, i) =>
            Math.ScaleB(value, exponents[i / exponents.Length] + exponents[i % exponents.Length]))];

    private static double[] ScaleRows(double[] matrix, int[] exponents) =>
        [.. matrix.Select((value, i) => Math.ScaleB(value, exponents[i / exponents.Length]))];

    // If row and column i of a matrix are multiplied by a power of two, so is row i of its factor, and no more. The
    // rounding is the same, because it does not depend on the exponents.
    private static void AssertScalesExactly(double[] matrix, int[] exponents)
    {
        var scaled = ScaleRowsAndColumns(matrix, exponents);
        Assert.Equal(ScaleRows(Create(matrix), exponents), Create(scaled));
        var (expected, expectedPermutation) = CreatePivoted(matrix);
        var (factor, permutation) = CreatePivoted(scaled);
        Assert.Equal(expectedPermutation, permutation);
        Assert.Equal(ScaleRows(expected, [.. permutation.Select(i => exponents[i])]), factor);
    }

    // Whole numbers, with diagonal entries of different sizes that exceed the sum of the others in the row.
    private static double[] CreateWholeNumbers(int order)
    {
        var rng = new Pcg64Dxsm((ulong)order);
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                matrix[i * order + j] = matrix[j * order + i] = Math.Floor(7 * rng.NextDouble()) - 3;
            }

            matrix[i * (order + 1)] = 3 * order + Math.Floor(order * rng.NextDouble());
        }

        return matrix;
    }

    private static double[] CreateDiagonal(int order, double value)
    {
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix[i * (order + 1)] = value;
        }

        return matrix;
    }

    private static void SetSymmetric(double[] matrix, int order, int row, int column, double value) =>
        matrix[row * order + column] = matrix[column * order + row] = value;

    [Theory]
    // The determinants are 1, 1 and 4.
    [InlineData(new double[] { 5, 8, 8, 13 }, true)]
    [InlineData(new double[] { 1134903170, 1836311903, 1836311903, 2971215073 }, true)]
    [InlineData(new double[] { 1, 1, 1, 1, 5, 1, 1, 1, 2 }, true)]
    // The determinants are -1 and -3.
    [InlineData(new double[] { 2, 3, 3, 4 }, false)]
    [InlineData(new double[] { 2, 1, 1, 1, 1, -1, 1, -1, 2 }, false)]
    public void TheDecisionDoesNotDependOnTheScale(double[] matrix, bool isPositiveDefinite)
    {
        foreach (var exponent in new[] { 0, -900, -1010, -1060, -1072, -1074 })
        {
            var scaled = Array.ConvertAll(matrix, value => Math.ScaleB(value, exponent));
            Assert.Equal(isPositiveDefinite, Accepts(() => Create(scaled)));
            Assert.Equal(isPositiveDefinite, Accepts(() => CreatePivoted(scaled)));
        }
    }

    [Theory]
    // A row of L with 32 or more entries uses a vectorized product, and an order of 72 or more uses blocks.
    [InlineData(3, 1, 2, 1, 3000)]
    [InlineData(40, 32, 33, 1, 500)]
    [InlineData(40, 32, 33, 1e300, 500)]
    [InlineData(40, 32, 33, double.Epsilon, 500)]
    [InlineData(100, 50, 90, 1, 200)]
    [InlineData(100, 50, 90, 1e300, 200)]
    [InlineData(100, 50, 90, double.Epsilon, 200)]
    public void DecisionsAgreeWithWholeNumberArithmetic(int order, int second, int third, double otherDiagonal,
        int count)
    {
        // The three given rows, counting row 0, hold a small matrix. The others have only a diagonal entry.
        var rng = new Pcg64Dxsm(344);
        int[] rows = [0, second, third];
        var matrix = CreateDiagonal(order, otherDiagonal);
        var accepted = 0;
        for (var tested = 0; tested < count;)
        {
            var (a, d, f) = (Next(1, 12), Next(1, 12), Next(0, 12));
            var (b, c, e) = (Next(-6, 6), Next(-6, 6), Next(-6, 6));
            var minor = a * d - b * b;
            var determinant = f * minor - a * e * e + 2 * b * c * e - c * c * d;
            if (determinant == 0)
            {
                // Rounding decides at every scale.
                continue;
            }

            long[] block = [a, b, c, b, d, e, c, e, f];
            for (var i = 0; i < block.Length; i++)
            {
                matrix[rows[i / 3] * order + rows[i % 3]] = block[i] * double.Epsilon;
            }

            var expected = minor > 0 && determinant > 0;
            Assert.Equal(expected, Accepts(() => Create(matrix)));
            Assert.Equal(expected, Accepts(() => CreatePivoted(matrix)));
            accepted += expected ? 1 : 0;
            tested++;
        }

        Assert.InRange(accepted, count / 5, 4 * count / 5);

        long Next(int least, int most) => least + (long)Math.Floor((most - least + 1) * rng.NextDouble());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(31)]
    [InlineData(40)]
    [InlineData(71)]
    [InlineData(100)]
    [InlineData(150)]
    public void TheFactorKeepsItsDigits(int order)
    {
        // The diagonal entries of the smallest matrix are small multiples of the smallest number. Those of the largest
        // are up to 2e-305.
        var matrix = CreateWholeNumbers(order);
        foreach (var exponent in new[] { -537, -532, -512 })
        {
            AssertScalesExactly(matrix, [.. Enumerable.Repeat(exponent, order)]);
        }

        // Rows of very different sizes, some of which need no scaling.
        AssertScalesExactly(matrix, [.. Enumerable.Range(0, order).Select(i => i % 5 == 3 ? -537 : 0)]);
        AssertScalesExactly(matrix,
            [.. Enumerable.Range(0, order).Select(i => i % 2 == 0 ? i * 7 % 25 - 537 : i * 389 % 960 - 480)]);
    }

    [Theory]
    [InlineData(35, -505)]
    [InlineData(120, -506)]
    public void TheFactorIsAccurateIfTheDiagonalCrossesTheLimitForScaling(int order, int exponent)
    {
        // Rounding below the normal range can change the last digit of a small entry in the rows that are not scaled.
        var matrix = CreateWholeNumbers(order);
        int[] exponents = [.. Enumerable.Repeat(exponent, order)];
        var scaled = ScaleRowsAndColumns(matrix, exponents);
        Assert.Contains(Enumerable.Range(0, order), i => scaled[i * (order + 1)] < 1e-302);
        Assert.Contains(Enumerable.Range(0, order), i => scaled[i * (order + 1)] > 1e-302);
        AssertClose(Create(matrix), Create(scaled));
        var (expected, expectedPermutation) = CreatePivoted(matrix);
        var (factor, permutation) = CreatePivoted(scaled);
        Assert.Equal(expectedPermutation, permutation);
        AssertClose(expected, factor);

        void AssertClose(double[] expected, double[] actual) => Assert.All(ScaleRows(expected, exponents).Zip(actual),
            pair => Assert.Equal(pair.First, pair.Second, Math.ScaleB(1e-14, exponent)));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(40)]
    [InlineData(100)]
    public void BothTrianglesOfTheFactorAreScaledBack(int order)
    {
        // The two halves of the solve read different triangles. Only every third row needs scaling.
        int[] exponents = [.. Enumerable.Range(0, order).Select(i => i % 3 == 1 ? -537 : 0)];
        var matrix = ScaleRowsAndColumns(CreateWholeNumbers(order), exponents);
        var sums = new double[order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                // The solution is a whole number divided by the scale of its row.
                sums[i] += Math.ScaleB(matrix[i * order + j], -exponents[j]) * (j % 7 - 3);
            }
        }

        AssertSolves(CholeskyFactorization.Create(View(matrix)), [.. Enumerable.Range(0, order)]);
        var (factor, permutation) = CholeskyFactorization.CreatePivoted(View(matrix), 0);
        AssertSolves(factor, permutation);

        void AssertSolves(CholeskyFactorization factor, int[] permutation)
        {
            var solution = factor.Solve(Array.ConvertAll(permutation, i => sums[i]));
            Assert.All(permutation.Zip(solution),
                pair => Assert.Equal(pair.First % 7 - 3, Math.ScaleB(pair.Second, exponents[pair.First]), 1e-13));
        }
    }

    [Fact]
    public void AnEntryOfTheFactorBelowTheRangeIsRoundedOnce()
    {
        // The entry below the diagonal is 7 / 5 times the smallest number. If it is first rounded to a multiple of half
        // that number, it is halfway between one and two.
        const double Tiny = double.Epsilon;
        double[] matrix = [25, 7 * Tiny, 7 * Tiny, Tiny];
        Assert.Equal([5, 0, Tiny, Math.ScaleB(1, -537)], Create(matrix));
        Assert.Equal([5, 0, Tiny, Math.ScaleB(1, -537)], CreatePivoted(matrix).Factor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(20)]
    public void TheFaultOfAnInvalidMatrixDoesNotDependOnTheScale(int exponent)
    {
        // After the first pivot, the ratios of rows 1 and 2 are 0.21875 and 0.234375. If the first is rounded to 0.25,
        // row 1 is the next pivot instead, and the division by its root overflows.
        var share = Math.ScaleB(5, -538);
        double[] matrix = [1, share, 1.75, share, 8 * double.Epsilon, 6e146, 1.75, 6e146, 4];
        AssertRejected(ScaleRowsAndColumns(matrix, [0, exponent, 0]), NotPositiveDefinite,
            "No remaining diagonal exceeds the relative tolerance at pivot 2.");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(100)]
    public void AMatrixThatOverflowsWhenItIsScaledGivesTheFaultOfTheUnscaledMatrix(int order)
    {
        const string TooSmall = "No remaining diagonal exceeds the relative tolerance at pivot ";
        var matrix = CreateDiagonal(order, 1);
        matrix[order + 1] = double.Epsilon;

        // The division by the root of the first pivot does not overflow. Row 1 has nothing left, so it comes last.
        SetSymmetric(matrix, order, 0, 1, 1e200);
        AssertRejected(matrix, NotPositiveDefinite, $"{TooSmall}{order - 1}.");
        SetSymmetric(matrix, order, 0, 1, double.MaxValue);
        AssertRejected(matrix, NotPositiveDefinite, $"{TooSmall}{order - 1}.");

        // A later pivot needs an entry that is not valid.
        SetSymmetric(matrix, order, 2, 3, double.NaN);
        AssertRejected(matrix, NotFinite, NotFinite);
        SetSymmetric(matrix, order, 2, 3, 0);
        matrix[2 * order + 3] = 1;
        AssertRejected(matrix, NotPositiveDefinite, NotSymmetric);

        // Row 1 is the pivot, and the division by its root overflows.
        matrix = CreateDiagonal(order, 1);
        matrix[order + 1] = double.Epsilon;
        SetSymmetric(matrix, order, 1, 2, 1e200);
        AssertRejected(matrix, NotPositiveDefinite, NotPositiveDefinite);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(100)]
    public void AnInvalidMatrixOfTinyEntriesIsRejected(int order)
    {
        const double Tiny = double.Epsilon;
        var matrix = CreateDiagonal(order, 4 * Tiny);
        matrix[4 * order + 3] = Tiny;
        AssertRejected(matrix, NotSymmetric, NotSymmetric);
        matrix[4 * order + 3] = double.NaN;
        AssertRejected(matrix, NotFinite, NotFinite);

        // Rows 1 and 2 share something with row 0, so they are the last pivots. The fault in the last rows comes first.
        matrix = CreateDiagonal(order, 4 * Tiny);
        SetSymmetric(matrix, order, 0, 1, 2 * Tiny);
        SetSymmetric(matrix, order, 0, 2, 2 * Tiny);
        SetSymmetric(matrix, order, 1, 2, double.NaN);
        AssertRejected(matrix, NotFinite, NotFinite);
        matrix[^2] = Tiny;
        AssertRejected(matrix, NotFinite, NotSymmetric);

        // Rows 0 and 1 need no scales. With its mirror image, their part of L is not positive definite, but A is until row 4.
        matrix = CreateDiagonal(order, 10);
        matrix[0] = 4;
        SetSymmetric(matrix, order, 0, 1, 6);
        matrix[2 * (order + 1)] = Tiny;
        matrix[4 * order + 3] = 1;
        AssertRejected(matrix, NotSymmetric, NotSymmetric);

        matrix = CreateDiagonal(order, 4 * Tiny);
        foreach (var diagonal in new[] { 0, -0.0, -Tiny, -1 })
        {
            matrix[2 * (order + 1)] = diagonal;
            AssertRejected(matrix, NotPositiveDefinite, "The diagonal must be positive.");
        }
    }

    private static void AssertRejected(double[] matrix, string message, string pivotedMessage)
    {
        var exception = Assert.Throws<NumericsArgumentException>(nameof(matrix), () => Create(matrix));
        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
        exception = Assert.Throws<NumericsArgumentException>(nameof(matrix), () => CreatePivoted(matrix));
        Assert.StartsWith(pivotedMessage, exception.Message, StringComparison.Ordinal);

        // Each triangle of a symmetric matrix has the same fault, whatever the other one holds.
        var order = (int)Math.Sqrt(matrix.Length);
        if (matrix.Where((value, i) => !value.Equals(matrix[i % order * order + i / order])).Any())
        {
            return;
        }

        foreach (var triangle in Enum.GetValues<Triangle>())
        {
            double[] half = [.. matrix.Select((value, i) => i / order == i % order
                || i / order > i % order == (triangle == Triangle.Lower) ? value : double.NaN)];
            exception = Assert.Throws<NumericsArgumentException>(nameof(matrix),
                () => CholeskyFactorization.CreatePivoted(View(half), 0, triangle));
            Assert.StartsWith(pivotedMessage, exception.Message, StringComparison.Ordinal);
        }
    }
}
