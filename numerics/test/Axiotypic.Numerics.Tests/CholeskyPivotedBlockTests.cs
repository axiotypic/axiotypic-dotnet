// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.TestNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests <see cref="CholeskyFactorization.CreatePivoted{T}(in ReadOnlyTensorSpan{T}, double)"/> on each side of order
/// 72, from which it uses blocks of 48 columns. The first takes from 48 to 71, so that a multiple of 24 is left.
/// </summary>
public class CholeskyPivotedBlockTests
{
    private const double Tolerance = 1e-12;
    private const string NotFinite = "All entries must be finite.";
    private const string NotSymmetric = "The matrix must be symmetric.";

    public static TheoryData<int> Orders => [1, 24, 47, 48, 71, 72, 73, 95, 96, 97, 119, 120, 121, 144, 191, 260];

    // The documented method, one column at a time. Blocks must not change a single bit of it.
    private static (double[] Factor, int[] Permutation) FactorByColumns(double[] matrix, int order, double tolerance)
    {
        var permutation = Enumerable.Range(0, order).ToArray();
        var factor = new double[order * order];
        var residuals = permutation.Select(i => matrix[i * (order + 1)]).ToArray();
        for (var k = 0; k < order; k++)
        {
            var pivot = -1;
            var best = tolerance;
            for (var i = k; i < order; i++)
            {
                var ratio = residuals[permutation[i]] / matrix[permutation[i] * (order + 1)];
                if (ratio > best)
                {
                    (pivot, best) = (i, ratio);
                }
            }

            Assert.True(pivot >= 0);
            (permutation[k], permutation[pivot]) = (permutation[pivot], permutation[k]);
            for (var j = 0; j < k; j++)
            {
                (factor[k * order + j], factor[pivot * order + j]) = (factor[pivot * order + j], factor[k * order + j]);
            }

            var root = Math.Sqrt(residuals[permutation[k]]);
            factor[k * (order + 1)] = root;
            for (var i = k + 1; i < order; i++)
            {
                var sum = matrix[permutation[i] * order + permutation[k]];
                for (var j = 0; j < k; j++)
                {
                    sum = Math.FusedMultiplyAdd(-factor[k * order + j], factor[i * order + j], sum);
                }

                var entry = factor[i * order + k] = sum / root;
                ref var residual = ref residuals[permutation[i]];
                residual = Math.FusedMultiplyAdd(-entry, entry, residual);
            }
        }

        return (factor, permutation);
    }

