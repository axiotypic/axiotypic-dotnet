// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// The covariance (1, x)ᵀ S (1, y) that uncertain intercepts and slopes add. Only the Gaussian process regressor makes it.
public sealed class TrendKernelTests
{
    private static readonly double[] s_correlated = [4, -1, 0.5, -1, 2, 0.25, 0.5, 0.25, 1];

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e150, 1e-150)]
    [InlineData(1e-150, 1e150)]
    [InlineData(1e-300, 1)]
    [InlineData(1e-160, 1e-8)]
    [InlineData(1e200, 1e50)]
    public void EachCovarianceIsTheExactValueRounded(double variance, double feature)
    {
        double[] coefficients = [.. s_correlated.Select(value => value * variance)];
        var kernel = Kernels.Trend(coefficients, 3);
        double[][] rows = [[1.1, -0.3], [-2.7, 0.9], [0, 5.3], [0, 0], [1 / 3.0, -7.1]];
        foreach (var a in rows)
        {
            foreach (var b in rows)
            {
                double[] x = [a[0] * feature, a[1] * feature];
                double[] y = [b[0] * feature, b[1] * feature];
                var exact = Exact(coefficients, x, y);
                var actual = kernel.Evaluate(x, y);
                var expected = exact.GetSum();
                Assert.InRange(actual, Math.BitDecrement(expected), Math.BitIncrement(expected));
                Assert.Equal(actual, kernel.Evaluate(y, x));
                Assert.Equal(exact.GetOddPart(), kernel.ExactCovariance(x, y).GetOddPart());
                Assert.Equal(expected == 0, kernel.IsZero(x, y));
            }
        }
    }

    [Fact]
    public void AMatrixHoldsTheBitsOfEachPair()
    {
        var kernel = Kernels.Trend(s_correlated, 3) + Kernels.Exponential(1.3, 0.7);
        double[] values = [1.1, -0.3, -2.7, 0.9, 0, 5.3, 1 / 3.0, -7.1];
        var x = Tensor.Create(values, [4, 2]);
        var matrix = new double[16];
        kernel.Symmetric(x, matrix);
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                Assert.Equal(kernel.Evaluate(values.AsSpan(2 * i, 2), values.AsSpan(2 * j, 2)), matrix[i * 4 + j]);
            }
        }
    }

    [Fact]
    public void EqualIndependentSlopesAreAConstantAndALinearKernel()
    {
        Assert.True(Kernels.Trend([3, 0, 0, 0, 2, 0, 0, 0, 2], 3).TryGetAffineParameters(out var slope, out var intercept));
        Assert.Equal((2, 3), (slope, intercept));
        foreach (var other in new double[][] { [3, 0, 0, 0, 2, 0, 0, 0, 1], [3, 0, 0, 0, 2, 1, 0, 1, 2], [3, 1, 0, 1, 2, 0, 0, 0, 2] })
        {
            var kernel = Kernels.Trend(other, 3);
            Assert.False(kernel.TryGetAffineParameters(out slope, out intercept));
            Assert.Equal((0, 0), (slope, intercept));
            Assert.False(kernel.TryGetExactAffineParameters(out _, out _));
            Assert.False(kernel.TryGetVariance(out _));
        }

        Assert.True(Kernels.Trend([3, 0, 0, 0, 0, 0, 0, 0, 0], 3).TryGetVariance(out var variance));
        Assert.Equal(3, variance.GetSum());
    }

    [Fact]
    public void ASumSeesThatATrendCanCancelTheOtherTerms()
    {
        // At these rows the trend is close to minus the exponential covariance.
        double[] x = [1, 0];
        double[] y = [-1, 1];
        var other = Kernels.Exponential(2, 1);
        var covariance = other.Evaluate(x, y);
        var trend = Kernels.Trend([0, 0, 0, 0, covariance, 0, 0, 0, 1], 3);
        var kernel = trend + other;
        Assert.Equal(-covariance, trend.Evaluate(x, y));
        Assert.Equal(2, kernel.MaximumCancelable);
        Assert.Equal(covariance, kernel.Cancelable(x, y));

        // What is left is the rounding error of the exponential covariance itself, which only exact arithmetic finds.
        var exact = other.ExactCovariance(x, y);
        exact.AddProduct(-covariance, 1);
        Assert.NotEqual(0, exact.Sign);
        Assert.Equal(exact.GetSum(), kernel.Evaluate(x, y));
        Assert.True(kernel.Cancels(x, y, Math.ScaleB(kernel.Evaluate(x, y), CompensatedSum.ScaledPower)));

        Assert.Equal(0, (Kernels.Trend([1, 0, 0, 0, 0, 0, 0, 0, 0], 3) + other).MaximumCancelable);
    }

    [Fact]
    public void TrendsAdd()
    {
        double[] x = [1.1, -0.3];
        double[] y = [-2.7, 0.9];
        var other = new double[] { 1, 0.5, 0, 0.5, 3, 0, 0, 0, 7 };
        var sum = Kernels.Trend(s_correlated, 3) + Kernels.Linear(0.1) + Kernels.Trend(other, 3) + Kernels.Constant(0.2);
        var exact = Exact(s_correlated, x, y);
        exact.Add(Exact(other, x, y));
        var dot = new ExactProductSum();
        dot.AddProduct(x[0], y[0]);
        dot.AddProduct(x[1], y[1]);
        dot.Multiply(0.1);
        exact.Add(dot);
        exact.AddProduct(0.2, 1);
        Assert.Equal(exact.GetOddPart(), sum.ExactCovariance(x, y).GetOddPart());
        Assert.Equal(exact.GetSum(), sum.Evaluate(x, y), 1e-14);
    }

    // Every entry of the matrix in turn, with nothing skipped or combined.
    private static ExactProductSum Exact(double[] coefficients, double[] x, double[] y)
    {
        double[] left = [1, .. x];
        double[] right = [1, .. y];
        var sum = new ExactProductSum();
        for (var i = 0; i < left.Length; i++)
        {
            for (var j = 0; j < right.Length; j++)
            {
                var term = new ExactProductSum();
                term.AddProduct(left[i], right[j]);
                term.Multiply(coefficients[i * left.Length + j]);
                sum.Add(term);
            }
        }

        return sum;
    }
}
