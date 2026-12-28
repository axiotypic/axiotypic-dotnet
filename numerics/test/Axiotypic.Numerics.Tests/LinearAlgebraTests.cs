// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class LinearAlgebraTests
{
    [Fact]
    public void HouseholderHandlesZeroColumnsAndRankDeficiency()
    {
        double[] values = [0, 1, 2, 0, 2, 4, 0, 3, 6, 0, 4, 8];
        var matrix = new ReadOnlyTensorSpan<double>(values, [4, 3]);
        var qr = QrFactorization.Create(matrix, pivotColumns: true);
        Assert.Equal(2, qr.ColumnPermutation[0]);
        LinearAlgebraReferenceTests.VerifyQr(qr, values);
        Assert.Throws<InvalidOperationException>(() => qr.Solve([1, 2, 3, 4]));
        LinearAlgebraReferenceTests.VerifyQr(QrFactorization.Create(matrix), values);

        double[] zero = new double[12];
        var allZero = QrFactorization.Create(new ReadOnlyTensorSpan<double>(zero, [3, 4]), pivotColumns: true);
        Assert.Equal<int[]>([0, 1, 2, 3], allZero.ColumnPermutation.ToArray());
        LinearAlgebraReferenceTests.VerifyQr(allZero, zero);
    }

    [Fact]
    public void NumericallyDependentColumnsAreRejectedByQrSolve()
    {
        var matrix = new ReadOnlyTensorSpan<double>([1, 1, 1, double.BitIncrement(1), 1, 1], [3, 2]);
        var qr = QrFactorization.Create(matrix, pivotColumns: true);
        Assert.Throws<InvalidOperationException>(() => qr.Solve([2, 2, 2]));
    }

    [Theory]
    [InlineData(1000, 37)]
    [InlineData(100_000, 27)]
    public void ALongColumnThatRepeatsAValueHasAnAccurateTriangle(int rows, int power)
    {
        // The columns differ in the first row only. The part of the second one at right angles to the first has a known length.
        var gap = Math.ScaleB(1, -power);
        double[] values = [.. Enumerable.Range(0, rows).SelectMany(i => new[] { 1, i == 0 ? 1 - gap : 1 })];
        var r = QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [rows, 2])).GetR();
        var length = Math.Sqrt(rows);
        Assert.Equal(1, Math.Abs(r[0, 0]) / length, 1e-15);
        Assert.Equal(1, Math.Abs(r[1, 1]) / (gap * Math.Sqrt(1 - 1.0 / rows)), 4 * length / gap * Math.ScaleB(1, -53));
    }

    [Fact]
    public void ALongColumnNearTheLargestDoubleHasAnAccurateTriangle()
    {
        // The sum over the first column overflows, so the projection needs a second try in smaller units.
        const int Rows = 57_600;
        const double Value = 7.459307613768148e305, Other = 7.459307558191976e305;
        double[] values = [.. Enumerable.Range(0, Rows).SelectMany(i => new[] { Value, i == 0 ? Other : Value })];
        var r = QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [Rows, 2])).GetR();
        Assert.Equal(1, Math.Abs(r[1, 1]) / ((Value - Other) * Math.Sqrt(1 - 1.0 / Rows)), 1e-6);
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    [InlineData(1e308)]
    public void ReflectorsScaleBeforeTakingNormOrComputingProjection(double scale)
    {
        // A is a scaled rotation. At the largest scale x[0] - beta overflows
        // in the first column even though the R diagonal is representable.
        double[] data = [0.8 * scale, -0.6 * scale, 0.6 * scale, 0.8 * scale];
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(data, [2, 2]));
        var r = qr.GetR().ToRowMajor();
        Assert.Equal(1, Math.Abs(r[0] / scale), 1e-14);
        Assert.Equal(1, Math.Abs(r[3] / scale), 1e-14);
        var b = new double[] { scale, 0.0 };
        qr.ApplyQ(b, b, transpose: true);
        qr.ApplyQ(b, b);
        Assert.Equal(1, b[0] / scale, 1e-14);
        Assert.Equal(0, b[1] / scale, 1e-14);
        var solution = qr.Solve([scale, 0]);
        Assert.Equal(0.8, solution[0], 1e-14);
        Assert.Equal(-0.6, solution[1], 1e-14);
    }

    [Fact]
    public void QrSolveAllowsAnOverflowingTransformedRightHandSide()
    {
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([1, 1], [2, 1]));
        const double large = 1.5e308;
        double[] rhs = [large, large];
        Assert.Throws<OverflowException>(() => qr.ApplyQ(rhs, new double[2], transpose: true));
        qr.Solve(rhs, rhs);
        Assert.Equal(1, rhs[0] / large, 1e-15);
        Assert.Equal(large, rhs[1]);
    }

    [Fact]
    public void QrSolvePreservesTinyIndependentCoefficientsBesideAnOverflowingProjection()
    {
        // Pivoting puts [1, 1, 0] first. Its projection overflows, but the other column uses only the third row.
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([0, 1, 0, 1, 1, 0], [3, 2]),
            pivotColumns: true);
        const double large = 1.5e308;
        var solution = qr.Solve([large, large, double.Epsilon]);
        Assert.Equal(double.Epsilon, solution[0]);
        Assert.Equal(1, solution[1] / large, 1e-15);
    }

    [Fact]
    public void QrSolveManyKeepsEachColumnAtItsOwnScale()
    {
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([1, 1], [2, 1]));
        const double large = 1.5e308;
        double[] rhs = [2, large, -large, 2, large, -large];
        var solution = new double[3];
        qr.SolveMany(new ReadOnlyTensorSpan<double>(rhs, [2, 3]), new TensorSpan<double>(solution, [1, 3]));
        Assert.Equal(2, solution[0], 1e-15);
        Assert.Equal(1, solution[1] / large, 1e-15);
        Assert.Equal(-1, solution[2] / large, 1e-15);
    }

    [Fact]
    public void QrSolveManyRetriesStridedColumnsInPlaceAcrossPanels()
    {
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([1, 1, 1, -1], [2, 2]));
        const int count = SolvePanels.MaxWidth + 1;
        const double large = 1.5e308;
        var matrix = new TensorSpan<double>(new double[2 * count], [2, count]);
        for (var j = 0; j < count; j++)
        {
            matrix[0, j] = j % 2 == 0 ? large : 3;
            matrix[1, j] = j % 2 == 0 ? large : 1;
        }

        qr.SolveMany(matrix, matrix);
        for (var j = 0; j < count; j++)
        {
            var scale = j % 2 == 0 ? large : 1;
            Assert.Equal(j % 2 == 0 ? 1 : 2, matrix[0, j] / scale, 1e-15);
            Assert.Equal(j % 2 == 0 ? 0 : 1, matrix[1, j] / scale, 1e-15);
        }
    }

    [Fact]
    public void QrSolveRejectsAnOverflowingCoefficientAfterAnOverflowingProjection()
    {
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([0.5, 0.5], [2, 1]));
        double[] rhs = [1.5e308, 1.5e308];
        Assert.Throws<OverflowException>(() => qr.Solve(rhs));
        Assert.Throws<OverflowException>(() => qr.SolveMany(new ReadOnlyTensorSpan<double>(rhs, [2, 1]),
            new TensorSpan<double>(new double[1], [1, 1])));
    }

    [Fact]
    public void ReflectorPreservesSmallComponentsBesideLargeValues()
    {
        // This reflector negates and swaps the first two coordinates, leaving the third alone.
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([0, 1, 0], [3, 1]));
        double[] x = [0, 1e-80, 1e300];
        qr.ApplyQ(x, x);
        Assert.Equal<double[]>([-1e-80, 0, 1e300], x);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void PivotingComparesNormsWhoseSquaresAreNotRepresentable(double scale)
    {
        // The column norms are 3, sqrt(32) and 5. After the first step the others are 3 / sqrt(2) and 5 / sqrt(2).
        double[] data = [3 * scale, 4 * scale, 0, 0, 4 * scale, 5 * scale];
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(data, [2, 3]), pivotColumns: true);
        Assert.Equal([1, 2, 0], qr.ColumnPermutation.ToArray());
        Assert.Equal(Math.Sqrt(32), Math.Abs(qr.GetR().ToRowMajor()[0] / scale), 1e-14);
    }

    [Theory]
    [InlineData(10_000, 1.5e-156)]
    [InlineData(1_000_000, 1.5e-157)]
    public void NormKeepsItsPrecisionWhenSubnormalSquaresHaveANormalSum(int length, double value)
    {
        var values = new double[length];
        Array.Fill(values, value);
        var expected = value * Math.Sqrt(length);
        Assert.Equal(expected, DenseMatrix.Norm(values), 1e-15 * expected);
    }

    [Fact]
    public void OverflowingProjectionPreservesUnaffectedCoordinates()
    {
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([0, 1, 0], [3, 1]));
        double[] x = [1e308, 1e308, double.Epsilon];
        qr.ApplyQ(x, x, transpose: true);
        Assert.Equal<double[]>([-1e308, -1e308, double.Epsilon], x);
    }

    [Theory]
    [InlineData(-1e308, 1e308, 1, 1e308, 2)]
    [InlineData(2, 2, 1e308, 0, -1e308)]
    [InlineData(double.Epsilon, 2.2250738585072014e-308, 0.5, 0, -1.1102230246251565e-16)]
    [InlineData(double.Epsilon, double.Epsilon, 0.5, 0, -0.5)]
    public void SubstitutionPreservesRepresentableQuotients(double entry, double diagonal,
        double first, double second, double expected)
        => CheckLowerSolve(entry, diagonal, first, second, expected);

    private static void CheckLowerSolve(double entry, double diagonal, double first, double second, double expected)
        => CheckLowerSolve([1, 0, entry, diagonal], [first, second], [first, expected]);

    private static void CheckLowerSolve(double[] matrix, double[] rightHandSide, double[] expected)
    {
        // Adjacent columns use a vectorized product. Columns with a gap between them cannot.
        var n = expected.Length;
        foreach (var view in Layouts(matrix, n))
        {
            double[] x = [.. rightHandSide];
            Triangular.Solve(view.Span, x, x, Triangle.Lower);
            Assert.Equal(expected, x);
        }

        // The same system as the transpose of an upper triangle, solved a stored row at a time when the
        // rows hold adjacent entries. Identity rows extend it to an order that does so.
        var order = Math.Max(n, 9);
        var upper = Jacobi.Identity(order);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                upper[j * order + i] = matrix[i * n + j];
            }
        }

        double[] extended = [.. expected, .. new double[order - n]];
        foreach (var view in Layouts(upper, order))
        {
            double[] x = [.. rightHandSide, .. new double[order - n]];
            Triangular.Solve(view.Span, x, x, Triangle.Upper, transpose: true);
            Assert.Equal(extended, x);
        }
    }

    // Dense rows, rows with a gap between them, and entries with a gap between them, all with NaN in each gap.
    private static IEnumerable<MatrixView> Layouts(double[] matrix, int n)
    {
        yield return new MatrixView(matrix, [n, n], [n, 1]);
        var padded = new double[n * (n + 3)];
        Array.Fill(padded, double.NaN);
        var spaced = new double[2 * matrix.Length];
        Array.Fill(spaced, double.NaN);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                padded[i * (n + 3) + j] = matrix[i * n + j];
                spaced[2 * (i * n + j)] = matrix[i * n + j];
            }
        }

        yield return new MatrixView(padded, [n, n], [n + 3, 1]);
        yield return new MatrixView(spaced, [n, n], [2 * n, 2]);
    }

    private sealed record MatrixView(double[] Data, nint[] Lengths, nint[] Strides)
    {
        public ReadOnlyTensorSpan<double> Span => new(Data, Lengths, Strides);
    }

    [Fact]
    public void SubstitutionKeepsSubnormalComponentsAndSmallNormalQuotients()
    {
        var d = Math.ScaleB(1, -1000);
        CheckLowerSolve(d, d, double.Epsilon, 0, -double.Epsilon);
        var coefficient = Math.ScaleB(0.1, -30);
        CheckLowerSolve(coefficient, d, d, 0, -coefficient);
    }

    [Fact]
    public void ExtremeProductsRecoverTheComponentAcrossTheDoubleRange()
    {
        // The coefficient and diagonal cancel algebraically. Their product with
        // the first component can fall far outside the double range in either direction.
        double[] magnitudes =
        [
            double.Epsilon, 3 * double.Epsilon, Math.ScaleB(1, -1022),
            Math.ScaleB(1.75, -900), 0.5, 1, Math.ScaleB(1.25, 900), double.MaxValue,
        ];
        foreach (var d in magnitudes)
        {
            foreach (var x in magnitudes)
            {
                CheckLowerSolve(d, -d, -x, 0, -x);
            }
        }
    }

    [Fact]
    public void ExtremeRowQuotientsRoundToNearestEven()
    {
        const double unit = double.Epsilon;
        CheckLowerSolve(unit, 2, 3, 0, -2 * unit);
        CheckLowerSolve(unit, 2, 5, 0, -2 * unit);
        CheckLowerSolve(unit, -3 * unit, 1, 0, 1.0 / 3);
        CheckLowerSolve(unit, 3 * unit, 2, 0, -2.0 / 3);
    }

    [Fact]
    public void SubstitutionIgnoresHugeCoefficientsOfZeroComponents()
    {
        double[] data = [1, 0, 0, 0, 1, 0, 1e308, double.Epsilon, double.Epsilon];
        CheckLowerSolve(data, [0, 0.5, 0], [0, 0.5, -0.5]);
    }

    [Fact]
    public void ZeroComponentsDoNotBypassMatrixValidation()
    {
        Assert.Throws<NumericsArgumentException>("matrix", () => Triangular.Solve(
            new ReadOnlyTensorSpan<double>([1, double.NaN, 0, 0.5], [2, 2]),
            [1, 0], new double[2], Triangle.Upper));
        Assert.Throws<NumericsArgumentException>("matrix", () => Triangular.Solve(
            new ReadOnlyTensorSpan<double>([1, 0, double.NaN, 0.5], [2, 2], [1, 2]),
            [1, 0], new double[2], Triangle.Upper));
    }

    [Fact]
    public void OverflowingTermsCanCancelWithoutLosingTheDiagonal()
    {
        var g = Math.ScaleB(1, 1023);
        var d = Math.ScaleB(1, -30);
        double[] data = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, g, g, -g, d];
        CheckLowerSolve(data, [1, 1, 2, 0], [1, 1, 2, 0]);
    }

    [Fact]
    public void OverflowingTermsCanCancelAcrossALongRow()
    {
        // Long enough for every vector lane to overflow.
        const int n = 65;
        var lower = Jacobi.Identity(n);
        var ones = new double[n];
        Array.Fill(ones, 1);
        for (var j = 0; j < n - 1; j++)
        {
            lower[(n - 1) * n + j] = Math.ScaleB(j < n / 2 ? 1 : -1, 1023);
        }

        CheckLowerSolve(lower, ones, ones);
    }

    [Fact]
    public void OverflowingTermsCanCancelWithoutLosingASmallProduct()
    {
        var g = Math.ScaleB(1, 1023);
        var d = Math.ScaleB(1, -1000);
        double[] data =
        [
            1, 0, 0, 0, 0,
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            0, 0, 0, 1, 0,
            g, g, -g, d, 1,
        ];
        double[] x = [1, 1, 2, Math.ScaleB(1, 1000), 0];
        CheckLowerSolve(data, x, [1, 1, 2, Math.ScaleB(1, 1000), -1]);
        var upper = new ReadOnlyTensorSpan<double>(data, [5, 5], [1, 5]);
        Triangular.Solve(upper, x, x, Triangle.Upper, transpose: true);
        Assert.Equal(-1, x[4]);
    }

    [Fact]
    public void BackwardTransposedSolvesRecoverTermsThatCancelAfterOverflowing()
    {
        // The products for the first component are g, g, -2g and 1. They overflow in either order.
        const int n = 9;
        var g = Math.ScaleB(1, 1023);
        var lower = Jacobi.Identity(n);
        lower[1 * n] = g;
        lower[2 * n] = g;
        lower[3 * n] = -g;
        lower[4 * n] = Math.ScaleB(1, -1000);
        double[] expected = [-1, 1, 1, 2, Math.ScaleB(1, 1000), 0, 0, 0, 0];
        foreach (var view in Layouts(lower, n))
        {
            double[] x = [0, 1, 1, 2, Math.ScaleB(1, 1000), 0, 0, 0, 0];
            Triangular.Solve(view.Span, x, x, Triangle.Lower, transpose: true);
            Assert.Equal(expected, x);
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(33)]
    [InlineData(40)]
    public void TransposedSolvesAgreeInEveryLayout(int n)
    {
        var rng = new Pcg64Dxsm((ulong)n);
        var data = new double[n * n];
        var rightHandSide = new double[n];
        for (var i = 0; i < n; i++)
        {
            rightHandSide[i] = rng.NextDouble() - 0.5;
            for (var j = 0; j < n; j++)
            {
                data[i * n + j] = i == j ? 1 + rng.NextDouble() : rng.NextDouble() - 0.5;
            }
        }

        // A forward solve takes the products of each equation in the same order in every layout.
        long[]? expected = null;
        foreach (var view in Layouts(data, n))
        {
            var x = new double[n];
            Triangular.Solve(view.Span, rightHandSide, x, Triangle.Upper, transpose: true);
            var bits = Array.ConvertAll(x, BitConverter.DoubleToInt64Bits);
            expected ??= bits;
            Assert.Equal(expected, bits);
        }

        // A backward solve can take them in another order. Small integers keep every sum exact.
        var integers = new double[n * n];
        var solution = new double[n];
        for (var i = 0; i < n; i++)
        {
            solution[i] = rng.NextInt32(-4, 5);
            for (var j = 0; j < i; j++)
            {
                integers[i * n + j] = rng.NextInt32(-3, 4);
            }

            integers[i * n + i] = 1;
        }

        // Lᵀx = b.
        var product = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var j = i; j < n; j++)
            {
                product[i] += integers[j * n + i] * solution[j];
            }
        }

        foreach (var view in Layouts(integers, n))
        {
            var x = new double[n];
            Triangular.Solve(view.Span, product, x, Triangle.Lower, transpose: true);
            Assert.Equal(solution, x);
        }
    }

    [Fact]
    public void TransposedSolvesReportTheFirstErrorInEquationOrder()
    {
        const int n = 9;
        var ones = new double[n];
        Array.Fill(ones, 1);

        // A zero diagonal comes before an entry that is not finite in a later equation.
        var lower = Jacobi.Identity(n);
        lower[1 * n + 1] = 0;
        lower[8 * n] = double.NaN;
        AssertError<InvalidOperationException>(lower, ones, Triangle.Lower);

        // An entry that is not finite comes before the diagonal of its own equation.
        lower[8 * n] = 0;
        lower[8 * n + 1] = double.PositiveInfinity;
        AssertError<NumericsArgumentException>(lower, ones, Triangle.Lower);

        // An overflow comes before an entry that is not finite in a later equation.
        var upper = Jacobi.Identity(n);
        upper[1 * n + 1] = 1e-300;
        upper[8] = double.NaN;
        AssertError<OverflowException>(upper, [1, 1e10, 0, 0, 0, 0, 0, 0, 0], Triangle.Upper);

        // A zero component does not hide an infinite entry.
        upper = Jacobi.Identity(n);
        upper[5] = double.NegativeInfinity;
        AssertError<NumericsArgumentException>(upper, new double[n], Triangle.Upper);

        static void AssertError<TException>(double[] matrix, double[] rightHandSide, Triangle triangle)
            where TException : Exception
        {
            foreach (var view in Layouts(matrix, n))
            {
                var exception = Assert.Throws<TException>(() => Triangular.Solve(
                    view.Span, rightHandSide, new double[n], triangle, transpose: true));
                if (exception is ArgumentException argument)
                {
                    Assert.Equal("matrix", argument.ParamName);
                }
            }
        }
    }

    [Fact]
    public void VectorErrorsIdentifyThePublicParameter()
    {
        var matrix = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        var qr = QrFactorization.Create(matrix);
        var lu = LuFactorization.Create(matrix);
        var chol = CholeskyFactorization.Create(matrix);
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => qr.Solve([]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => lu.Solve([double.NaN]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => chol.Solve([]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => Triangular.Solve(
            new ReadOnlyTensorSpan<double>([1], [1, 1]), [double.PositiveInfinity], new double[1], Triangle.Upper));
        Assert.Throws<NumericsArgumentException>("vector", () => qr.ApplyQ([], new double[1]));
        Assert.Throws<NumericsArgumentException>("destination", () => qr.Solve([1], []));
    }

    [Theory]
    [InlineData(1, 0.0)] // Rank one
    [InlineData(2, double.NaN)]
    public void MatrixErrorsIdentifyThePublicParameter(int rank, double corner)
    {
        double[] data = [1, 0, corner, 1];
        ReadOnlySpan<nint> lengths = rank == 1 ? [4] : [2, 2];
        var matrix = new ReadOnlyTensorSpan<double>(data, lengths);
        AssertMatrix(static m => QrFactorization.Create(m), matrix);
        AssertMatrix(static m => LuFactorization.Create(m), matrix);
        AssertMatrix(static m => CholeskyFactorization.Create(m), matrix);
        AssertMatrix(static m => SvdFactorization.Create(m), matrix);
        AssertMatrix(static m => SvdFactorization.ComputeSingularValues(m), matrix);
        AssertMatrix(static m => SymmetricEigenDecomposition.Create(m), matrix);
        AssertMatrix(static m => SymmetricEigenDecomposition.ComputeEigenvalues(m), matrix);
        AssertMatrix(static m => Triangular.Solve(m, [1, 1], new double[2], Triangle.Lower), matrix);

        static void AssertMatrix(Action<ReadOnlyTensorSpan<double>> action, ReadOnlyTensorSpan<double> matrix)
        {
            string? name = "no exception";
            try
            {
                action(matrix);
            }
            catch (NumericsArgumentException error)
            {
                name = error.ParamName;
            }

            Assert.Equal("matrix", name);
        }
    }

    [Fact]
    public void ReflectorKeepsAnExactlyRepresentableSubnormalNorm()
    {
        const double unit = double.Epsilon;
        var values = new double[] { 3 * unit, 4 * unit };
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [2, 1]));
        Assert.Equal(5 * unit, Math.Abs(qr.GetR().ToRowMajor()[0]));
        Assert.Equal(1, qr.Solve(values)[0]);
    }

    [Fact]
    public void ReusingFactorsIsIndependentOfSourceAndMaterializedCopies()
    {
        double[] input = [4, 2, 2, 5];
        var matrix = new ReadOnlyTensorSpan<double>(input, [2, 2]);
        var qr = QrFactorization.Create(matrix, pivotColumns: true);
        var lu = LuFactorization.Create(matrix);
        var chol = CholeskyFactorization.Create(matrix);
        Array.Clear(input);
        qr.GetQ().AsTensorSpan().Clear();
        qr.GetR().AsTensorSpan().Clear();
        lu.GetL().AsTensorSpan().Clear();
        lu.GetU().AsTensorSpan().Clear();
        chol.GetL().AsTensorSpan().Clear();
        for (var i = 1; i <= 3; i++)
        {
            double[] b = [8 * i, 12 * i];
            VerifySolution(qr.Solve(b), i);
            VerifySolution(lu.Solve(b), i);
            VerifySolution(chol.Solve(b), i);
        }
    }

    [Fact]
    public void IntegerPaddedTransposedAndStridedViewsUseLogicalCoordinates()
    {
        int[] data = [4, 0, 2, 0, 0, 2, 0, 5, 0, 0];
        var strided = new ReadOnlyTensorSpan<int>(data, [2, 2], [5, 2]);
        var transposed = new ReadOnlyTensorSpan<int>(data, [2, 2], [2, 5]);
        double[] rhs = [8, 12];
        VerifySolution(QrFactorization.Create(strided).Solve(rhs), 1);
        VerifySolution(LuFactorization.Create(transposed).Solve(rhs), 1);
        VerifySolution(CholeskyFactorization.Create(transposed).Solve(rhs), 1);
        var output = new double[2];
        Triangular.Solve(strided, [4, 12], output, Triangle.Lower);
        VerifySolution(output, 1);

        float[] padded = [1, 2, float.NaN, 3, 5, float.NaN];
        var view = new ReadOnlyTensorSpan<float>(padded, [2, 2], [3, 1]);
        VerifySolution(QrFactorization.Create(view).Solve([5, 13]), 1);
        VerifySolution(LuFactorization.Create(view).Solve([5, 13]), 1);
    }

    [Fact]
    public void LuRecordsZeroPivotAndRejectsSingularSolves()
    {
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2, 2, 4], [2, 2]));
        Assert.True(lu.HasZeroPivot);
        Assert.Throws<InvalidOperationException>(() => lu.Solve([3, 6]));
        var singular = LuFactorization.Create(new ReadOnlyTensorSpan<int>([0, 3, 0, 4], [2, 2]));
        Assert.True(singular.HasZeroPivot);
        Assert.Equal<double[]>([0, 3, 0, 4], singular.GetU().ToRowMajor());
    }

    [Fact]
    public void LuReportsOverflowDuringElimination()
    {
        // The first elimination step doubles 1e308.
        const double h = 1e308;
        double[][] matrices =
        [
            [1, h, 0, -1, h, 0, 0, h, h], // The next pivot is infinite.
            [1, 0, h, -1, h, h, 0, 0, h], // No later step uses the infinite entry.
            [1, h, 0, -1, h, 0, 1, -h, 0], // Infinities of both signs lead to a NaN.
            [1, h, 0, -1, h, 0, 0, 0, 0], // The last pivot is zero.
        ];
        foreach (var data in matrices)
        {
            Assert.Throws<OverflowException>(() =>
                LuFactorization.Create(new ReadOnlyTensorSpan<double>(data, [3, 3])));
            Assert.Throws<OverflowException>(() =>
                LuFactorization.Create(new ReadOnlyTensorSpan<double>(data, [2, 3])));
        }
    }

    [Fact]
    public void CholeskyFactorIsLowerTriangularAndIndependentOfTheSolver()
    {
        // L is (2, 0, 0), (1, 3, 0), (-1, 2, 3) and the right-hand side is L Lᵀ (1, 2, 3).
        double[] data = [4, 2, -2, 2, 10, 5, -2, 5, 14];
        var chol = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(data, [3, 3]));
        var lower = chol.GetL();
        Assert.Equal<double[]>([2, 0, 0, 1, 3, 0, -1, 2, 3], lower.ToRowMajor());
        lower.AsTensorSpan().Clear();
        Assert.Equal(0, lower[0, 0]);
        var solution = chol.Solve([2, 37, 50]);
        Assert.Equal(1, solution[0], 1e-14);
        Assert.Equal(2, solution[1], 1e-14);
        Assert.Equal(3, solution[2], 1e-14);
    }

    [Fact]
    public void LargeIntegerSystemRecoversTheExactFactorAndSolution()
    {
        // The reference matrices are too small to reach the vectorized Cholesky rows.
        const int n = 70;
        var rng = new Pcg64Dxsm(3107);
        var factor = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < i; j++)
            {
                factor[i * n + j] = (int)(rng.NextDouble() * 3) - 1;
            }

            factor[i * n + i] = 10;
        }

        var product = new double[n * n];
        var rightHandSide = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                for (var k = 0; k <= Math.Min(i, j); k++)
                {
                    product[i * n + j] += factor[i * n + k] * factor[j * n + k];
                }

                rightHandSide[i] += product[i * n + j] * (j % 7 - 3);
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(product, [n, n]);
        var chol = CholeskyFactorization.Create(matrix);
        var lower = chol.GetL().ToRowMajor();
        for (var i = 0; i < lower.Length; i++)
        {
            Assert.Equal(factor[i], lower[i], 1e-13);
        }

        var fromChol = chol.Solve(rightHandSide);
        var fromLu = LuFactorization.Create(matrix).Solve(rightHandSide);
        for (var i = 0; i < n; i++)
        {
            Assert.Equal(i % 7 - 3, fromChol[i], 1e-12);
            Assert.Equal(i % 7 - 3, fromLu[i], 1e-12);
        }
    }

    [Fact]
    public void ScaledCholeskyPivotsPermuteBothAxesAndTheSolve()
    {
        // After eliminating the first column the residuals are 6, 4 and 5. The relative
        // residuals are 6/70, 4/4 and 5/6, so the next pivot is original index 2.
        double[] padded =
        [
            1,  8, 0,  1, double.NaN,
            8, 70, 4, 12, double.NaN,
            0,  4, 4,  2, double.NaN,
            1, 12, 2,  6, double.NaN,
        ];
        var matrix = new ReadOnlyTensorSpan<double>(padded, [4, 4], [5, 1]);
        var (factor, permutation) = CholeskyFactorization.CreatePivoted(matrix, 1e-12);
        Assert.Equal<int[]>([0, 2, 3, 1], permutation);
        Assert.Equal(70, padded[6]);
        Array.Clear(padded);
        Assert.Equal<double[]>([1, 0, 0, 0, 0, 2, 0, 0, 1, 1, 2, 0, 8, 2, 1, 1], factor.GetL().ToRowMajor());
        Assert.Equal(Math.Log(16), factor.LogDeterminant(), 14);

        // A * [1, 2, 3, 4] = [21, 208, 28, 55]. The factor operates in pivot order.
        double[] rhs = [21, 208, 28, 55];
        var permuted = Array.ConvertAll(permutation, i => rhs[i]);
        Array.Clear(permutation);
        Assert.Equal<double[]>([1, 3, 4, 2], factor.Solve(permuted));

        // Both triangles must reflect the final pivot order for a batched solve.
        double[] columns = [21, 28, 55, 208, 8, 4, 12, 70];
        var batch = new TensorSpan<double>(columns, [4, 2], [1, 4]);
        factor.SolveMany(batch, batch);
        Assert.Equal<double[]>([1, 3, 4, 2, 0, 0, 0, 1], columns);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(70)]
    [InlineData(72)]
    [InlineData(165)]
    public void PivotedCholeskyMatchesTheFactorOfThePermutedMatrix(int order)
    {
        // GᵀG + I/4 with random G. These orders span the cutoffs for vectorized products and blocked factorization.
        var rng = new Pcg64Dxsm(41);
        var g = new double[order * order];
        for (var i = 0; i < g.Length; i++)
        {
            g[i] = rng.NextDouble() - 0.5;
        }

        var data = new double[order * order];
        Matrix.Gram(new ReadOnlyTensorSpan<double>(g, [order, order]), new TensorSpan<double>(data, [order, order]));
        for (var i = 0; i < order; i++)
        {
            data[i * order + i] += 0.25;
        }

        var (factor, p) = CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>(data, [order, order]), 1e-12);
        var permuted = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                permuted[i * order + j] = data[p[i] * order + p[j]];
            }
        }

        Assert.NotEqual(Enumerable.Range(0, order), p);
        Assert.Equal(Enumerable.Range(0, order), p.Order());
        var expected = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(permuted, [order, order])).GetL()
            .ToRowMajor();
        Assert.All(factor.GetL().ToRowMajor().Zip(expected), pair => Assert.Equal(pair.Second, pair.First, 1e-13));
    }

    [Fact]
    public void PivotedCholeskyUsesTheOriginalDiagonalAsTheToleranceScale()
    {
        // The second pivot is 1 against an original diagonal entry of 2.
        var matrix = new ReadOnlyTensorSpan<int>([1, 1, 1, 2], [2, 2]);
        var (factor, _) = CholeskyFactorization.CreatePivoted(matrix, double.BitDecrement(0.5));
        Assert.Equal(1, factor.GetLDiagonal(1));
        Assert.Throws<NumericsArgumentException>(() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<int>([1, 1, 1, 2], [2, 2]), 0.5));

        // A diagonal matrix remains well conditioned after normalizing each variable.
        var scaled = new ReadOnlyTensorSpan<double>([1e300, 0, 0, 1e-300], [2, 2]);
        var (diagonal, _) = CholeskyFactorization.CreatePivoted(scaled, 0.5);
        Assert.Equal(Math.Sqrt(1e300), diagonal.GetLDiagonal(0));
        Assert.Equal(Math.Sqrt(1e-300), diagonal.GetLDiagonal(1));
    }

    [Fact]
    public void PivotedCholeskyReproducesAWideMatrix()
    {
        // Columns of every length up to 67 cover full vectors and each possible remainder.
        const int n = 67;
        var random = new Philox(11);
        var a = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                a[i * n + j] = a[j * n + i] = random.NextDouble() - 0.5 + (i == j ? n + i : 0);
            }
        }

        var (factor, permutation) = CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<double>(a, [n, n]), 1e-12);
        Assert.Equal(Enumerable.Range(0, n), permutation.Order());
        var lower = factor.GetL().ToRowMajor();
        var x = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var product = 0.0;
                for (var k = 0; k < n; k++)
                {
                    product += lower[i * n + k] * lower[j * n + k];
                }

                Assert.Equal(a[permutation[i] * n + permutation[j]], product, 1e-12);
                x[i] += a[permutation[i] * n + permutation[j]];
            }
        }

        // The right-hand side A 1 has the solution 1 through both stored triangles.
        Assert.All(factor.Solve(x), value => Assert.Equal(1, value, 1e-13));
    }

    [Fact]
    public void PivotedCholeskyStopsWhenCanceled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<double>([1], [1, 1]), 0, null, source.Token));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void PivotedCholeskyValidatesTheTolerance(double relativeTolerance)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(relativeTolerance), () =>
            CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<double>([1], [1, 1]), relativeTolerance));
    }

    [Fact]
    public void PivotedCholeskyRejectsInvalidCovariances()
    {
        static void Check(double[] entries) => Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<double>(entries, [2, 2]), 0));

        Check([1, 0, 1, 1]);
        Check([1, 0, 0, double.NaN]);
        Check([1, 0, 0, 0]);
        Check([1, 2, 2, 1]);
        Check([1, 1, 1, 1]);
        Assert.Throws<NumericsArgumentException>(() => CholeskyFactorization.CreatePivoted(
            new ReadOnlyTensorSpan<int>([1, 0], [1, 2]), 0));
    }

    [Fact]
    public void ScaledCholeskySolutionValidatesInputsAndRoundsOnlyTheFinalDotAtRangeLimits()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1, 0, 0, 1], [2, 2]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => factor.SolveScaled([1]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => factor.SolveScaled([0, double.NaN]));
        var solution = factor.SolveScaled([0.5, 0.5]);
        Assert.Equal(2, solution.Length);
        Assert.Throws<NumericsArgumentException>("vector", () => solution.Dot([1]));
        Assert.Throws<NumericsArgumentException>("vector", () => solution.Dot([double.PositiveInfinity, 1]));
        Assert.Equal(double.Epsilon, solution.Dot([double.Epsilon, double.Epsilon]));
        var large = factor.SolveScaled([double.MaxValue, double.MaxValue]);
        Assert.Equal(0, large.Dot([2, -2]));
        Assert.Throws<OverflowException>(() => large.Dot([2, 0]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-40)]
    [InlineData(-200)]
    [InlineData(-540)]
    [InlineData(-600)]
    public void ScaledCholeskySolutionRetainsExponentsAcrossBothTriangularSolves(int targetExponent)
    {
        // L has rows [2^500, 0] and [2^499, 2^499]. The first solve divides
        // the target by 2^500, the second leaves opposite coefficients of size target / 2^999.
        var scale = Math.ScaleB(1, 1000);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(
            [scale, scale / 2, scale / 2, scale / 2], [2, 2]));
        var target = Math.ScaleB(1, targetExponent);
        double[] rhs = [target, 0];
        var solution = factor.SolveScaled(rhs);
        Array.Clear(rhs);
        Assert.Equal(target, solution.Dot([scale, scale / 2]));
        Assert.Equal(-target, solution.Dot([0, scale / 2]));
        Assert.Equal(0, solution.Dot([scale / 2, scale / 2]));
    }

    [Fact]
    public void ScaledDotDoesNotAllocateWhenTheLargestWeightMultipliesZero()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1, 0, 0, 1], [2, 2]));
        var solution = factor.SolveScaled([-1e16, 1]);
        double[] vector = [0, 2];
        Assert.Equal(2, solution.Dot(vector));
        var before = AllocationCounter.Start();
        double total = 0;
        for (var i = 0; i < 10; i++)
        {
            total += solution.Dot(vector);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(20, total);
    }

    [Fact]
    public void ScaledDotPreservesSmallProductsThatRoundToZeroIndividually()
    {
        var identity = new double[16];
        identity[0] = identity[5] = identity[10] = identity[15] = 1;
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [4, 4]));
        var normal = Math.ScaleB(1, -511);
        var tiny = Math.ScaleB(1, -538);
        double[] vector = [normal, tiny, tiny, tiny];
        var solution = factor.SolveScaled(vector);

        // Each small square contributes a quarter of the smallest positive double.
        Assert.Equal(Math.BitIncrement(normal * normal), solution.Dot(vector));
    }

    [Fact]
    public void ScaledDotRetainsProductRoundingErrorsAfterCancellation()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1, 0, 0, 1], [2, 2]));
        var delta = Math.ScaleB(1, -27);
        var solution = factor.SolveScaled([1 + delta, 1]);
        // The first product rounds to 1. Its low bits change the residual by a quarter.
        double[] vector = [1 - delta, -1 + Math.ScaleB(1, -52)];
        Assert.Equal(3 * delta * delta, solution.Dot(vector));
        Assert.Equal(-3, solution.Dot(vector, -Math.ScaleB(1, 54)));
    }

    [Theory]
    [InlineData(6, 0, 5, 0)]
    [InlineData(17, 15, 4, 6)]
    [InlineData(32, 4, 17, -32)]
    public void ScaledDotKeepsSmallTermsBetweenOpposingProducts(int size, int positive, int negative, double offset)
    {
        var identity = new double[size * size];
        for (var i = 0; i < size; i++)
        {
            identity[i * size + i] = 1;
        }

        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [size, size]));
        var vector = Enumerable.Repeat(1.0, size).ToArray();
        var solution = factor.SolveScaled(vector);
        vector[positive] = 1e16;
        vector[negative] = -1e16 + offset;
        Assert.Equal(size - 2 + offset, solution.Dot(vector));
    }

    [Fact]
    public void ScaledDotAppliesItsMultiplierBeforeRoundingAtTheDoubleLimits()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1], [1, 1]));
        var large = factor.SolveScaled([double.MaxValue]);
        Assert.Equal((double.MaxValue, 0), large.GetComponent(0));
        Assert.Equal(-double.MaxValue, large.Dot([2], -0.5));
        Assert.Equal(0, large.Dot([2], 0));
        Assert.Throws<OverflowException>(() => large.Dot([2], 1));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => large.Dot([1], double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => large.GetComponent(-1));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => large.GetComponent(1));
        Assert.Equal(double.Epsilon, factor.SolveScaled([0.5]).Dot([double.Epsilon], 2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ScaledDotDetectsOverflowHiddenByRoundingBeforeScaling(double sign)
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1], [1, 1]));
        var solution = factor.SolveScaled([1.375]);
        // The exact magnitude is MaxValue + 9 × 2^967, just above the midpoint at MaxValue + 8 × 2^967.
        const double entry = 1.0459305511926201e308;
        var scale = sign * 1.25;
        Assert.Equal(sign * double.BitDecrement(double.MaxValue), solution.Dot([double.BitDecrement(entry)], scale));
        Assert.Throws<OverflowException>(() => solution.Dot([entry], scale));
        Assert.Throws<OverflowException>(() => solution.Dot([entry / 2], scale * 2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ScaledDotCombinesSmallTermsBeforeDecidingOverflowAtUnitScale(double sign)
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1, 0, 0, 0, 1, 0, 0, 0, 1], [3, 3]));
        var solution = factor.SolveScaled([sign, sign, sign]);
        // Each term alone rounds away next to MaxValue. Four eighths of an ulp reach the overflow midpoint.
        var eighth = Math.ScaleB(1, 968);
        Assert.Equal(sign * double.MaxValue, solution.Dot([double.BitDecrement(eighth), double.MaxValue, 3 * eighth]));
        Assert.Throws<OverflowException>(() => solution.Dot([eighth, double.MaxValue, 3 * eighth]));
        Assert.Throws<OverflowException>(() => solution.Dot([3 * eighth, double.MaxValue, 3 * eighth]));
    }

    [Fact]
    public void ScaledCholeskySolutionCanUseAWeightLargerThanDoubleMaxValue()
    {
        var variance = Math.ScaleB(1, -1060);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([variance], [1, 1]));
        var target = Math.ScaleB(1, -16);
        Assert.Throws<OverflowException>(() => factor.Solve([target]));
        var solution = factor.SolveScaled([target]);
        Assert.Equal((1.0, 1044), solution.GetComponent(0));
        Assert.Equal(target, solution.Dot([variance]));
        Assert.Throws<OverflowException>(() => solution.Dot([1]));
        Assert.Throws<NumericsArgumentException>("vector", () => solution.Dot([double.NaN]));
    }

    [Fact]
    public void LowerSolveDistinguishesRangeLossFromAnExactZero()
    {
        var pivot = Math.ScaleB(1, 500);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([pivot * pivot, 0, 0, 1], [2, 2]));
        double[] data = [Math.ScaleB(1, -575), 1];
        // A normal right-hand side gives 2^-1075 after division. The
        // subsequent ordinary component must not erase the indication.
        factor.SolveLower(data, data, out var underflowed);
        Assert.True(underflowed);
        Assert.Equal<double[]>([0, 1], data);
        factor.SolveLower([Math.ScaleB(1, -574), 1], data, out underflowed);
        Assert.True(underflowed);
        Assert.Equal<double[]>([double.Epsilon, 1], data);

        var correlated = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([4, 2, 2, 2], [2, 2]));
        correlated.SolveLower([2, 1], data, out underflowed);
        Assert.False(underflowed);
        Assert.Equal<double[]>([1, 0], data);
    }

    [Fact]
    public void LowerSolveTracksRangeLossPerColumnAcrossPanelsAndTheSingleColumnTail()
    {
        // L has rows [1, 0] and [epsilon, 2]. Subtracting a quarter of epsilon
        // shifts the quotient off the rounding midpoint in either direction.
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(
            [1, double.Epsilon, double.Epsilon, 4], [2, 2]));
        const int count = 2 * SolvePanels.MaxWidth + 1;
        var rhs = new TensorSpan<double>(new double[2 * count], [2, count], [1, 2]);
        var underflowed = new bool[count];
        Array.Fill(underflowed, true);
        var small = Math.BitIncrement(Math.ScaleB(1, -1022));
        for (var j = 0; j < count; j++)
        {
            rhs[0, j] = j == 0 ? 0.25 : -0.25;
            rhs[1, j] = j % SolvePanels.MaxWidth == 0 ? small : 2;
        }

        factor.SolveLowerMany(rhs, underflowed);
        var half = Math.ScaleB(1, -1023);
        for (var j = 0; j < count; j++)
        {
            var tiny = j % SolvePanels.MaxWidth == 0;
            Assert.Equal(tiny, underflowed[j]);
            Assert.Equal(tiny ? (j == 0 ? half : Math.BitIncrement(half)) : 1, rhs[1, j]);
        }
    }

    [Fact]
    public void CholeskySolvesWithOnlyTheLowerFactorAndPreservesTrailingStorage()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([4, 2, 2, 10], [2, 2]));
        Assert.Equal(Math.Log(36), factor.LogDeterminant(), 14);
        Assert.Equal(2, factor.GetLDiagonal(0));
        Assert.Equal(3, factor.GetLDiagonal(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => factor.GetLDiagonal(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => factor.GetLDiagonal(2));
        double[] data = [4, 11, 99];
        factor.SolveLower(data.AsSpan(0, 2), data);
        Assert.Equal<double[]>([2, 3, 99], data);
        factor.SolveLower(data.AsSpan(0, 2), data.AsSpan(1));
        Assert.Equal<double[]>([2, 1, 2.0 / 3], data);
        Assert.Throws<NumericsArgumentException>(() => factor.SolveLower([4], data));
        Assert.Throws<NumericsArgumentException>(() => factor.SolveLower([4, 11], data.AsSpan(0, 1)));
        Assert.Throws<NumericsArgumentException>(() => factor.SolveLower([4, double.NaN], data));
    }

    [Fact]
    public void CholeskyRejectsAsymmetricIndefiniteAndSemidefiniteInputs()
    {
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([4, 1, 0, 3], [2, 2])));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2, 2, 1], [2, 2])));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 1, 1, 1], [2, 2])));
    }

    [Theory]
    [InlineData(1e-300, 1e200)]
    [InlineData(1e-320, 1e200)]
    [InlineData(double.Epsilon, double.MaxValue)]
    public void CholeskyRejectsIndefiniteInputsWhoseFactorWouldOverflow(double diagonal, double coupling)
    {
        double[] data = [diagonal, coupling, coupling, 1];
        Assert.Throws<NumericsArgumentException>("matrix", () =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(data, [2, 2])));
        Assert.Throws<NumericsArgumentException>("matrix", () =>
            CholeskyFactorization.CreatePivoted(new ReadOnlyTensorSpan<double>(data, [2, 2]), 0));
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    public void CholeskyFactorsTheExtremePositiveDefiniteDiagonals(double diagonal)
    {
        double[] data = [diagonal, 0, 0, diagonal];
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 2]);
        double[] expected = [Math.Sqrt(diagonal), 0, 0, Math.Sqrt(diagonal)];
        Assert.Equal(expected, CholeskyFactorization.Create(matrix).GetL().ToRowMajor());
        Assert.Equal(expected, CholeskyFactorization.CreatePivoted(matrix, 0).Factor.GetL().ToRowMajor());
    }

    [Fact]
    public void TriangularSolveRespectsImplicitDiagonalAndDoesNotReadOtherTriangle()
    {
        double[] data = [double.NaN, double.NaN, 2, double.NaN];
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 2]);
        double[] storage = [1, 4, 0, 17];
        Triangular.Solve(matrix, storage.AsSpan(0, 2), storage.AsSpan(1), Triangle.Lower, unitDiagonal: true);
        Assert.Equal<double[]>([1, 1, 2, 17], storage);
        Triangular.Solve(matrix, [5, 2], storage, Triangle.Lower, transpose: true, unitDiagonal: true);
        Assert.Equal<double[]>([1, 2, 2, 17], storage);
    }

    [Fact]
    public void TriangularOutputCanUsePaddingButCannotOverwriteAStridedRow()
    {
        double[] data = [2, 0, 0, 0, 3, 4];
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 2], [4, 1]);
        Triangular.Solve(matrix, [2, 11], data.AsSpan(2, 2), Triangle.Lower);
        Assert.Equal<double[]>([2, 0, 1, 2, 3, 4], data);

        Assert.Throws<NumericsArgumentException>(() => Triangular.Solve(
            new ReadOnlyTensorSpan<double>(data, [2, 2], [4, 1]), [2, 11], data.AsSpan(3, 2), Triangle.Lower));
        Assert.Equal<double[]>([2, 0, 1, 2, 3, 4], data);
    }

    [Fact]
    public void RejectsInvalidShapesValuesAndStorage()
    {
        Assert.Throws<NumericsArgumentException>(() => QrFactorization.Create(new ReadOnlyTensorSpan<int>([1, 2])));
        Assert.Throws<NumericsArgumentException>(() => LuFactorization.Create(default(ReadOnlyTensorSpan<double>)));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2], [2, 1])));
        Assert.Throws<NumericsArgumentException>(() =>
            QrFactorization.Create(new ReadOnlyTensorSpan<NaInt<int>>([1, NaInt<int>.Na], [1, 2])));
        Assert.Throws<NumericsArgumentException>(() =>
            LuFactorization.Create(new ReadOnlyTensorSpan<double>([1, double.NaN], [2, 1])));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([double.PositiveInfinity], [1, 1])));
        Assert.Throws<OverflowException>(() =>
            QrFactorization.Create(new ReadOnlyTensorSpan<double>([double.MaxValue, double.MaxValue], [2, 1])));

        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<int>([2, 1, 0, 3], [2, 2]));
        Assert.Throws<NumericsArgumentException>(() => qr.ApplyQ([1, 2], new double[1]));
        Assert.Throws<NumericsArgumentException>(() => qr.Solve([1]));
        Assert.Throws<NumericsArgumentException>(() => qr.Solve([1, double.NegativeInfinity]));

        double[] data = [1, 2, 3, 0];
        Assert.Throws<InvalidOperationException>(() => Triangular.Solve(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), [1, 2], new double[2], Triangle.Upper));
        Assert.Throws<OverflowException>(() => Triangular.Solve(
            new ReadOnlyTensorSpan<double>([1, 0, 2, 1], [2, 2]), [1e308, 0], new double[2], Triangle.Lower));
        Assert.Throws<NumericsArgumentException>(() => Triangular.Solve(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), [1, 2], data, Triangle.Lower));
        Assert.Throws<ArgumentOutOfRangeException>(() => Triangular.Solve(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), [1, 2], new double[2], (Triangle)2));
    }

    private static void VerifySolution(double[] actual, int factor)
    {
        Assert.Equal(factor, actual[0], 2e-14);
        Assert.Equal(2 * factor, actual[1], 2e-14);
    }
}