    private static (CholeskyFactorization Factor, int[] Permutation) Create(double[] matrix, int order,
        double tolerance = Tolerance) =>
        CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<double>(matrix, [order, order]), tolerance);

    private static void AssertMatchesTheDocumentedMethod(double[] matrix, int order)
    {
        var (expected, expectedPermutation) = FactorByColumns(matrix, order, Tolerance);
        var (factor, permutation) = Create(matrix, order);
        Assert.Equal(expectedPermutation, permutation);
        Assert.Equal(expected, factor.GetL().ToRowMajor());
    }

    // Covariances of points on a line, plus a little noise. Both ends are alike, so many pivots are nearly tied.
    private static double[] CreateCovariances(int order)
    {
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                var distance = (i - j) / (0.1 * order);
                matrix[i * order + j] = Math.Exp(-0.5 * distance * distance) + (i == j ? 1e-4 : 0);
            }
        }

        return matrix;
    }

    // Whole numbers, with a constant diagonal that exceeds the sum of the others in its row.
    private static double[] CreateWholeNumbers(int order)
    {
        var rng = new Pcg64Dxsm((ulong)order);
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                matrix[i * order + j] = matrix[j * order + i] = Math.Floor(5 * rng.NextDouble()) - 2;
            }

            matrix[i * (order + 1)] = 2 * order;
        }

        return matrix;
    }

    private static double[] CreateIdentity(int order)
    {
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix[i * (order + 1)] = 1;
        }

        return matrix;
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void BlocksDoNotChangeTheFactorOrThePermutation(int order)
    {
        AssertMatchesTheDocumentedMethod(CreateCovariances(order), order);
        var matrix = CreateWholeNumbers(order);
        AssertMatchesTheDocumentedMethod(matrix, order);

        // The pivot test divides by the diagonal, so it must follow each exchange of rows.
        for (var i = 0; i < matrix.Length; i++)
        {
            matrix[i] = Math.ScaleB(matrix[i], i / order % 9 + i % order % 9 - 8);
        }

        AssertMatchesTheDocumentedMethod(matrix, order);
    }

    [Fact]
    public void ALargeMatrixIsUpdatedInMoreThanOneGroupOfColumns()
    {
        const int Order = 580;
        AssertMatchesTheDocumentedMethod(CreateWholeNumbers(Order), Order);
    }

    [Theory]
    [InlineData(-1074)]
    [InlineData(-1040)]
    [InlineData(1000)]
    public void TheFactorNearTheLimitsOfTheRangeHasTheSameDigits(int exponent)
    {
        // At the lowest scale the entries are small multiples of the smallest number, so nearly every step would round
        // if the matrix were factored as it is.
        const int Order = 121;
        var matrix = CreateWholeNumbers(Order);
        var (expected, expectedPermutation) = FactorByColumns(matrix, Order, Tolerance);
        var (factor, permutation) = Create(Array.ConvertAll(matrix, value => Math.ScaleB(value, exponent)), Order);
        Assert.Equal(expectedPermutation, permutation);
        Assert.Equal(Array.ConvertAll(expected, value => Math.ScaleB(value, exponent / 2)), factor.GetL().ToRowMajor());
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void BothTrianglesHoldTheFactorInItsFinalOrder(int order)
    {
        // The two halves of the solve read different triangles.
        var matrix = CreateWholeNumbers(order);
        var (factor, permutation) = Create(matrix, order);
        var expected = permutation.Select(i => (double)(i % 7 - 3)).ToArray();
        var rightHandSide = new double[order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                rightHandSide[i] += matrix[permutation[i] * order + permutation[j]] * expected[j];
            }
        }

        Assert.All(factor.Solve(rightHandSide).Zip(expected), pair => Assert.Equal(pair.Second, pair.First, 1e-13));
    }

    [Fact]
    public void TheFirstRowIsChosenOnEveryTie()
    {
        const int Order = 150;
        var (factor, permutation) = Create(CreateIdentity(Order), Order);
        Assert.Equal(Enumerable.Range(0, Order), permutation);
        Assert.Equal(CreateIdentity(Order), factor.GetL().ToRowMajor());
    }

    [Fact]
    public void OtherLayoutsAndTypesGiveTheSameFactor()
    {
        const int Order = 121;
        var matrix = CreateWholeNumbers(Order);
        var (expected, expectedPermutation) = Create(matrix, Order);
        var padded = new double[2 * Order * (Order + 3)];
        Array.Fill(padded, double.NaN);
        var spaced = (double[])padded.Clone();
        for (var i = 0; i < Order; i++)
        {
            for (var j = 0; j < Order; j++)
            {
                padded[i * (Order + 3) + j] = spaced[2 * (i * (Order + 3) + j)] = matrix[i * Order + j];
            }
        }

        var original = (double[])padded.Clone();
        Check(CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>(padded, [Order, Order], [Order + 3, 1]), Tolerance));
        Assert.Equal(original, padded);
        Check(CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>(spaced, [Order, Order], [2 * (Order + 3), 2]), Tolerance));
        Check(CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<float>(Array.ConvertAll(matrix, value => (float)value), [Order, Order]), Tolerance));
        Check(CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<int>(Array.ConvertAll(matrix, value => (int)value), [Order, Order]), Tolerance));

        void Check((CholeskyFactorization Factor, int[] Permutation) actual)
        {
            Assert.Equal(expectedPermutation, actual.Permutation);
            Assert.Equal(expected.GetL().ToRowMajor(), actual.Factor.GetL().ToRowMajor());
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(60, 80)]
    [InlineData(80, 60)]
    [InlineData(99, 98)]
    public void AnInvalidEntryIsRejected(int row, int column)
    {
        const int Order = 100;
        foreach (var value in new[] { double.NaN, double.PositiveInfinity })
        {
            var matrix = CreateIdentity(Order);
            matrix[row * Order + column] = value;
            AssertRejected(matrix, Order, NotFinite);
            matrix[column * Order + row] = value;
            AssertRejected(matrix, Order, NotFinite);
        }

        var asymmetric = CreateIdentity(Order);
        asymmetric[row * Order + column] = double.Epsilon;
        AssertRejected(asymmetric, Order, NotSymmetric);
    }

    [Theory]
    [InlineData(3, 9)]
    [InlineData(30, 80)]
    [InlineData(80, 99)]
    public void AMatrixWhoseFactorWouldOverflowIsRejected(int row, int column)
    {
        const int Order = 100;
        var matrix = CreateIdentity(Order);
        matrix[row * (Order + 1)] = 1e-300;
        matrix[row * Order + column] = matrix[column * Order + row] = 1e200;
        AssertRejected(matrix, Order, "The matrix must be positive definite.");
    }

    [Fact]
    public void TheFirstFaultInTheOrderOfThePivotsIsReported()
    {
        // The pivots of an identity matrix are in order. The second block starts at column 52.
        const int Order = 100;
        var matrix = CreateIdentity(Order);
        matrix[70 * Order + 90] = double.NaN;
        matrix[60 * Order + 95] = 1;
        AssertRejected(matrix, Order, NotSymmetric);
        matrix[20 * Order + 99] = double.NaN;
        AssertRejected(matrix, Order, NotFinite);

        // Rows 5, 60 and 80 are equal. The last two have nothing left after the first, so no pivot remains at step 98.
        // The entries that they share are not needed until then, so their faults go unnoticed.
        matrix = CreateIdentity(Order);
        foreach (var (i, j) in new[] { (5, 60), (5, 80), (60, 80) })
        {
            matrix[i * Order + j] = matrix[j * Order + i] = 1;
        }

        const string TooSmall = "No remaining diagonal exceeds the relative tolerance at pivot 98.";
        AssertRejected(matrix, Order, TooSmall);
        matrix[60 * Order + 80] = double.NaN;
        AssertRejected(matrix, Order, TooSmall);
        matrix[80 * (Order + 1)] = 0;
        AssertRejected(matrix, Order, "The diagonal must be positive.");
    }

    [Fact]
    public void AFaultBetweenTheLastTwoPivotsIsReportedAfterTheOthersPass()
    {
        // The other pivots pass only if every earlier product is subtracted, although the matrix is not valid.
        const int Order = 100;
        var matrix = CreateCovariances(Order);
        var (_, permutation) = Create(matrix, Order);
        matrix[permutation[^1] * Order + permutation[^2]] = double.NaN;
        AssertRejected(matrix, Order, NotFinite);
    }

    [Fact]
    public void AFailedConversionIsReportedOnlyWhenAPivotNeedsTheEntry()
    {
        // The conversion of this number to double throws for 2, and declines 3. No type in .NET does either.
        static Exception? Factor(int[] entries, Triangle? triangle = null) => Record.Exception(() =>
        {
            var matrix = new ReadOnlyTensorSpan<UnconvertibleNumber>(
                Array.ConvertAll(entries, value => new UnconvertibleNumber(value)), [3, 3]);
            return triangle is Triangle source
                ? CholeskyFactorization.CreatePivoted(matrix, 0, source)
                : CholeskyFactorization.CreatePivoted(matrix, 0);
        });

        foreach (var triangle in new Triangle?[] { null, Triangle.Lower, Triangle.Upper })
        {
            Assert.IsType<OverflowException>(Factor([1, 0, 0, 0, 1, 2, 0, 2, 1], triangle));
            Assert.IsType<NotSupportedException>(Factor([1, 0, 0, 0, 1, 3, 0, 3, 1], triangle));

            // The rows are equal, so nothing is left after the first pivot, and the entry that they share is not needed.
            AssertNothingLeft(Factor([1, 1, 1, 1, 1, 2, 1, 2, 1], triangle));
        }

        // The first column is not symmetric.
        var error = Assert.IsType<NumericsArgumentException>(Factor([1, 0, 1, 0, 1, 2, 0, 2, 1]));
        Assert.StartsWith(NotSymmetric, error.Message, StringComparison.Ordinal);

        // The first column comes from the given triangle, and the conversion of the other one would throw.
        AssertNothingLeft(Factor([1, 2, 2, 1, 1, 2, 1, 2, 1], Triangle.Lower));
        AssertNothingLeft(Factor([1, 1, 1, 2, 1, 2, 2, 2, 1], Triangle.Upper));

        static void AssertNothingLeft(Exception? exception)
        {
            var error = Assert.IsType<NumericsArgumentException>(exception);
            Assert.StartsWith("No remaining diagonal exceeds the relative tolerance at pivot 1.", error.Message,
                StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(-0.5)]
    [InlineData(1)]
    public void AnInvalidToleranceIsRejectedBeforeAnyEntryIsRead(double relativeTolerance)
    {
        var reads = 0;
        var entries = new UnconvertibleNumber[9];
        Array.Fill(entries, new UnconvertibleNumber(2, () => reads++)); // The conversion of 2 throws.
        ReadOnlyTensorSpan<UnconvertibleNumber> View() => new(entries, [3, 3]);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(relativeTolerance),
            () => CholeskyFactorization.CreatePivoted(View(), relativeTolerance));
        foreach (var triangle in Enum.GetValues<Triangle>())
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(relativeTolerance),
                () => CholeskyFactorization.CreatePivoted(View(), relativeTolerance, triangle));
        }

        Assert.Equal(0, reads);
    }

    [Theory]
    [InlineData(Triangle.Lower)]
    [InlineData(Triangle.Upper)]
    public void ATriangleNeedsOneCopyOfTheMatrix(Triangle triangle)
    {
        const int Order = 256;
        var matrix = CreateIdentity(Order);
        var bytes = AllocationCounter.Allocated(() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>(matrix, [Order, Order]), 0, triangle));
        const int OneCopy = sizeof(double) * Order * Order;
        Assert.InRange(bytes, OneCopy, OneCopy + OneCopy / 2);
    }

    [Fact]
    public void ACanceledCallChecksTheDiagonalAndDoesNotCopyTheMatrix()
    {
        const int Order = 256;
        var matrix = CreateIdentity(Order);
        var canceled = new CancellationToken(canceled: true);
        CholeskyFactorization Factor() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>(matrix, [Order, Order]), 0, null, canceled).Factor;

        // A copy takes eight bytes for each entry.
        var bytes = AllocationCounter.Allocated(() => Assert.Throws<OperationCanceledException>(Factor));
        Assert.InRange(bytes, 0, Order * Order);

        matrix[^1] = 0;
        Assert.Throws<NumericsArgumentException>(nameof(matrix), Factor);
    }

    // An identity matrix that calls the given action each time an entry off the diagonal is converted.
    private static UnconvertibleNumber[] CreateObservedIdentity(int order, Action onConversion)
    {
        var matrix = new UnconvertibleNumber[order * order];
        Array.Fill(matrix, new UnconvertibleNumber(0, onConversion));
        for (var i = 0; i < order; i++)
        {
            matrix[i * (order + 1)] = new UnconvertibleNumber(1);
        }

        return matrix;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Triangle.Lower)]
    [InlineData(Triangle.Upper)]
    public void ACallCanBeCanceledWhileItReadsTheMatrix(Triangle? triangle)
    {
        const int Order = 256;
        using var source = new CancellationTokenSource();
        var conversions = 0;
        var matrix = CreateObservedIdentity(Order, () =>
        {
            conversions++;
            source.Cancel();
        });

        Assert.Throws<OperationCanceledException>(() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<UnconvertibleNumber>(matrix, [Order, Order]), 0, triangle, source.Token));
        Assert.InRange(conversions, 1, Order * Order / 4);
    }

    [Fact]
    public void AValidMatrixIsReadOnlyOnce()
    {
        // A matrix that is taken for an invalid one is read again, without blocks. That is slower, but no less exact.
        const int Order = 100;
        var conversions = 0;
        var matrix = CreateObservedIdentity(Order, () => conversions++);
        CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<UnconvertibleNumber>(matrix, [Order, Order]), 0);
        Assert.Equal(Order * (Order - 1), conversions);
        foreach (var triangle in Enum.GetValues<Triangle>())
        {
            conversions = 0;
            CholeskyFactorization.CreatePivoted(
                new ReadOnlyTensorSpan<UnconvertibleNumber>(matrix, [Order, Order]), 0, triangle);
            Assert.Equal(Order * (Order - 1) / 2, conversions);
        }
    }

    [Fact]
    public void ARejectedMatrixIsCopiedToOnlyOneArray()
    {
        const int Order = 256;
        var matrix = CreateIdentity(Order);
        matrix[Order] = double.NaN;
        AssertAllocatesOneCopy();

        // Row 1 overflows when it is scaled, so the matrix is factored again without scales.
        matrix[Order + 1] = double.Epsilon;
        matrix[1] = matrix[Order] = 1e200;
        AssertAllocatesOneCopy();

        void AssertAllocatesOneCopy()
        {
            // One copy takes eight bytes for each entry.
            var bytes = AllocationCounter.Allocated(
                () => Assert.Throws<NumericsArgumentException>(() => Create(matrix, Order)));
            Assert.InRange(bytes, 0, 12 * Order * Order);
        }
    }

    private static void AssertRejected(double[] matrix, int order, string message)
    {
        var exception = Assert.Throws<NumericsArgumentException>(nameof(matrix), () => Create(matrix, order));
        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
    }
}
