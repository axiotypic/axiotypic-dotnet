// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class LinearAlgebraReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("linear_algebra.json");

    public static TheoryData<string> Matrices => ReferenceFile.Names(s_reference.GetProperty("factorizations"));
    public static TheoryData<string> PositiveDefinite => ReferenceFile.Names(s_reference.GetProperty("cholesky"));
    public static TheoryData<string> Triangles => ReferenceFile.Names(s_reference.GetProperty("triangular"));

    [Theory]
    [MemberData(nameof(Matrices))]
    public void HouseholderQrMatchesNumPyAndPivotedSciPy(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("factorizations"), name);
        var m = test.GetProperty("m").GetInt32();
        var n = test.GetProperty("n").GetInt32();
        var k = Math.Min(m, n);
        var values = Read(test, "a");
        var matrix = new ReadOnlyTensorSpan<double>(values, [m, n]);
        var b = Read(test, "b");
        foreach (var pivot in new[] { false, true })
        {
            var qr = QrFactorization.Create(matrix, pivot);
            var q = qr.GetQ().ToRowMajor();
            var r = qr.GetR().ToRowMajor();
            Assert.Equal(m, qr.RowCount);
            Assert.Equal(n, qr.ColumnCount);
            Assert.Equal(m * k, q.Length);
            Assert.Equal(k * n, r.Length);
            var expectedQ = Read(test, pivot ? "qp" : "q");
            var expectedR = Read(test, pivot ? "rp" : "r");
            for (var j = 0; j < n; j++)
            {
                Assert.Equal(pivot ? test.GetProperty("columns")[j].GetInt32() : j, qr.ColumnPermutation[j]);
            }

            // A column of Q and the corresponding row of R can both have the opposite sign.
            for (var c = 0; c < k; c++)
            {
                var sign = Math.CopySign(1, r[c * n + c]) * Math.CopySign(1, expectedR[c * n + c]);
                for (var i = 0; i < m; i++)
                {
                    Close(expectedQ[i * k + c], sign * q[i * k + c]);
                }

                for (var j = 0; j < n; j++)
                {
                    Close(expectedR[c * n + j], sign * r[c * n + j]);
                }
            }

            VerifyQr(qr, values);
            var output = new double[m];
            qr.ApplyQ(b, output, transpose: true);
            for (var j = 0; j < k; j++)
            {
                double dot = 0;
                for (var i = 0; i < m; i++)
                {
                    dot += q[i * k + j] * b[i];
                }

                Close(dot, output[j]);
            }

            qr.ApplyQ(output, output);
            Close(b, output);
            if (m >= n)
            {
                var expected = Read(test, "solution");
                Close(expected, qr.Solve(b));
                var inPlace = b.ToArray();
                qr.Solve(inPlace, inPlace);
                Close(expected, inPlace.AsSpan(0, n));
                Assert.True(b.AsSpan(n).SequenceEqual(inPlace.AsSpan(n)));
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => qr.Solve(b));
            }
        }

        Assert.Equal(Read(test, "a"), values);
    }

    internal static void VerifyQr(QrFactorization qr, ReadOnlySpan<double> original)
    {
        var m = qr.RowCount;
        var n = qr.ColumnCount;
        var q = qr.GetQ(full: true).ToRowMajor();
        var r = qr.GetR(full: true).ToRowMajor();
        Assert.Equal(m * m, q.Length);
        Assert.Equal(m * n, r.Length);
        for (var i = 0; i < m; i++)
        {
            for (var j = 0; j < m; j++)
            {
                double dot = 0;
                for (var k = 0; k < m; k++)
                {
                    dot += q[k * m + i] * q[k * m + j];
                }

                Close(i == j ? 1 : 0, dot);
            }

            for (var j = 0; j < n; j++)
            {
                if (i > j)
                {
                    Assert.Equal(0, r[i * n + j]);
                }

                double entry = 0;
                for (var k = 0; k < m; k++)
                {
                    entry += q[i * m + k] * r[k * n + j];
                }

                Close(original[i * n + qr.ColumnPermutation[j]], entry);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Matrices))]
    public void LuMatchesSciPyAndSolvesMatchNumPy(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("factorizations"), name);
        var m = test.GetProperty("m").GetInt32();
        var n = test.GetProperty("n").GetInt32();
        var k = Math.Min(m, n);
        var values = Read(test, "a");
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>(values, [m, n]));
        var lower = lu.GetL().ToRowMajor();
        var upper = lu.GetU().ToRowMajor();
        Close(Read(test, "lower"), lower);
        Close(Read(test, "upper"), upper);
        for (var i = 0; i < m; i++)
        {
            Assert.Equal(test.GetProperty("rows")[i].GetInt32(), lu.RowPermutation[i]);
            for (var j = 0; j < n; j++)
            {
                double sum = 0;
                for (var p = 0; p < k; p++)
                {
                    sum += lower[i * k + p] * upper[p * n + j];
                }

                Close(values[lu.RowPermutation[i] * n + j], sum);
            }
        }

        var b = Read(test, "b");
        if (m == n)
        {
            var expected = Read(test, "solution");
            Close(expected, lu.Solve(b));
            lu.Solve(b, b);
            Close(expected, b);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => lu.Solve(b));
        }
    }

    [Theory]
    [MemberData(nameof(PositiveDefinite))]
    public void CholeskyMatchesNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("cholesky"), name);
        var n = test.GetProperty("n").GetInt32();
        var a = Read(test, "a");
        var b = Read(test, "b");
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(a, [n, n]));
        Assert.Equal(n, factor.Order);
        Close(Read(test, "lower"), factor.GetL().ToRowMajor());
        Close(Read(test, "solution"), factor.Solve(b));
        factor.Solve(b, b);
        Close(Read(test, "solution"), b);
        Assert.Equal(Read(test, "a"), a);
    }

    [Theory]
    [MemberData(nameof(PositiveDefinite))]
    public void PivotedCholeskyRestoresTheReferenceSolutionInOriginalOrder(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("cholesky"), name);
        var n = test.GetProperty("n").GetInt32();
        var matrix = new ReadOnlyTensorSpan<double>(Read(test, "a"), [n, n]);
        var (factor, permutation) = CholeskyFactorization.CreatePivoted(matrix, Math.ScaleB(n, -52));
        var b = Read(test, "b");
        var permuted = factor.Solve(Array.ConvertAll(permutation, i => b[i]));
        var solution = new double[n];
        for (var i = 0; i < n; i++)
        {
            solution[permutation[i]] = permuted[i];
        }

        Close(Read(test, "solution"), solution);
    }

    [Theory]
    [MemberData(nameof(Triangles))]
    public void TriangularSolvesMatchSciPyAndNumPy(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("triangular"), name);
        var n = test.GetProperty("n").GetInt32();
        var matrix = new ReadOnlyTensorSpan<double>(Read(test, "a"), [n, n]);
        foreach (var variant in test.GetProperty("cases").EnumerateArray())
        {
            var b = Read(test, "b");
            var triangle = variant.GetProperty("lower").GetBoolean() ? Triangle.Lower : Triangle.Upper;
            Triangular.Solve(matrix, b, b, triangle,
                variant.GetProperty("transpose").GetBoolean(), variant.GetProperty("unit").GetBoolean());
            Close(Read(variant, "solution"), b);
        }
    }

    private static double[] Read(JsonElement test, string key) => ReferenceFile.Doubles(test.GetProperty(key));

    private static void Close(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Close(expected[i], actual[i]);
        }
    }

    private static void Close(double expected, double actual) =>
        Assert.Equal(expected, actual, 2e-12 * Math.Max(1, Math.Abs(expected)));
}
