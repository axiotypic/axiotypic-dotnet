// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class LengthScaleDerivativeTests
{
    // The third derivative of each covariance in log(ℓ) is below 10, so the central difference is wrong by less than
    // 10 h² / 6, about 2e-10. Rounding adds about 2^-52 / h, about 2e-11.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 3)]
    [InlineData(true, 9)]
    [InlineData(false, 1)]
    [InlineData(false, 3)]
    [InlineData(false, 9)]
    public void DerivativesInTheLogLengthScaleMatchCentralDifferences(bool squared, int columns)
    {
        const int rows = 11;
        const double step = 1e-5;
        const double tolerance = 1e-9;
        var random = new Philox(1496);
        var values = Enumerable.Range(0, rows * columns).Select(_ => 2 * random.NextDouble()).ToArray();
        var features = new ReadOnlyTensorSpan<double>(values, [rows, columns]);
        var kernel = new DistanceKernel(1.7, 0.8, squared);
        var actual = Enumerable.Repeat(double.NaN, rows * rows).ToArray();
        kernel.LogLengthScaleDerivatives(features, actual);

        var above = new double[rows * rows];
        var below = new double[rows * rows];
        Create(0.8 * Math.Exp(step)).Symmetric(features, above);
        Create(0.8 * Math.Exp(-step)).Symmetric(features, below);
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

        Kernel Create(double lengthScale) => squared
            ? Kernels.SquaredExponential(1.7, lengthScale) : Kernels.Exponential(1.7, lengthScale);
    }

    [Fact]
    public void DerivativesAreExactForRepeatedAndDistantRows()
    {
        // Rows 0 and 1 are one length scale apart. Row 2 repeats row 0. The squared distance to row 3 is infinite.
        var features = new ReadOnlyTensorSpan<double>([0, 0.5, 0, double.MaxValue], [4, 1]);
        foreach (var (squared, expected) in new[] { (true, 3 * Math.Exp(-0.5)), (false, 3 * Math.Exp(-1)) })
        {
            var actual = new double[16];
            new DistanceKernel(3, 0.5, squared).LogLengthScaleDerivatives(features, actual);
            Assert.Equal(expected, actual[4], 1e-15);
            Assert.Equal(expected, actual[9], 1e-15);
            Assert.Equal([0, 0, 0, 0], new[] { actual[8], actual[12], actual[13], actual[14] });
        }
    }

    // The derivative has 200 bits, so rounding it gives the nearest double. mpmath 1.4 gave the values with 80 digits. The
    // rows are close together, one spacing of the doubles apart, far apart or at an ordinary distance.
    [Theory]
    [InlineData(true, 0, 1e-9, 2, 1.5, 3.750000000000000466643e-19)]
    [InlineData(false, 0, 1e-9, 2, 1.5, 7.499999996250000468049e-10)]
    [InlineData(true, 1, 1.0000000000000002, 1, 1, 4.930380657631323783823e-32)]
    [InlineData(false, 0, 250, 2, 1.5, 9.687038686570989337973e-53)]
    [InlineData(false, -0.5, 1.25, 0.7, 3, 0.6156374896792409051862)]
    public void ExactDerivativeRoundsToTheNearestDouble(bool squared, double x, double y, double lengthScale,
        double variance, double expected) =>
        Assert.Equal(expected, new DistanceKernel(variance, lengthScale, squared).ExactLogLengthScaleDerivative([x], [y])
            .GetSum());

    // The derivatives here are zero, about 5e-193 and zero.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 60)]
    [InlineData(0, double.MaxValue)]
    public void ExactDerivativeIsZeroForRepeatedAndDistantRows(double x, double y) =>
        Assert.Equal(0, new DistanceKernel(1.5, 2, squared: true).ExactLogLengthScaleDerivative([x], [y]).GetSum());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherLengthScaleKeepsTheFamilyAndVariance(bool squared)
    {
        var features = new ReadOnlyTensorSpan<double>([0, 0.3, 2], [3, 1]);
        var expected = new double[9];
        var actual = new double[9];
        (squared ? Kernels.SquaredExponential(3, 1.25) : Kernels.Exponential(3, 1.25)).Symmetric(features, expected);
        var kernel = new DistanceKernel(3, 0.5, squared).WithLengthScale(1.25);
        kernel.Symmetric(features, actual);
        Assert.Equal(1.25, kernel.LengthScale);
        Assert.Equal(expected, actual);
    }
}
