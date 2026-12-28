// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class TridiagonalEigenTests
{
    // Around the sizes of a vector, a block of reflections, a strip of columns and a group of sweeps.
    public static TheoryData<int> Orders => [16, 17, 31, 32, 33, 34, 63, 64, 65, 66, 97, 150];

    [Theory]
    [MemberData(nameof(Orders))]
    public void RandomMatricesMatchTheJacobiMethod(int n)
    {
        var rng = new Pcg64Dxsm(12001);
        var a = Symmetric(n, (_, _) => 2 * rng.NextDouble() - 1);
        var expected = new double[n];
        SymmetricEigenDecomposition.DecomposeByRotations((double[])a.Clone(), n, expected, null);
        Check(a, n, expected);
    }

    // The eigenvalues are 4 sin²(kπ / 2(n + 1)), which are close together at both ends.
    [Theory]
    [MemberData(nameof(Orders))]
    public void SecondDifferencesHaveTheirKnownSpectrum(int n)
    {
        var a = Symmetric(n, (i, j) => i == j ? 2 : i == j + 1 ? -1 : 0);
        var expected = Enumerable.Range(1, n).Select(k => 4 * Math.Pow(Math.Sin(k * Math.PI / (2 * (n + 1))), 2));
        var vectors = Check(a, n, [.. expected]);
        for (var k = 0; k < n; k++)
        {
            var sign = Math.Sign(vectors[k]);
            for (var i = 0; i < n; i++)
            {
                var sine = Math.Sqrt(2.0 / (n + 1)) * Math.Sin((i + 1) * (k + 1) * Math.PI / (n + 1));
                Assert.Equal(sine, sign * vectors[i * n + k], 1e-11);
            }
        }
    }

    // The eigenvalues 2 cos(2kπ / n) come in pairs except at k = 0 and, for even n, k = n/2.
    [Theory]
    [MemberData(nameof(Orders))]
    public void ARingOfNeighborsHasItsKnownSpectrum(int n)
    {
        var a = Symmetric(n, (i, j) => i - j == 1 || i - j == n - 1 ? 1 : 0);
        Check(a, n, [.. Enumerable.Range(0, n).Select(k => 2 * Math.Cos(2 * Math.PI * k / n)).Order()]);
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void EqualCovariancesGiveOneRepeatedEigenvalue(int n)
    {
        var a = Symmetric(n, (i, j) => i == j ? 2 : 1);
        Check(a, n, [.. Enumerable.Repeat(1.0, n - 1), n + 1]);
    }

    // The reduction may leave out only what is as small as a rounding error.
    [Fact]
    public void WeakCovariancesCount()
    {
        const int n = 40;
        const double weak = 1e-12;
        var a = Symmetric(n, (i, j) => i == j ? 1 : weak);
        Check(a, n, [.. Enumerable.Repeat(1 - weak, n - 1), 1 + (n - 1) * weak]);
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void AProductOfOneVectorHasOneNonzeroEigenvalue(int n)
    {
        var a = Symmetric(n, (i, j) => (i % 7 - 3) * (j % 7 - 3));
        var square = Enumerable.Range(0, n).Sum(i => (i % 7 - 3) * (i % 7 - 3));
        Check(a, n, [.. Enumerable.Repeat(0.0, n - 1), square]);
    }

    [Fact]
    public void AnyLargeMatrixOfZerosHasZeroEigenvalues()
    {
        const int n = 40;
        var eigen = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(new double[n * n], [n, n]));
        Assert.Equal(new double[n], eigen.Eigenvalues.ToArray());
        SpectralReferenceTests.Orthonormal(eigen.GetEigenvectors().ToRowMajor(), n, n);
    }

    [Fact]
    public void DiagonalMatricesKeepTheirEntries()
    {
        const int n = 40;
        var a = Symmetric(n, (i, j) => i == j ? (i * 27 % n - 11) / 3.0 : 0);
        var vectors = Check(a, n, [.. Enumerable.Range(0, n).Select(i => (i - 11) / 3.0)], tolerance: 0);
        for (var i = 0; i < n; i++)
        {
            Assert.Equal(1, Math.Abs(vectors[i * n + i * 27 % n]));
        }
    }

    [Theory]
    [InlineData(1010)]
    [InlineData(-1010)]
    public void APowerOfTwoScalesTheResultExactly(int exponent)
    {
        const int n = 50;
        var a = Symmetric(n, (i, j) => i == j ? 3 * n : (i * j + i + j) % 17 - 8);
        var scaled = a.Select(value => Math.ScaleB(value, exponent)).ToArray();
        var expected = Decompose(a, n);
        var actual = Decompose(scaled, n);
        Assert.Equal(expected.Eigenvalues.ToArray().Select(value => Math.ScaleB(value, exponent)),
            actual.Eigenvalues.ToArray());
        Assert.Equal(expected.GetEigenvectors().ToRowMajor(), actual.GetEigenvectors().ToRowMajor());
    }

    [Fact]
    public void SubnormalEntriesKeepTheirDigits()
    {
        const int n = 20;
        var a = Symmetric(n, (i, j) => i == j ? 2 * double.Epsilon : double.Epsilon);
        Assert.Equal([.. Enumerable.Repeat(double.Epsilon, n - 1), (n + 1) * double.Epsilon],
            Decompose(a, n).Eigenvalues.ToArray());
    }

    [Fact]
    public void AnEigenvalueAboveTheRangeOverflows()
    {
        const int n = 20;
        var a = new double[n * n];
        Array.Fill(a, double.MaxValue);
        Assert.Throws<OverflowException>(() => TridiagonalEigen.TryDecompose(a, n, new double[n], null));
        Assert.Throws<OverflowException>(() => Decompose(a, n));
    }

    private static double[] Symmetric(int n, Func<int, int, double> entry)
    {
        var a = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                a[i * n + j] = a[j * n + i] = entry(i, j);
            }
        }

        return a;
    }

    private static SymmetricEigenDecomposition Decompose(double[] a, int n)
        => SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(a, [n, n]));

    // Checks that the reduction applies, and that the residual A Q - Q Λ is small next to the largest eigenvalue.
    // Returns Q by rows.
    private static double[] Check(double[] a, int n, double[] expected, double tolerance = 1e-13)
    {
        var values = new double[n];
        Assert.True(TridiagonalEigen.TryDecompose(a, n, values, null));
        var eigen = Decompose(a, n);
        Assert.Equal(values, eigen.Eigenvalues.ToArray());
        var largest = expected.Max(Math.Abs);
        for (var i = 0; i < n; i++)
        {
            Assert.Equal(expected[i], values[i], tolerance * largest);
        }

        var vectors = eigen.GetEigenvectors().ToRowMajor();
        SpectralReferenceTests.Orthonormal(vectors, n, n);
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < n; k++)
            {
                var sum = 0.0;
                for (var j = 0; j < n; j++)
                {
                    sum += a[i * n + j] * vectors[j * n + k];
                }

                Assert.Equal(vectors[i * n + k] * values[k], sum, tolerance * largest);
            }
        }

        return vectors;
    }
}
