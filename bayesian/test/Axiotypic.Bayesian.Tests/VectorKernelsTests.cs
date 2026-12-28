// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

public sealed class VectorKernelsTests
{
    [Fact]
    public void AllFinite_AcceptsAnEmptySpan()
    {
        Assert.True(VectorKernels.AllFinite([]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AllFinite_FindsANonFiniteValueAtEveryPositionOnBothPaths(double value)
    {
        for (var length = 1; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            var values = new double[length];
            Array.Fill(values, double.MaxValue);
            Assert.True(VectorKernels.AllFinite(values), $"Length {length}.");
            for (var position = 0; position < length; position++)
            {
                Array.Fill(values, -0.5);
                values[position] = value;
                Assert.False(VectorKernels.AllFinite(values), $"Length {length}, position {position}.");
            }
        }
    }

    [Fact]
    public void ArithmeticMatchesTheScalarOperatorsWithEitherOperandBroadcastOnBothPaths()
    {
        var random = new Philox(3);
        for (var length = 1; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            foreach (var (xLength, yLength) in new[] { (length, length), (1, length), (length, 1) })
            {
                var x = Values(random, xLength);
                var y = Values(random, yLength);
                var actual = new double[length];
                double At(double[] values, int i) => values[values.Length == 1 ? 0 : i];
                void Check(Func<double, double, double> expected)
                {
                    for (var i = 0; i < length; i++)
                    {
                        Assert.Equal(expected(At(x, i), At(y, i)), actual[i]);
                    }
                }

                VectorKernels.Add(x, y, actual);
                Check((a, b) => a + b);
                VectorKernels.Subtract(x, y, actual);
                Check((a, b) => a - b);
                VectorKernels.Multiply(x, y, actual);
                Check((a, b) => a * b);
                VectorKernels.Divide(x, y, actual);
                Check((a, b) => a / b);
                if (xLength == length)
                {
                    VectorKernels.Negate(x, actual);
                    Check((a, _) => -a);
                }
            }
        }
    }

    [Fact]
    public void AccumulationMatchesScalarUpdatesInElementOrderOnBothPaths()
    {
        var random = new Philox(4);
        for (var length = 1; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            var upstream = Values(random, length);
            foreach (var (targetLength, factorLength) in new[] { (length, length), (length, 1), (1, length) })
            {
                var start = Values(random, targetLength);
                var factor = Values(random, factorLength);
                var (sum, difference, product) = (start.ToArray(), start.ToArray(), start.ToArray());
                for (var i = 0; i < length; i++)
                {
                    var t = targetLength == 1 ? 0 : i;
                    sum[t] += upstream[i];
                    difference[t] -= upstream[i];
                    product[t] += upstream[i] * factor[factorLength == 1 ? 0 : i];
                }

                var actual = start.ToArray();
                VectorKernels.Accumulate(actual, upstream);
                Assert.Equal(sum, actual);
                actual = start.ToArray();
                VectorKernels.AccumulateNegated(actual, upstream);
                Assert.Equal(difference, actual);
                actual = start.ToArray();
                VectorKernels.AccumulateProduct(actual, upstream, factor);
                Assert.Equal(product, actual);
            }
        }
    }

    [Fact]
    public void MultiplyByColumnsFusesEachTermInColumnOrderOnBothPaths()
    {
        var random = new Philox(5);
        foreach (var columns in new[] { 1, 2, 5 })
        {
            for (var rows = 1; rows <= (2 * VectorKernels.MinimumLength) + 7; rows++)
            {
                var matrix = Values(random, rows * columns);
                var vector = Values(random, columns);
                var actual = new double[rows];
                VectorKernels.MultiplyByColumns(matrix, rows, vector, actual);
                for (var i = 0; i < rows; i++)
                {
                    var expected = matrix[i] * vector[0];
                    for (var j = 1; j < columns; j++)
                    {
                        expected = Math.FusedMultiplyAdd(matrix[(j * rows) + i], vector[j], expected);
                    }

                    Assert.Equal(expected, actual[i]);
                }
            }
        }
    }

    // Spread exponents so that rounding, and a fused product, would be visible.
    private static double[] Values(Philox random, int length)
        => [.. Enumerable.Range(0, length).Select(_ => (random.NextDouble() - 0.3) * Math.Pow(2, random.NextInt32(-8, 9)))];
}
