// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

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
        var r = qr.GetR();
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
        Assert.Equal(Math.Sqrt(32), Math.Abs(qr.GetR()[0] / scale), 1e-14);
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
        // Adjacent columns use a vectorised product. Columns with a gap between them cannot.
        var n = expected.Length;
        var spaced = new double[2 * matrix.Length];
        Array.Fill(spaced, double.NaN);
        for (var i = 0; i < matrix.Length; i++)
        {
            spaced[2 * i] = matrix[i];
        }

        double[] x = [.. rightHandSide];
        Triangular.Solve(new ReadOnlyTensorSpan<double>(matrix, [n, n]), x, x, Triangle.Lower);
        Assert.Equal(expected, x);
        x = [.. rightHandSide];
        Triangular.Solve(new ReadOnlyTensorSpan<double>(spaced, [n, n], [2 * n, 2]), x, x, Triangle.Lower);
        Assert.Equal(expected, x);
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
        Assert.Equal(5 * unit, Math.Abs(qr.GetR()[0]));
        Assert.Equal(1, qr.Solve(values)[0]);
    }

    [Fact]
    public void ReusingFactorsIsIndependentOfSourceAndMaterialisedCopies()
    {
        double[] input = [4, 2, 2, 5];
        var matrix = new ReadOnlyTensorSpan<double>(input, [2, 2]);
        var qr = QrFactorization.Create(matrix, pivotColumns: true);
        var lu = LuFactorization.Create(matrix);
        var chol = CholeskyFactorization.Create(matrix);
        Array.Clear(input);
        Array.Clear(qr.GetQ());
        Array.Clear(qr.GetR());
        Array.Clear(lu.GetL());
        Array.Clear(lu.GetU());
        Array.Clear(chol.GetL());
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
        Assert.Equal<double[]>([0, 3, 0, 4], singular.GetU());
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
        Assert.Equal<double[]>([2, 0, 0, 1, 3, 0, -1, 2, 3], lower);
        Array.Clear(lower);
        var solution = chol.Solve([2, 37, 50]);
        Assert.Equal(1, solution[0], 1e-14);
        Assert.Equal(2, solution[1], 1e-14);
        Assert.Equal(3, solution[2], 1e-14);
    }

    [Fact]
    public void LargeIntegerSystemRecoversTheExactFactorAndSolution()
    {
        // The reference matrices are too small to reach the vectorised Cholesky rows.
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
        var lower = chol.GetL();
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
    public void CholeskyRejectsAsymmetricIndefiniteAndSemidefiniteInputs()
    {
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([4, 1, 0, 3], [2, 2])));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2, 2, 1], [2, 2])));
        Assert.Throws<NumericsArgumentException>(() =>
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 1, 1, 1], [2, 2])));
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
