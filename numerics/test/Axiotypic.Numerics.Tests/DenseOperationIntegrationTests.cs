// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class DenseOperationIntegrationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(33)]
    [InlineData(65)]
    public void IllConditionedSystemsRetainSmallResidualsAcrossPanels(int count)
    {
        // The smaller eigenvalue is approximately 2^-31. Expect a loss of
        // significant digits in X while A X should still agree closely with B.
        var gap = Math.ScaleB(1, -30);
        var a = new ReadOnlyTensorSpan<double>(new double[] { 1, 1, 1, 1 + gap }, [2, 2]);
        var expected = new double[2 * count];
        var right = new double[expected.Length];
        for (var j = 0; j < count; j++)
        {
            expected[j] = 1 + j % 3;
            expected[j + count] = j % 2 == 0 ? -1 : 2;
            right[j] = expected[j] + expected[j + count];
            right[j + count] = right[j] + gap * expected[j + count];
        }

        var b = new ReadOnlyTensorSpan<double>(right, [2, count]);
        var actual = new double[right.Length];
        var result = new TensorSpan<double>(actual, [2, count]);
        var product = new double[right.Length];
        var ax = new TensorSpan<double>(product, [2, count]);
        for (var method = 0; method < 3; method++)
        {
            Array.Fill(actual, double.NaN);
            switch (method)
            {
                case 0: LuFactorization.Create(a).SolveMany(b, result); break;
                case 1: CholeskyFactorization.Create(a).SolveMany(b, result); break;
                default: QrFactorization.Create(a, pivotColumns: true).SolveMany(b, result); break;
            }

            Matrix.Multiply(a, result, ax);
            for (var i = 0; i < right.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], 6e-6);
                Assert.Equal(right[i], product[i], 1e-14);
            }
        }
    }

    [Fact]
    public void TriangularSolveRejectsPartialByteOverlapBetweenTypes()
    {
        var storage = new double[6];
        Assert.Throws<NumericsArgumentException>("destination", () =>
        {
            // The first float lies in the second half of the first output double.
            Span<float> values;
            // Both types are unmanaged. The overlapping storage is never written.
            unsafe
            {
                values = MemoryMarshal.Cast<double, float>(storage)[1..];
            }
            var a = new ReadOnlyTensorSpan<float>(values, [2, 2]);
            var b = new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2]);
            Triangular.SolveMany(a, b, new TensorSpan<double>(storage, [2, 2]), Triangle.Lower);
        });
        Assert.Equal(new double[6], storage);
    }
}
