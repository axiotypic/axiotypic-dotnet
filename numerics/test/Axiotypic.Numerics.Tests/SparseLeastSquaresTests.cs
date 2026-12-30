// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class SparseLeastSquaresTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("sparse_least_squares.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NonzeroResidualIsOrthogonalToBothColumns()
    {
        var design = SparseMatrix.FromCompressedRows<double>(3, 2, [0, 1, 2, 4], [0, 1, 0, 1], [1, 1, 1, 1]);
        var fit = SparseLeastSquares.Solve(design, [1, 2, 4], cancellationToken: Token);
        Assert.True(fit.Converged);
        Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, fit.Status);
        Assert.Equal(2, fit.Iterations);
        var x = fit.Coefficients;
        Assert.Equal(4.0 / 3, x[0], 1e-13);
        Assert.Equal(7.0 / 3, x[1], 1e-13);
        var last = 4 - x[0] - x[1];
        Assert.Equal(1.0 / 3, last, 1e-13);
        Assert.Equal(0, 1 - x[0] + last, 1e-13);
        Assert.Equal(0, 2 - x[1] + last, 1e-13);
        Assert.Equal(1 / Math.Sqrt(3), fit.ResidualNorm, 1e-13);
        Assert.Equal(0, fit.NormalResidualNorm, 1e-13);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void MatchesDenseMinimumNormSolutionAndBothResidualNorms(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var test = ReferenceFile.Find(s_cases, name);
        var a = ReferenceFile.Doubles(test.GetProperty("design"));
        var b = ReferenceFile.Doubles(test.GetProperty("response"));
        var expected = ReferenceFile.Doubles(test.GetProperty("coefficients"));
        var tolerance = test.GetProperty("tolerance").GetDouble();
        var n = expected.Length;
        var design = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(a, [b.Length, n]));
        var fit = SparseLeastSquares.Solve(design, b, 1e-13, 1e-13, cancellationToken: Token);
        Assert.True(fit.Converged);
        Assert.Equal(n, fit.Coefficients.Length);
        for (var j = 0; j < n; j++)
        {
            Assert.Equal(expected[j], fit.Coefficients[j], tolerance);
        }

        // Use the original dense entries and the returned coefficients, independently of both sparse products.
        var normal = new double[n];
        var squares = 0.0;
        for (var i = 0; i < b.Length; i++)
        {
            var residual = b[i];
            for (var j = 0; j < n; j++)
            {
                residual -= a[i * n + j] * fit.Coefficients[j];
            }

            squares += residual * residual;
            for (var j = 0; j < n; j++)
            {
                normal[j] += a[i * n + j] * residual;
            }
        }

        var r = Math.Sqrt(squares);
        var ar = Math.Sqrt(normal.Sum(value => value * value));
        Assert.Equal(test.GetProperty("residualNorm").GetDouble(), r, 2e-11);
        Assert.Equal(test.GetProperty("normalResidualNorm").GetDouble(), ar, 2e-11);
        Assert.Equal(r, fit.ResidualNorm, 2e-11);
        Assert.Equal(ar, fit.NormalResidualNorm, 2e-11);
    }

    [Fact]
    public void ZeroResponseAndOrthogonalResponseNeedNoIterations()
    {
        var design = SparseMatrix.FromCompressedRows<double>(2, 1, [0, 1, 2], [0, 0], [1, 1]);
        var zero = SparseLeastSquares.Solve(design, [0, 0], cancellationToken: Token);
        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, zero.Status);
        Assert.Equal(0, zero.Iterations);
        Assert.Equal(0, zero.Coefficients[0]);
        Assert.Equal(0, zero.ResidualNorm);
        Assert.Equal(0, zero.NormalResidualNorm);

        var orthogonal = SparseLeastSquares.Solve(design, [3, -3], cancellationToken: Token);
        Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, orthogonal.Status);
        Assert.Equal(0, orthogonal.Iterations);
        Assert.Equal(0, orthogonal.Coefficients[0]);
        Assert.Equal(Math.Sqrt(18), orthogonal.ResidualNorm, 1e-14);
        Assert.Equal(0, orthogonal.NormalResidualNorm);

        var empty = SparseMatrix.FromCompressedRows<double>(2, 3, [0, 0, 0], [], []);
        var fit = SparseLeastSquares.Solve(empty, [3, 4], cancellationToken: Token);
        Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, fit.Status);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal([0.0, 0, 0], fit.Coefficients);
        Assert.Equal(5, fit.ResidualNorm);
    }

    [Fact]
    public void LimitReturnsTheFirstIterateUnlessAToleranceWasMet()
    {
        // Minimize along Aᵀb = [1, 2]. The optimal multiple is (1 + 4) / (1 + 16).
        var design = SparseMatrix.FromCompressedRows<double>(3, 2, [0, 1, 2, 2], [0, 1], [1, 2]);
        double[] response = [1, 1, 0];
        var fit = SparseLeastSquares.Solve(design, response, maxIterations: 1, cancellationToken: Token);
        Assert.False(fit.Converged);
        Assert.Equal(SparseLeastSquaresStatus.IterationLimit, fit.Status);
        Assert.Equal(1, fit.Iterations);
        Assert.Equal(5.0 / 17, fit.Coefficients[0], 1e-14);
        Assert.Equal(10.0 / 17, fit.Coefficients[1], 1e-14);
        var first = 1 - fit.Coefficients[0];
        var second = 1 - 2 * fit.Coefficients[1];
        Assert.Equal(double.Hypot(first, second), fit.ResidualNorm, 1e-14);
        Assert.Equal(double.Hypot(first, 2 * second), fit.NormalResidualNorm, 1e-14);

        var compatible = SparseLeastSquares.Solve(design, response, 0, 0.55, 1, Token);
        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, compatible.Status);
        response[2] = 10;
        var inconsistent = SparseLeastSquares.Solve(design, response, 0.05, 0, 1, Token);
        Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, inconsistent.Status);
    }

    [Theory]
    [InlineData(600)]
    [InlineData(1023)]
    public void AResponseInTheSmallColumnIsNotMistakenForAnOrthogonalResponse(int exponent)
    {
        var design = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1], [Math.ScaleB(1, exponent), 1]);
        var fit = SparseLeastSquares.Solve(design, [0, 1], 0, 0, 1, Token);

        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
        Assert.Equal(1, fit.Iterations);
        Assert.Equal([0.0, 1], fit.Coefficients);
        Assert.Equal(0, fit.ResidualNorm);
    }

    [Fact]
    public void ASubnormalColumnSurvivesTheInitialProductWithASmallResponse()
    {
        // Before normalizing the response, its largest entry is still only 2^-51 after scaling by 2^1023.
        var design = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1],
            [Math.ScaleB(1, -512), double.Epsilon]);
        var fit = SparseLeastSquares.Solve(design, [0, double.Epsilon], 0, 0, 1, Token);

        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
        Assert.Equal([0.0, 1], fit.Coefficients);
    }

    [Fact]
    public void AnExactlyOrthogonalResponseSurvivesNormalization()
    {
        // The response sums to zero before dividing by its irrational length.
        var design = SparseMatrix.FromCompressedRows<double>(3, 1, [0, 1, 2, 3], [0, 0, 0],
            [double.Epsilon, double.Epsilon, double.Epsilon]);
        var fit = SparseLeastSquares.Solve(design, [4, 16, -20], cancellationToken: Token);

        Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, fit.Status);
        Assert.Equal(0, fit.Iterations);
        Assert.Equal(0, fit.Coefficients[0]);
        Assert.Equal(Math.Sqrt(672), fit.ResidualNorm, 1e-14);
        Assert.Equal(0, fit.NormalResidualNorm);
    }

    [Fact]
    public void AFiniteCoefficientSurvivesScalingOfTheWorkingVectors()
    {
        var design = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1],
            [Math.ScaleB(1, -512), Math.ScaleB(1, -1024)]);
        var fit = SparseLeastSquares.Solve(design, [0, Math.ScaleB(1, -1022)], 0, 0, 1, Token);

        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
        Assert.Equal(1, fit.Iterations);
        Assert.Equal([0.0, 4], fit.Coefficients);
        Assert.Equal(0, fit.ResidualNorm);
    }

    [Fact]
    public void NormalResidualNormSurvivesUnderflowOfTheScaledProduct()
    {
        var small = Math.ScaleB(1, -100);
        var design = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 3], [0, 0, 1],
            [Math.ScaleB(1, 500), small, small]);
        var fit = SparseLeastSquares.Solve(design, [Math.ScaleB(1, 700), 0], 0, 0, 1, Token);

        // The first step fits the first column alone. The residual has length 2^100 to rounding,
        // and its dot product with the second column has magnitude 2^-100 times that length.
        Assert.Equal(SparseLeastSquaresStatus.IterationLimit, fit.Status);
        Assert.Equal(Math.ScaleB(1, 100), fit.ResidualNorm);
        Assert.Equal(1, fit.NormalResidualNorm);
    }

    [Theory]
    [InlineData(600, 400)]
    [InlineData(-600, -400)]
    [InlineData(-1074, -1074)]
    public void UniformScalingPreservesTheSolution(int designExponent, int responseExponent)
    {
        var a = Math.ScaleB(1, designExponent);
        var b = Math.ScaleB(1, responseExponent);
        var design = SparseMatrix.FromCompressedRows<double>(1, 1, [0, 1], [0], [a]);
        var fit = SparseLeastSquares.Solve(design, [b], 0, 0, 1, Token);
        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
        Assert.Equal(b / a, fit.Coefficients[0]);
        Assert.Equal(0, fit.ResidualNorm);
        Assert.Equal(0, fit.NormalResidualNorm);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    public void ScalesTheInputToTheTransposeProductBeforeSumming(double entry)
    {
        // Multiplying by the unit vector [1/2, 1/2, 1/2, 1/2] directly loses every term or overflows the sum.
        double[] column = [entry, entry, entry, entry];
        var design = SparseMatrix.FromCompressedRows<double>(4, 1, [0, 1, 2, 3, 4], [0, 0, 0, 0], column);
        var fit = SparseLeastSquares.Solve(design, column, cancellationToken: Token);
        Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
        Assert.Equal(1, fit.Coefficients[0], 1e-14);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RecoversTheCoefficientsInTheSciPyComparison(bool noisy, bool scaleColumns)
    {
        // As in sparse_least_squares.py, equal and opposite errors in repeated rows leave Aᵀb unchanged.
        const int Columns = 256;
        const int Rows = 8 * Columns;
        var rows = new int[3 * Rows];
        var columns = new int[3 * Rows];
        var values = new double[3 * Rows];
        var response = new double[Rows];
        int[] weights = [4, -2, 1];
        for (var i = 0; i < Rows; i++)
        {
            for (var k = 0; k < weights.Length; k++)
            {
                var j = (i + k) % Columns;
                var index = 3 * i + k;
                rows[index] = i;
                columns[index] = j;
                values[index] = weights[k] * (scaleColumns ? 1 + j % 8 : 1);
                response[i] += values[index] * (j % 13 - 6);
            }

            if (noisy)
            {
                response[i] += i < Rows / 2 ? 1 : -1;
            }
        }

        var design = SparseMatrix.FromCoordinates<double>(Rows, Columns, rows, columns, values);
        var fit = SparseLeastSquares.Solve(design, response, 1e-8, 1e-8, cancellationToken: Token);
        var status = noisy
            ? SparseLeastSquaresStatus.NormalResidualTolerance : SparseLeastSquaresStatus.ResidualTolerance;
        Assert.Equal(status, fit.Status);
        for (var j = 0; j < Columns; j++)
        {
            Assert.Equal(j % 13 - 6, fit.Coefficients[j], 1e-4);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void DoublingTheRowCountNeedsOnlyLinearStorage()
    {
        const int Columns = 16384;
        var small = Measure(65536);
        var large = Measure(131072);
        Assert.True(large <= 2 * small);

        static long Measure(int rows)
        {
            // Repeat [2, 1] and [1, 2] in disjoint column pairs. The two singular values need two steps.
            var offsets = new int[rows + 1];
            var indices = new int[2 * rows];
            var values = new double[2 * rows];
            var response = new double[rows];
            for (var i = 0; i < rows; i++)
            {
                offsets[i + 1] = 2 * i + 2;
                indices[2 * i] = i % Columns & ~1;
                indices[2 * i + 1] = indices[2 * i] + 1;
                values[2 * i] = 2 - i % 2;
                values[2 * i + 1] = 1 + i % 2;
                response[i] = 5 - i % 2;
            }

            var design = SparseMatrix.FromCompressedRows<double>(rows, Columns, offsets, indices, values);
            var token = Token;
            var fit = SparseLeastSquares.Solve(design, response, cancellationToken: token);
            Assert.Equal(SparseLeastSquaresStatus.ResidualTolerance, fit.Status);
            Assert.Equal(2, fit.Iterations);
            for (var j = 0; j < Columns; j++)
            {
                Assert.Equal(2 - j % 2, fit.Coefficients[j], 1e-9);
            }

            var bytes = AllocationCounter.Allocated(() =>
                SparseLeastSquares.Solve(design, response, cancellationToken: token));
            TestContext.Current.TestOutputHelper?.WriteLine($"{rows} rows, {fit.Iterations} iterations, {bytes} bytes");
            // One row vector, three column vectors, at most one rented column vector and array headers.
            Assert.InRange(bytes, 0, sizeof(double) * (rows + 4L * Columns) + 8192);
            return bytes;
        }
    }

    [Fact]
    public void RejectsInvalidInputsAndHonorsCancellationBeforeSolving()
    {
        var design = SparseMatrix.FromCompressedRows<double>(1, 1, [0, 1], [0], [1]);
        var noRows = SparseMatrix.FromCompressedRows<double>(0, 1, [0], [], []);
        var noColumns = SparseMatrix.FromCompressedRows<double>(1, 0, [0, 0], [], []);
        Assert.Throws<ArgumentNullException>("design", () =>
            SparseLeastSquares.Solve(null!, [1], cancellationToken: Token));
        Assert.Throws<NumericsArgumentException>("design", () =>
            SparseLeastSquares.Solve(noRows, [], cancellationToken: Token));
        Assert.Throws<NumericsArgumentException>("design", () =>
            SparseLeastSquares.Solve(noColumns, [1], cancellationToken: Token));
        Assert.Throws<NumericsArgumentException>("response", () =>
            SparseLeastSquares.Solve(design, [], cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () =>
            SparseLeastSquares.Solve(design, [1], maxIterations: 0, cancellationToken: Token));
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<NumericsArgumentException>("response", () =>
                SparseLeastSquares.Solve(design, [value], cancellationToken: Token));
            Assert.Throws<NumericsArgumentException>("design", () =>
                SparseLeastSquares.Solve(design.ScaleColumns([value]), [0], cancellationToken: Token));
        }

        foreach (var value in new[] { -1.0, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("designTolerance", () =>
                SparseLeastSquares.Solve(design, [1], designTolerance: value, cancellationToken: Token));
            Assert.Throws<ArgumentOutOfRangeException>("responseTolerance", () =>
                SparseLeastSquares.Solve(design, [1], responseTolerance: value, cancellationToken: Token));
        }

        var token = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            SparseLeastSquares.Solve(design, [0], cancellationToken: token));
        Assert.Equal(token, error.CancellationToken);
    }
}
