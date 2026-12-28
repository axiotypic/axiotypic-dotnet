// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

public sealed class SpectralTests
{
    [Fact]
    public void PseudoInverseDoesNotAllocateAMatrixForAnIncompleteVector()
    {
        const int Rows = 129, Columns = 16;
        var rng = new Pcg64Dxsm(321);
        var data = new double[Rows * Columns];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = rng.NextDouble() - 0.5;
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(data, [Rows, Columns]));
        var bytes = AllocationCounter.Allocated(() => svd.GetPseudoInverse());
        const int ResultBytes = sizeof(double) * Rows * Columns;
        Assert.InRange(bytes, ResultBytes, ResultBytes + ResultBytes / 2);

        // The last column always falls outside a complete vector. It solves for the last coordinate vector.
        var inverse = svd.GetPseudoInverse();
        var rhs = new double[Rows];
        rhs[^1] = 1;
        var expected = svd.Solve(rhs);
        for (var i = 0; i < Columns; i++)
        {
            Assert.Equal(expected[i], inverse[i, Rows - 1]);
        }
    }

    [Theory]
    [InlineData(5, 3)]
    [InlineData(19, 2)]
    [InlineData(24, 20)]
    public void IntegerProductsWithKnownRankHaveOrthonormalBases(int n, int rank)
    {
        var rng = new Pcg64Dxsm(11004);
        for (var trial = 0; trial < 10; trial++)
        {
            var m = n + trial;
            var a = new double[m * n];
            var b = new double[m];
            // Both factors contain an identity block so the rank is known exactly.
            for (var k = 0; k < rank; k++)
            {
                var row = new double[n];
                for (var j = 0; j < n; j++)
                {
                    row[j] = j < rank ? (j == k ? 1 : 0) : (int)(rng.NextDouble() * 9) - 4;
                }

                for (var i = 0; i < m; i++)
                {
                    var factor = i < rank ? (i == k ? 1 : 0) : (int)(rng.NextDouble() * 9) - 4;
                    b[i] += factor * (k + 1);
                    for (var j = 0; j < n; j++)
                    {
                        a[i * n + j] += factor * row[j];
                    }
                }
            }

            var matrix = new ReadOnlyTensorSpan<double>(a, [m, n]);
            var svd = SvdFactorization.Create(matrix);
            Assert.Equal(rank, svd.Rank);
            SpectralReferenceTests.Orthonormal(svd.GetU(full: true).ToRowMajor(), m, m);
            SpectralReferenceTests.Orthonormal(svd.GetVT().ToRowMajor(), n, n);
            var fit = LeastSquares.SolveMinimumNorm(matrix, b);
            Assert.InRange(fit.ResidualNorm, 0, 1e-10);
        }
    }

    [Fact]
    public void RotationGivesTheSameResultAtEveryPosition()
    {
        for (var length = 1; length <= 20; length++)
        {
            var x = new double[length];
            var y = new double[length];
            Array.Fill(x, 0.1);
            Array.Fill(y, 0.7);
            Jacobi.Rotate(x, y, cosine: 0.8, tangent: 0.75);
            Assert.All(x, value => Assert.Equal(0.8 * (0.1 - 0.75 * 0.7), value));
            Assert.All(y, value => Assert.Equal(0.8 * (0.7 + 0.75 * 0.1), value));
        }
    }

    // The order is high enough for a rounding bias in each rotation to add up to more than the tolerance.
    [Fact]
    public void ManyRotationsLeaveEigenvectorsAtUnitLength()
    {
        const int n = 100;
        var rng = new Pcg64Dxsm(4601);
        var a = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                a[i * n + j] = a[j * n + i] = 2 * rng.NextDouble() - 1;
            }
        }

        var vectors = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(a, [n, n])).GetEigenvectors()
            .ToRowMajor();
        for (var j = 0; j < n; j++)
        {
            UnitLength(vectors.Where((_, index) => index % n == j));
        }
    }

    [Fact]
    public void ManyRotationsLeaveRightSingularVectorsAtUnitLength()
    {
        const int n = 100;
        var rng = new Pcg64Dxsm(4602);
        var a = new double[n * n];
        for (var i = 0; i < a.Length; i++)
        {
            a[i] = 2 * rng.NextDouble() - 1;
        }

        var vectors = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [n, n])).GetVT().ToRowMajor();
        for (var i = 0; i < n; i++)
        {
            UnitLength(vectors.Skip(i * n).Take(n));
        }
    }

    private static void UnitLength(IEnumerable<double> vector)
    {
        var excess = vector.Aggregate((ExactFraction)(-1L), (sum, value) => sum + (ExactFraction)value * value);
        Assert.Equal(0, excess.ToDouble(), 40 * Math.ScaleB(1, -52));
    }

    [Fact]
    public void LargeRankUsesPooledWorkspaceWithOverlappingResponse()
    {
        const int n = 131;
        var diagonal = new double[n * n];
        var response = new double[n];
        for (var i = 0; i < n; i++)
        {
            diagonal[i * n + i] = i + 1;
            response[i] = (i + 1) * 2;
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(diagonal, [n, n]));
        svd.Solve(response, response);
        Assert.All(response, entry => Assert.Equal(2, entry));
    }

    [Fact]
    public void OwnsFactorsAndReturnsIndependentCopies()
    {
        double[] source = [3, -1, -1, 3];
        var matrix = new ReadOnlyTensorSpan<double>(source, [2, 2]);
        var svd = SvdFactorization.Create(matrix);
        var eigen = SymmetricEigenDecomposition.Create(matrix);
        Assert.Equal<double[]>([3, -1, -1, 3], source);
        Array.Clear(source);
        svd.GetU().AsTensorSpan().Clear();
        svd.GetVT(full: true).AsTensorSpan().Clear();
        eigen.GetEigenvectors().AsTensorSpan().Clear();
        svd.GetPseudoInverse().AsTensorSpan().Clear();
        Assert.Equal<double[]>([2, 4], eigen.Eigenvalues.ToArray());
        SpectralReferenceTests.Orthonormal(eigen.GetEigenvectors().ToRowMajor(), 2, 2);
        Assert.Equal(1, svd.Solve([2, 2])[0], 1e-14);
        Assert.Equal(-1, svd.Solve([4, -4])[1], 1e-14);
        Assert.Equal(0.375, svd.GetPseudoInverse().ToRowMajor()[0], 1e-14);
    }

    [Fact]
    public void OverlapAndSpareDestinationElementsAreSupported()
    {
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<int>([1, 0, 1, 0, 1, 0], [2, 3]));
        double[] data = [6, -2, 7, 8, 9];
        svd.Solve(data.AsSpan(0, 2), data.AsSpan(1));
        Assert.Equal(3, data[1], 1e-14);
        Assert.Equal(-2, data[2], 1e-14);
        Assert.Equal(3, data[3], 1e-14);
        Assert.Equal(9, data[4]);
        Assert.Equal(6, data[0]);
    }

    [Fact]
    public void StridedMixedTypeInputsUseLogicalIndices()
    {
        int[] data = [1, 0, 0, 1, 1, 1];
        var matrix = new ReadOnlyTensorSpan<int>(data, [2, 3], [1, 2]);
        var response = new ReadOnlyTensorSpan<float>([3, float.NaN, 3], [2], [2]);
        var result = LeastSquares.SolveMinimumNorm(matrix, response);
        Assert.Equal(2, result.Rank);
        Assert.Equal(1, result.Coefficients[0], 1e-14);
        Assert.Equal(1, result.Coefficients[1], 1e-14);
        Assert.Equal(2, result.Coefficients[2], 1e-14);
        var symmetric = new ReadOnlyTensorSpan<float>([2, 1, float.NaN, 1, 2], [2, 2], [3, 1]);
        Assert.Equal<double[]>([1, 3], SymmetricEigenDecomposition.ComputeEigenvalues(symmetric));
    }

    [Fact]
    public void ExactCutoffIsExcludedAndToleranceCanSuppressEveryDirection()
    {
        var matrix = new ReadOnlyTensorSpan<int>([8, 0, 0, 2], [2, 2]);
        var svd = SvdFactorization.Create(matrix);
        Assert.Equal(2, svd.Rank);
        Assert.Equal(2, svd.GetRank(double.BitDecrement(0.25)));
        Assert.Equal(1, svd.GetRank(0.25));
        Assert.Equal(0, svd.GetRank(1));
        Assert.Equal<double[]>([1, 0], svd.Solve([8, 2], 0.25));
        Assert.Equal<double[]>([0.125, 0, 0, 0], svd.GetPseudoInverse(0.25).ToRowMajor());
        Assert.Equal<double[]>([0, 0, 0, 0], svd.GetPseudoInverse(1).ToRowMajor());
        double[] overlapping = [8, 2, 9];
        svd.Solve(overlapping.AsSpan(0, 2), overlapping, 1);
        Assert.Equal<double[]>([0, 0, 9], overlapping);
        var fit = LeastSquares.SolveMinimumNorm(matrix, new[] { 3, 4 }, double.MaxValue);
        Assert.Equal(0, fit.Rank);
        Assert.Equal(2, fit.DegreesOfFreedom);
        Assert.Equal<double[]>([0, 0], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([3, 4], fit.Residuals.ToArray());
        Assert.Equal(5, fit.ResidualNorm);
    }

    [Fact]
    public void MinimumNormIsExplicitAndKeepsOriginalColumnUnits()
    {
        int[] data = [1, 2, 2, 4, 3, 6];
        Assert.Throws<InvalidOperationException>(() => LeastSquares.Create(new ReadOnlyTensorSpan<int>(data, [3, 2])));
        Assert.Throws<InvalidOperationException>(() => MultipleLinearRegression.Fit(
            new ReadOnlyTensorSpan<int>(data, [3, 2]), new[] { 5, 10, 15 }, includeIntercept: false));
        var fit = LeastSquares.SolveMinimumNorm(new ReadOnlyTensorSpan<int>(data, [3, 2]), new[] { 5, 10, 15 });
        Assert.Equal(1, fit.Rank);
        Assert.Equal(2, fit.DegreesOfFreedom);
        Assert.Equal(1, fit.Coefficients[0], 1e-14);
        Assert.Equal(2, fit.Coefficients[1], 1e-14);
        Assert.InRange(fit.ResidualNorm, 0, 1e-13);
    }

    [Fact]
    public void CloseColumnsRetainTheSmallDirectionUntilTruncated()
    {
        const double delta = 1e-14;
        var a = new ReadOnlyTensorSpan<double>([1, 1, delta, -delta], [2, 2]);
        var svd = SvdFactorization.Create(a);
        Assert.Equal(2, svd.Rank);
        Assert.Equal(Math.Sqrt(2), svd.SingularValues[1] / delta, 1e-14);
        var x = svd.Solve([0, 2 * delta]);
        Assert.Equal(1, x[0], 1e-14);
        Assert.Equal(-1, x[1], 1e-14);
        Assert.Equal<double[]>([0, 0], svd.Solve([0, 2 * delta], 1e-10));
    }

    [Fact]
    public void NormalProductsCanCancelToASubnormalCoefficient()
    {
        double[] basis = [0.7071067811865475, -0.7071067811865475];
        Scaled[] weights = [new(1e-307, 0), new(1.0000000000000027e-307, 0)];
        Assert.Equal(-40 * double.Epsilon, SpectralProduct.Combine(basis, 0, 1, weights));
    }

    [Fact]
    public void RankUsesTheExactCutoffWhenTheRoundedRatioEqualsTolerance()
    {
        var large = Math.ScaleB(1, 1023);
        var cutoff = Math.ScaleB(1, -51);
        var small = 1.25 * cutoff;
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(
            [large, 0, 0, 0, small, 0, 0, 0, cutoff], [3, 3]));
        Assert.Equal(double.Epsilon, small / large);
        Assert.Equal(2, svd.GetRank(double.Epsilon));
        Assert.Equal<double[]>([1, 1, 0], svd.Solve([large, small, cutoff], double.Epsilon));
        Assert.Equal(1 / small, svd.GetPseudoInverse(double.Epsilon).ToRowMajor()[4]);
    }

    [Fact]
    public void RankKeepsAValueJustAboveTheExactNormalCutoff()
    {
        // The nearest double to 1/3 is slightly smaller than 1/3.
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<int>([3, 0, 0, 1], [2, 2]));
        Assert.Equal(2, svd.GetRank(1.0 / 3));
        Assert.Equal(1, svd.GetRank(double.BitIncrement(1.0 / 3)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void IndependentTinyBlockKeepsItsSpectrumAndEigenvectors(int isolated)
    {
        const double e = double.Epsilon;
        var a = new double[16];
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                if (i != j && i != isolated && j != isolated)
                {
                    a[4 * i + j] = e;
                }
            }
        }

        a[5 * isolated] = 1;
        var matrix = new ReadOnlyTensorSpan<double>(a, [4, 4]);
        var eigen = SymmetricEigenDecomposition.Create(matrix);
        double[] expected = [-e, -e, 2 * e, 1];
        Assert.Equal(expected, eigen.Eigenvalues.ToArray());
        Assert.Equal(expected, SymmetricEigenDecomposition.ComputeEigenvalues(matrix));
        var vectors = eigen.GetEigenvectors().ToRowMajor();
        SpectralReferenceTests.Orthonormal(vectors, 4, 4);
        Assert.Equal(1, Math.Abs(vectors[4 * isolated + 3]));
        for (var i = 0; i < 4; i++)
        {
            var expectedEntry = i == isolated ? 0 : 1 / Math.Sqrt(3);
            Assert.Equal(expectedEntry, Math.Abs(vectors[4 * i + 2]), 1e-14);
        }
    }

    [Fact]
    public void OriginalColumnUnitsCanChangeTheRetainedRankComparedWithQr()
    {
        var design = new ReadOnlyTensorSpan<double>([1, 1e-17, 2, 3e-17, 3, 2e-17, 4, 5e-17], [4, 2]);
        double[] response = [1, 2, 2, 4];
        var qr = LeastSquares.Solve(design, response);
        var truncated = LeastSquares.SolveMinimumNorm(design, response);
        var complete = LeastSquares.SolveMinimumNorm(design, response, 0);
        Assert.Equal(2, qr.Rank);
        Assert.Equal(1, truncated.Rank);
        Assert.Equal(0.7, truncated.ResidualSumOfSquares, 1e-14);
        Assert.Equal(2, complete.Rank);
        Assert.Equal(qr.ResidualSumOfSquares, complete.ResidualSumOfSquares, 1e-14);
    }

    [Fact]
    public void CutoffRemainsRelativeForSubnormalSpectra()
    {
        var matrix = new ReadOnlyTensorSpan<double>([double.Epsilon], [1, 1]);
        var svd = SvdFactorization.Create(matrix);
        Assert.Equal(1, svd.GetRank(0.75));
        Assert.Equal(0, svd.GetRank(1));
        Assert.Equal<double[]>([1], svd.Solve([double.Epsilon], 0.75));
    }

    [Fact]
    public void LongColumnsWithLargeCancelingBlocksConverge()
    {
        const int m = 65536;
        var a = new double[2 * m];
        for (var i = 0; i < m; i++)
        {
            a[2 * i] = 1;
            a[2 * i + 1] = i < m / 2 ? 2 : -1;
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [m, 2]));
        Assert.Equal(2, svd.Rank);
        var u = svd.GetU().ToRowMajor();
        var dot = 0.0;
        for (var i = 0; i < m / 2; i++)
        {
            dot += u[2 * i] * u[2 * i + 1] + u[2 * i + m] * u[2 * i + m + 1];
        }

        Assert.InRange(Math.Abs(dot), 0, 2e-13);
    }

    [Fact]
    public void IndependentColumnsKeepTheirScales()
    {
        var matrix = new ReadOnlyTensorSpan<double>([1e300, 0, 0, 1e-300], [2, 2]);
        var svd = SvdFactorization.Create(matrix);
        Assert.Equal<double[]>([1e300, 1e-300], svd.SingularValues.ToArray());
        Assert.Equal(1, svd.Rank);
        Assert.Equal(2, svd.GetRank(0));
        Assert.Equal<double[]>([1, 0], svd.Solve([1e300, -1e-300]));
        Assert.Equal<double[]>([1, -1], svd.Solve([1e300, -1e-300], 0));
        Assert.Equal<double[]>([1e-300, 1e300], SymmetricEigenDecomposition.ComputeEigenvalues(matrix));
    }

    [Theory]
    [InlineData(500, -500)]
    [InlineData(-500, 500)]
    [InlineData(750, -750)]
    public void TinyColumnIsProjectedEvenWhenRotationUnderflows(int first, int second)
    {
        var x = Math.ScaleB(1, first);
        var y = Math.ScaleB(1, second);
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>([x, y, 0, y], [2, 2]));
        SpectralReferenceTests.Orthonormal(svd.GetU().ToRowMajor(), 2, 2);
        Assert.Equal(first > second ? 1 : Math.Sqrt(2), svd.SingularValues[0] / Math.Max(x, y), 1e-14);
        var product = svd.SingularValues[0] * svd.SingularValues[1];
        Assert.Equal(x * y, product, 1e-14);
    }

    [Fact]
    public void SubnormalResidualsAccumulateBeforeRoundingTheNorm()
    {
        const double e = double.Epsilon;
        var zero = new ReadOnlyTensorSpan<double>(new double[4], [4, 1]);
        var fit = LeastSquares.SolveMinimumNorm(zero, new[] { e, -e, e, -e });
        Assert.Equal(2 * e, fit.ResidualNorm);
        Assert.Equal(0, fit.ResidualSumOfSquares);
    }

    [Fact]
    public void SubnormalFittedValuesRoundOnceAfterCancellation()
    {
        const double e = double.Epsilon;
        var a = new ReadOnlyTensorSpan<double>([1, 0, 0, 1, 3 * e, -e], [3, 2]);
        var fit = LeastSquares.SolveMinimumNorm(a, new[] { 0.5, Math.ScaleB(1, -60), 0 });
        // The final product is just below the midpoint between one and two subnormal units.
        Assert.Equal(e, fit.FittedValues[2]);
        Assert.Equal(-e, fit.Residuals[2]);
    }

    [Fact]
    public void SubnormalNormAndProjectionStayScaledThroughDivision()
    {
        const double e = double.Epsilon;
        var column = new ReadOnlyTensorSpan<double>([e, e], [2, 1]);
        var svd = SvdFactorization.Create(column);
        Assert.Equal(e, svd.SingularValues[0]);
        SpectralReferenceTests.Orthonormal(svd.GetU().ToRowMajor(), 2, 1);
        Assert.Equal(1, svd.Solve([e, e])[0], 1e-14);
        Assert.Throws<OverflowException>(() => svd.GetPseudoInverse());
        var tiny = new ReadOnlyTensorSpan<double>([2 * e, e, e, 2 * e], [2, 2]);
        Assert.Equal<double[]>([e, 3 * e], SymmetricEigenDecomposition.ComputeEigenvalues(tiny));
        Assert.Equal<double[]>([3 * e, e], SvdFactorization.ComputeSingularValues(tiny));
    }

    [Fact]
    public void ProjectionCanExceedDoubleRangeBeforeDivision()
    {
        var matrix = new ReadOnlyTensorSpan<double>([2, 2], [2, 1]);
        var svd = SvdFactorization.Create(matrix);
        double[] rhs = [double.MaxValue, double.MaxValue];
        Assert.Equal(0.5, svd.Solve(rhs)[0] / double.MaxValue, 1e-15);
        Assert.Equal(0, svd.Solve([double.MaxValue, -double.MaxValue])[0]);
        var wide = SvdFactorization.Create(new ReadOnlyTensorSpan<double>([0.5, 0.5], [1, 2]));
        var result = wide.Solve([1.5e308]);
        Assert.Equal(1.5, result[0] / 1e308, 1e-14);
        Assert.Equal(1.5, result[1] / 1e308, 1e-14);
    }

    [Fact]
    public void ScaledEigenRotationHandlesOppositeLargeDiagonals()
    {
        var a = new ReadOnlyTensorSpan<double>([1.2e308, 5e307, 5e307, -1.2e308], [2, 2]);
        var eigen = SymmetricEigenDecomposition.Create(a);
        Assert.Equal(-1.3, eigen.Eigenvalues[0] / 1e308, 1e-14);
        Assert.Equal(1.3, eigen.Eigenvalues[1] / 1e308, 1e-14);
        SpectralReferenceTests.Orthonormal(eigen.GetEigenvectors().ToRowMajor(), 2, 2);
    }

    [Fact]
    public void RejectsUnrepresentableFactors()
    {
        double[] data = [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue];
        Assert.Throws<OverflowException>(() => SvdFactorization.Create(new ReadOnlyTensorSpan<double>(data, [2, 2])));
        Assert.Throws<OverflowException>(() => SymmetricEigenDecomposition.Create(
            new ReadOnlyTensorSpan<double>(data, [2, 2])));
    }

    [Fact]
    public void RejectsInvalidShapesAndMissingValues()
    {
        Assert.Throws<NumericsArgumentException>(() => SvdFactorization.Create(default(ReadOnlyTensorSpan<int>)));
        Assert.Throws<NumericsArgumentException>(() => SvdFactorization.ComputeSingularValues(
            new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 2])));
        Assert.Throws<NumericsArgumentException>(() => SvdFactorization.Create(
            new ReadOnlyTensorSpan<NaInt<int>>([1, NaInt<int>.Na], [2, 1])));
        Assert.Throws<NumericsArgumentException>(() => SymmetricEigenDecomposition.Create(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2])));
        Assert.Throws<NumericsArgumentException>(() => SymmetricEigenDecomposition.ComputeEigenvalues(
            new ReadOnlyTensorSpan<double>([1, 2, double.BitIncrement(2), 1], [2, 2])));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<double>([1, 1], [2, 1]), new[] { 1 }));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<double>([1, 1], [2, 1]), new ReadOnlyTensorSpan<int>([1, 2], [2, 1])));
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<int>([1, 2], [2, 1]));
        Assert.Throws<NumericsArgumentException>(() => svd.Solve([1]));
        Assert.Throws<NumericsArgumentException>(() => svd.Solve([1, 2], Span<double>.Empty));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsNonfiniteValues(double bad)
    {
        Assert.Throws<NumericsArgumentException>(() => SvdFactorization.Create(
            new ReadOnlyTensorSpan<double>([bad], [1, 1])));
        Assert.Throws<NumericsArgumentException>(() => SymmetricEigenDecomposition.Create(
            new ReadOnlyTensorSpan<double>([bad], [1, 1])));
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<int>([1], [1, 1]));
        Assert.Throws<NumericsArgumentException>(() => svd.Solve([bad]));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<int>([1], [1, 1]), new[] { bad }));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsInvalidTolerance(double tolerance)
    {
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<int>([1], [1, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => svd.GetRank(tolerance));
        Assert.Throws<ArgumentOutOfRangeException>(() => svd.Solve([1], tolerance));
        Assert.Throws<ArgumentOutOfRangeException>(() => svd.GetPseudoInverse(tolerance));
        // Factoring this matrix would overflow. Validate the tolerance first.
        double[] data = [double.MaxValue, double.MaxValue];
        Assert.Throws<ArgumentOutOfRangeException>("relativeTolerance", () => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<double>(data, [2, 1]), new[] { 1, 2 }, tolerance));
        Assert.Throws<ArgumentOutOfRangeException>("relativeTolerance", () => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<double>(data, [2, 1]), new ReadOnlyTensorSpan<int>([1, 2]), tolerance));
    }
}
