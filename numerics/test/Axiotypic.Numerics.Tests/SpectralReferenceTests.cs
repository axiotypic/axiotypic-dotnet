// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class SpectralReferenceTests
{
    private static readonly JsonElement s_svd = ReferenceFile.Load("svd.json").GetProperty("cases");
    private static readonly JsonElement s_tall = ReferenceFile.Load("tall_svd.json").GetProperty("cases");
    private static readonly JsonElement s_eigen = ReferenceFile.Load("symmetric_eigen.json").GetProperty("cases");
    private static readonly JsonElement s_scaled = ReferenceFile.Load("scaled_eigen.json").GetProperty("cases");

    public static TheoryData<string> Rectangular => ReferenceFile.Names(s_svd);
    public static TheoryData<string> Tall => ReferenceFile.Names(s_tall);
    public static TheoryData<string> Symmetric => ReferenceFile.Names(s_eigen);
    public static TheoryData<string> Scaled => ReferenceFile.Names(s_scaled);

    [Theory]
    [MemberData(nameof(Rectangular))]
    public void SingularValuesAndSubspacesMatchNumPy(string name)
    {
        var test = ReferenceFile.Find(s_svd, name);
        var m = test.GetProperty("rows").GetInt32();
        var n = test.GetProperty("columns").GetInt32();
        var k = Math.Min(m, n);
        var a = Read(test, "matrix");
        var matrix = new ReadOnlyTensorSpan<double>(a, [m, n]);
        var svd = SvdFactorization.Create(matrix);
        Assert.Equal(m, svd.RowCount);
        Assert.Equal(n, svd.ColumnCount);
        var s = Read(test, "s");
        Close(s, svd.SingularValues);
        Assert.Equal(svd.SingularValues.ToArray(), SvdFactorization.ComputeSingularValues(matrix));
        var u = svd.GetU().ToRowMajor();
        var vt = svd.GetVT().ToRowMajor();
        var v = Transpose(vt, k, n);
        Orthonormal(u, m, k);
        Orthonormal(v, n, k);
        Orthonormal(svd.GetU(full: true).ToRowMajor(), m, m);
        Orthonormal(svd.GetVT(full: true).ToRowMajor(), n, n);
        var tolerance = name is "ill-conditioned" or "truncated" or "truncated-wide" ? 2e-8 : 2e-12;
        Subspaces(s, Read(test, "u"), u, m, tolerance, skipNull: true);
        Subspaces(s, Transpose(Read(test, "vt"), k, n), v, n, tolerance, skipNull: true);
        Close(a, Reconstruct(u, svd.SingularValues, v, m, n));
    }

    [Theory]
    [MemberData(nameof(Symmetric))]
    public void EigenvaluesAndInvariantSubspacesMatchNumPy(string name)
    {
        var test = ReferenceFile.Find(s_eigen, name);
        var n = test.GetProperty("order").GetInt32();
        var a = Read(test, "matrix");
        var matrix = new ReadOnlyTensorSpan<double>(a, [n, n]);
        var eigen = SymmetricEigenDecomposition.Create(matrix);
        Assert.Equal(n, eigen.Order);
        var values = Read(test, "values");
        Close(values, eigen.Eigenvalues);
        Assert.Equal(eigen.Eigenvalues.ToArray(), SymmetricEigenDecomposition.ComputeEigenvalues(matrix));
        var vectors = eigen.GetEigenvectors().ToRowMajor();
        Orthonormal(vectors, n, n);
        Subspaces(values, Read(test, "vectors"), vectors, n, name == "clustered" ? 1e-9 : 2e-12);
        Close(a, Reconstruct(vectors, eigen.Eigenvalues, vectors, n, n));
    }

    [Theory]
    [MemberData(nameof(Rectangular))]
    public void MinimumNormAndPseudoInverseMatchSciPy(string name)
    {
        var test = ReferenceFile.Find(s_svd, name);
        var m = test.GetProperty("rows").GetInt32();
        var n = test.GetProperty("columns").GetInt32();
        var a = Read(test, "matrix");
        var matrix = new ReadOnlyTensorSpan<double>(a, [m, n]);
        var svd = SvdFactorization.Create(matrix);
        var b = Read(test, "response");
        var cutoff = test.GetProperty("tolerance").Deserialize<double?>();
        var rank = test.GetProperty("rank").GetInt32();
        var fit = LeastSquares.SolveMinimumNorm(matrix, b, cutoff);
        Assert.Equal(rank, svd.GetRank(cutoff));
        Assert.Equal(rank, fit.Rank);
        Assert.Equal(m, fit.ObservationCount);
        Assert.Equal(m - rank, fit.DegreesOfFreedom);
        var tolerance = name == "ill-conditioned" ? 2e-8 : 2e-12;
        var x = Read(test, "solution");
        Close(x, svd.Solve(b, cutoff), tolerance);
        Close(x, fit.Coefficients, tolerance);
        var inverse = svd.GetPseudoInverse(cutoff).ToRowMajor();
        Close(Read(test, "inverse"), inverse, tolerance);
        Close(x, Multiply(inverse, b, n, m, 1), tolerance);
        var residual = Read(test, "residual");
        var scale = b.Max(Math.Abs);
        Close(Read(test, "fitted"), fit.FittedValues, tolerance, scale);
        Close(residual, fit.Residuals, tolerance, scale);
        var ss = residual.Sum(r => r * r);
        Assert.Equal(Math.Sqrt(ss), fit.ResidualNorm, tolerance * scale);
        Assert.Equal(ss, fit.ResidualSumOfSquares, tolerance * Math.Max(ss, 1));

        // Both projectors must be symmetric. A⁺A fixes the minimum-norm
        // solution, even if A has more columns than rows.
        var columnSpace = Multiply(a, inverse, m, n, m);
        var rowSpace = Multiply(inverse, a, n, m, n);
        Close(columnSpace, Transpose(columnSpace, m, m), tolerance);
        Close(rowSpace, Transpose(rowSpace, n, n), tolerance);
        Close(x, Multiply(rowSpace, fit.Coefficients.ToArray(), n, n, 1), tolerance);
        Close(inverse, Multiply(rowSpace, inverse, n, n, m), tolerance);
        if (cutoff is null)
        {
            Close(a, Multiply(columnSpace, a, m, m, n), tolerance);
        }
    }

    // Each of these is large enough to rotate in blocks. Every singular value must be accurate relative to itself, and
    // every coefficient relative to the length of its column. The errors can grow with the condition number of the
    // columns once they have the same length, but not with their units.
    [Theory]
    [MemberData(nameof(Tall))]
    public void TallMatricesMatchMpmath(string name)
    {
        var test = ReferenceFile.Find(s_tall, name);
        var m = test.GetProperty("rows").GetInt32();
        var n = test.GetProperty("columns").GetInt32();
        Assert.True(JacobiSvd.IsFasterInBlocks(m, n));
        var a = Read(test, "matrix");
        var b = Read(test, "response");
        var columns = Read(test, "columnExponents");
        var rows = Read(test, "rowExponents");
        var lengths = new double[n];
        for (var i = 0; i < m; i++)
        {
            b[i] = Math.ScaleB(b[i], (int)rows[i]);
            for (var j = 0; j < n; j++)
            {
                ref var entry = ref a[i * n + j];
                entry = Math.ScaleB(entry, (int)rows[i]);
                lengths[j] += entry * entry;
                entry = Math.ScaleB(entry, (int)columns[j]);
            }
        }

        var rank = test.GetProperty("rank").GetInt32();
        var condition = test.GetProperty("condition").GetDouble();
        var tolerance = 1e-14 * condition;
        var matrix = new ReadOnlyTensorSpan<double>(a, [m, n]);
        var svd = SvdFactorization.Create(matrix);
        var s = Read(test, "s");
        for (var k = 0; k < n; k++)
        {
            if (k < rank)
            {
                Assert.Equal(1, svd.SingularValues[k] / s[k], tolerance);
            }
            else
            {
                Assert.InRange(svd.SingularValues[k], 0, tolerance * s[0]);
            }
        }

        Assert.Equal(svd.SingularValues, SvdFactorization.ComputeSingularValues(matrix));
        Assert.Equal(svd.SingularValues,
            SvdFactorization.ComputeSingularValues(new ReadOnlyTensorSpan<double>(Transpose(a, m, n), [n, m])));
        Orthonormal(svd.GetU().ToRowMajor(), m, n);
        Orthonormal(svd.GetVT().ToRowMajor(), n, n);

        // The default cutoff would drop columns in small units.
        var fit = LeastSquares.SolveMinimumNorm(matrix, b, rank == n ? 0 : null);
        Assert.Equal(rank, fit.Rank);
        var residual = test.GetProperty("residualNorm").GetDouble();
        var length = Math.Sqrt(TensorPrimitives.Dot<double>(b, b));
        Assert.Equal(residual, fit.ResidualNorm, tolerance * length);
        var solution = Read(test, "solution");
        for (var j = 0; j < n; j++)
        {
            Assert.Equal(Math.ScaleB(solution[j], (int)columns[j]), Math.ScaleB(fit.Coefficients[j], (int)columns[j]),
                tolerance * (length + condition * residual) / Math.Sqrt(lengths[j]));
        }
    }

    // Every eigenvalue must be accurate relative to itself, whatever the units of the variables. The reduction can lose
    // up to five more digits than the Jacobi method. If it could lose more, it must leave the matrix to that method.
    [Theory]
    [MemberData(nameof(Scaled))]
    public void EigenvaluesOfScaledVariablesMatchMpmath(string name)
    {
        var test = ReferenceFile.Find(s_scaled, name);
        var n = test.GetProperty("order").GetInt32();
        var exponents = Read(test, "exponents");
        var a = Read(test, "matrix");
        for (var i = 0; i < a.Length; i++)
        {
            a[i] = Math.ScaleB(a[i], (int)(exponents[i / n] + exponents[i % n]));
        }

        var copy = (double[])a.Clone();
        var reduces = TridiagonalEigen.TryDecompose(a, n, new double[n], null);
        Assert.Equal(name is not ("two-units" or "one-small-variable" or "units-far-apart"
            or "independent-blocks-far-apart"), reduces);
        Assert.Equal(copy, a);
        var matrix = new ReadOnlyTensorSpan<double>(a, [n, n]);
        var eigen = SymmetricEigenDecomposition.Create(matrix);
        var tolerance = (reduces ? 2e-11 : 1e-14) * test.GetProperty("condition").GetDouble();
        var values = Read(test, "values");
        for (var k = 0; k < n; k++)
        {
            Assert.Equal(values[k], eigen.Eigenvalues[k], tolerance * Math.Abs(values[k]));
        }

        Assert.Equal(eigen.Eigenvalues.ToArray(), SymmetricEigenDecomposition.ComputeEigenvalues(matrix));
        var vectors = eigen.GetEigenvectors().ToRowMajor();
        Orthonormal(vectors, n, n);
        Close(a, Reconstruct(vectors, eigen.Eigenvalues, vectors, n, n));
    }

    // Compare projectors, since signs and bases in repeated spaces are arbitrary.
    // A thin rectangular SVD need not return the whole null space.
    private static void Subspaces(double[] values, double[] reference, double[] actual,
        int rows, double tolerance, bool skipNull = false)
    {
        var width = values.Length;
        var gap = 1e-13 * values.Max(Math.Abs);
        for (var first = 0; first < width;)
        {
            if (skipNull && values[first] <= gap)
            {
                break;
            }

            var end = first + 1;
            while (end < width && Math.Abs(values[end] - values[first]) <= gap)
            {
                end++;
            }

            for (var i = 0; i < rows; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    var expected = 0.0;
                    var computed = 0.0;
                    for (var k = first; k < end; k++)
                    {
                        expected += reference[i * width + k] * reference[j * width + k];
                        computed += actual[i * width + k] * actual[j * width + k];
                    }

                    Assert.Equal(expected, computed, tolerance);
                }
            }

            first = end;
        }
    }

    private static double[] Reconstruct(double[] left, ReadOnlySpan<double> values, double[] right, int m, int n)
    {
        var width = values.Length;
        var scaled = new double[left.Length];
        for (var i = 0; i < left.Length; i++)
        {
            scaled[i] = left[i] * values[i % width];
        }

        return Multiply(scaled, Transpose(right, n, width), m, width, n);
    }

    internal static void Orthonormal(double[] columns, int rows, int count)
    {
        Assert.Equal(rows * count, columns.Length);
        var gram = Multiply(Transpose(columns, rows, count), columns, count, rows, count);
        for (var i = 0; i < gram.Length; i++)
        {
            Assert.Equal(i % (count + 1) == 0 ? 1.0 : 0.0, gram[i], 2e-13);
        }
    }

    private static double[] Transpose(double[] a, int m, int n)
    {
        var result = new double[m * n];
        for (var i = 0; i < result.Length; i++)
        {
            result[i % n * m + i / n] = a[i];
        }

        return result;
    }

    private static double[] Multiply(double[] a, double[] b, int m, int inner, int n)
    {
        var result = new double[m * n];
        for (var i = 0; i < m; i++)
        {
            for (var j = 0; j < n; j++)
            {
                for (var k = 0; k < inner; k++)
                {
                    result[i * n + j] += a[i * inner + k] * b[k * n + j];
                }
            }
        }

        return result;
    }

    private static double[] Read(JsonElement test, string key) => ReferenceFile.Doubles(test.GetProperty(key));

    private static void Close(double[] expected, ReadOnlySpan<double> actual,
        double tolerance = 2e-13, double? scale = null)
    {
        Assert.Equal(expected.Length, actual.Length);
        var bound = tolerance * (scale ?? expected.Max(Math.Abs));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], bound);
        }
    }
}
