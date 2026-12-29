// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>What the tests of the Cholesky factors of correlations share with the tests of their distribution.</summary>
internal static class CorrelationFactors
{
    /// <summary>
    /// Gets row and column strides for a square matrix: dense, padded, transposed, and both together.
    /// </summary>
    public static IEnumerable<(int Row, int Column)> Layouts(int order)
    {
        return [(order, 1), (order + 2, 1), (1, order), (1, order + 3), (2 * order, 2), (3, 3 * order)];
    }

    public static double[] Constrain(double[] t, int order)
    {
        var factor = new double[order * order];
        Array.Fill(factor, double.NaN);
        CorrelationCholesky.Constrain(t, new TensorSpan<double>(factor, [order, order]));
        return factor;
    }

    public static ReadOnlyTensorSpan<double> Matrix(double[] values, int order) => new(values, [order, order]);

    public static double[] Coordinates(int order)
    {
        return [.. Enumerable.Range(0, order * (order - 1) / 2).Select(k => 1.5 * Math.Sin(k + 0.4))];
    }

    public static void AssertBits(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));
    }

    public static void AssertWithin(double expected, double actual, double limit)
    {
        var error = Math.Abs(actual - expected);
        Assert.True(error <= limit, $"Expected {expected:R}, got {actual:R}. The error is {error:E2}, not {limit:E2}.");
    }

    public static double Correlation(double[] factor, int order, int i, int j)
    {
        var sum = 0.0;
        for (var k = 0; k <= j; k++)
        {
            sum += factor[(i * order) + k] * factor[(j * order) + k];
        }

        return sum;
    }
}
