// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Statistics.GaussianProcesses.GaussianProcessKernel;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class LengthScaleDerivativeTests
{
    // The third derivative of each covariance in log(ℓ) is below 10, so the central difference is wrong by less than
    // 10 h² / 6, about 2e-10. Rounding adds about 2^-52 / h, about 2e-11.
    [Theory]
    [InlineData(SquaredExponential, 1)]
    [InlineData(SquaredExponential, 3)]
    [InlineData(SquaredExponential, 9)]
    [InlineData(Exponential, 1)]
    [InlineData(Exponential, 3)]
    [InlineData(Exponential, 9)]
    [InlineData(Matern32, 1)]
    [InlineData(Matern32, 3)]
    [InlineData(Matern32, 9)]
    [InlineData(Matern52, 1)]
    [InlineData(Matern52, 3)]
    [InlineData(Matern52, 9)]
    public void DerivativesInTheLogLengthScaleMatchCentralDifferences(GaussianProcessKernel family, int columns)
    {
        const int rows = 11;
        const double step = 1e-5;
        const double tolerance = 1e-9;
        var random = new Philox(1496);
        var values = Enumerable.Range(0, rows * columns).Select(_ => 2 * random.NextDouble()).ToArray();
        var features = new ReadOnlyTensorSpan<double>(values, [rows, columns]);
        var kernel = new DistanceKernel(1.7, 0.8, family);
        var actual = Enumerable.Repeat(double.NaN, rows * rows).ToArray();
        kernel.LogLengthScaleDerivatives(features, actual);

        var above = new double[rows * rows];
        var below = new double[rows * rows];
        Create(family, 1.7, 0.8 * Math.Exp(step)).Symmetric(features, above);
        Create(family, 1.7, 0.8 * Math.Exp(-step)).Symmetric(features, below);
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < rows; j++)
            {
                var k = i * rows + j;
                Assert.Equal(j < i ? (above[k] - below[k]) / (2 * step) : double.NaN, actual[k], tolerance);
            }
        }

        // The largest derivative is well above the tolerance, so a matrix of zeros would fail.
        Assert.True(actual.Where(double.IsFinite).Max() > 0.1);
    }

    private static Kernel Create(GaussianProcessKernel family, double variance, double lengthScale) => family switch
    {
        SquaredExponential => Kernels.SquaredExponential(variance, lengthScale),
        Exponential => Kernels.Exponential(variance, lengthScale),
        Matern32 => Kernels.Matern32(variance, lengthScale),
        _ => Kernels.Matern52(variance, lengthScale),
    };

    [Fact]
    public void DerivativesAreExactForRepeatedAndDistantRows()
    {
        // Rows 0 and 1 are one length scale apart. Row 2 repeats row 0. The squared distance to row 3 is infinite.
        var features = new ReadOnlyTensorSpan<double>([0, 0.5, 0, double.MaxValue], [4, 1]);
        // mpmath gave the last two values.
        foreach (var (family, expected) in new[]
        {
            (SquaredExponential, 3 * Math.Exp(-0.5)), (Exponential, 3 * Math.Exp(-1)),
            (Matern32, 3 * 0.5307636189532926), (Matern52, 3 * 0.5764403878852956),
        })
        {
            var actual = new double[16];
            new DistanceKernel(3, 0.5, family).LogLengthScaleDerivatives(features, actual);
            Assert.Equal(expected, actual[4], 1e-15);
            Assert.Equal(expected, actual[9], 1e-15);
            Assert.Equal([0, 0, 0, 0], new[] { actual[8], actual[12], actual[13], actual[14] });
        }
    }

    // The derivative has 200 bits, so rounding it gives the nearest double. mpmath 1.4 gave the values with 80 digits. The
    // rows are close together, one spacing of the doubles apart, far apart or at an ordinary distance.
    [Theory]
    [InlineData(SquaredExponential, 0, 1e-9, 2, 1.5, 3.750000000000000466643e-19)]
    [InlineData(Exponential, 0, 1e-9, 2, 1.5, 7.499999996250000468049e-10)]
    [InlineData(SquaredExponential, 1, 1.0000000000000002, 1, 1, 4.930380657631323783823e-32)]
    [InlineData(Exponential, 0, 250, 2, 1.5, 9.687038686570989337973e-53)]
    [InlineData(Exponential, -0.5, 1.25, 0.7, 3, 0.6156374896792409051862)]
    [InlineData(Matern32, 0, 1e-9, 2, 1.5, 1.124999999025721561298e-18)]
    [InlineData(Matern32, 1, 1.0000000000000002, 1, 1, 1.479114197289396566291e-31)]
    [InlineData(Matern32, 0, 125, 2, 1.5, 1.703004486166983258325e-43)]
    [InlineData(Matern32, -0.5, 1.25, 0.7, 3, 0.7405804726091137817092)]
    [InlineData(Matern52, 0, 1e-9, 2, 1.5, 6.250000000000000774614e-19)]
    [InlineData(Matern52, 1, 1.0000000000000002, 1, 1, 8.217301096052206306372e-32)]
    [InlineData(Matern52, 0, 125, 2, 1.5, 2.777554372088306563392e-55)]
    [InlineData(Matern52, -0.5, 1.25, 0.7, 3, 0.7690714266659704912808)]
    public void ExactDerivativeRoundsToTheNearestDouble(GaussianProcessKernel family, double x, double y,
        double lengthScale, double variance, double expected) =>
        Assert.Equal(expected, new DistanceKernel(variance, lengthScale, family).ExactLogLengthScaleDerivative([x], [y])
            .GetSum());

    // The derivatives here are zero, about 5e-193 and zero.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 60)]
    [InlineData(0, double.MaxValue)]
    public void ExactDerivativeIsZeroForRepeatedAndDistantRows(double x, double y) =>
        Assert.Equal(0, new DistanceKernel(1.5, 2, SquaredExponential).ExactLogLengthScaleDerivative([x], [y]).GetSum());

    // The derivative is about 2^-221 times the variance. Alone it counts as zero, and with a large weight it does not.
    [Fact]
    public void ALargeWeightKeepsTheDerivativeOfADistantPair()
    {
        // mpmath 1.4 gave the expected value.
        var kernel = new DistanceKernel(1, 1, Matern52);
        Assert.Equal(0, kernel.ExactLogLengthScaleDerivative([0], [75]).GetSum());
        Assert.Equal(2.3211365993605912039e-67, kernel.ExactLogLengthScaleDerivative([0], [75], weightPower: 220).GetSum());
    }

    [Theory]
    [InlineData(SquaredExponential)]
    [InlineData(Exponential)]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void AnotherLengthScaleKeepsTheFamilyAndVariance(GaussianProcessKernel family)
    {
        var features = new ReadOnlyTensorSpan<double>([0, 0.3, 2], [3, 1]);
        var expected = new double[9];
        var actual = new double[9];
        Create(family, 3, 1.25).Symmetric(features, expected);
        var kernel = new DistanceKernel(3, 0.5, family).WithLengthScale(1.25);
        kernel.Symmetric(features, actual);
        Assert.Equal(1.25, kernel.LengthScale);
        Assert.Equal(expected, actual);
    }
}
