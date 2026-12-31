// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class StationaryCovarianceTests
{
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ANonfiniteInputIsNamedInTheError(double value)
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        var first = Assert.Throws<ArgumentOutOfRangeException>("x", () => kernel.Evaluate(value, 0));
        var second = Assert.Throws<ArgumentOutOfRangeException>("y", () => kernel.Evaluate(0, value));
        Assert.All([first, second], error =>
        {
            Assert.StartsWith("The input must be finite.", error.Message, StringComparison.Ordinal);
            Assert.Equal(value, error.ActualValue);
        });
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ANonfiniteInputIsRejectedBeforeWriting(double value)
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] finite = [0, 1, 2];
        double[] inputs = [0, 1, value];
        var destination = new double[9];
        Array.Fill(destination, 7);

        AssertRejects("inputs", () => kernel.Fill(inputs, Matrix()));
        AssertRejects("first", () => kernel.Cross(inputs, finite, Matrix()));
        AssertRejects("second", () => kernel.Cross(finite, inputs, Matrix()));
        AssertRejects("inputs", () => kernel.Diagonal(inputs, destination));
        _ = Assert.Throws<NumericsArgumentException>("destination", () => kernel.Fill([0, 1], Matrix()));
        Assert.All(destination, entry => Assert.Equal(7, entry));

        TensorSpan<double> Matrix() => new(destination, [3, 3]);

        static void AssertRejects(string parameter, Action action) =>
            Assert.Throws<ArgumentOutOfRangeException>(parameter, action);
    }

    // The expected values come from the formulas, worked out to 60 digits outside .NET.
    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential, 1e300, 40, 3.66787458417768740604e-48)]
    [InlineData(GaussianProcessKernel.SquaredExponential, 1e308, 37.5, 4.33203953851440114805e+2)]
    [InlineData(GaussianProcessKernel.SquaredExponential, double.MaxValue, 45, 3.40057715469895941175e-132)]
    [InlineData(GaussianProcessKernel.Matern32, 1e308, 500, 6.72942211176095424961e-66)]
    [InlineData(GaussianProcessKernel.Matern32, double.MaxValue, 810, 1.26993966443618662597e-298)]
    [InlineData(GaussianProcessKernel.Matern52, 1e300, 320, 3.00700019657146370813e-6)]
    [InlineData(GaussianProcessKernel.Matern52, 1e308, 334, 8.31155804978083941431e-12)]
    [InlineData(GaussianProcessKernel.Exponential, 1e308, 1000, 5.07595889754945682102e-127)]
    [InlineData(GaussianProcessKernel.Exponential, double.MaxValue, 1400, 1.74759540993909856307e-300)]
    // Here the exponential alone is not zero, but has lost many of its digits.
    [InlineData(GaussianProcessKernel.SquaredExponential, 1e308, 38.58, 6.22996135712132595323e-16)]
    [InlineData(GaussianProcessKernel.Matern32, 1e308, 429.5, 6.21685543255780550176e-13)]
    [InlineData(GaussianProcessKernel.Matern52, 1e308, 332.5, 2.35748339901387032197e-10)]
    [InlineData(GaussianProcessKernel.Exponential, 1e308, 744.25, 5.9749165432958853421e-16)]
    public void ALargeVarianceKeepsTheCovarianceOfDistantInputs(GaussianProcessKernel family, double variance,
        double scaledDistance, double expected)
    {
        // Rounding an exponent of up to about 1,400 can change its exponential by a few parts in 10^13.
        const double Tolerance = 1e-12;
        // Multiplying by a power of two is exact, so the scaled distance is exactly the one given.
        const double LengthScale = 0.25;
        var distance = scaledDistance * LengthScale;
        var kernel = new StationaryCovariance(LengthScale, variance, family);
        double[] inputs = [0, distance];
        var filled = new double[4];
        var cross = new double[4];
        kernel.Fill(inputs, new TensorSpan<double>(filled, [2, 2]));
        kernel.Cross(inputs, inputs, new TensorSpan<double>(cross, [2, 2]));
        double[] actual = [kernel.Evaluate(0, distance), kernel.Evaluate(distance, 0), filled[1], filled[2], cross[1], cross[2]];
        Assert.All(actual, value => Assert.InRange(value / expected, 1 - Tolerance, 1 + Tolerance));
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void AnUnlimitedScaledDistanceHasNoCovariance(GaussianProcessKernel family) =>
        Assert.Equal(0, new StationaryCovariance(lengthScale: 1e-300, variance: double.MaxValue, family).Evaluate(0, 1e10));

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential, 40)]
    [InlineData(GaussianProcessKernel.Matern32, 500)]
    [InlineData(GaussianProcessKernel.Matern52, 380)]
    [InlineData(GaussianProcessKernel.Exponential, 900)]
    public void TrainingAndPredictionKeepTheSameDistantCovariance(GaussianProcessKernel family, double distance)
    {
        // For two observations L[1,0] = k(0, d) / sqrt(variance). Compute exp(−t) in log units with the scale.
        const double Variance = 1e300;
        var t = family switch
        {
            GaussianProcessKernel.SquaredExponential => distance * distance / 2,
            GaussianProcessKernel.Matern32 => Math.Sqrt(3) * distance,
            GaussianProcessKernel.Matern52 => Math.Sqrt(5) * distance,
            _ => distance,
        };
        var polynomial = family switch
        {
            GaussianProcessKernel.Matern32 => 1 + t,
            GaussianProcessKernel.Matern52 => 1 + t + t * t / 3,
            _ => 1,
        };
        var expected = polynomial * Math.Exp(Math.Log(Variance) / 2 - t);
        var factor = new double[4];
        Assert.True(GaussianProcessFactor.TryFactor([0, distance], family, 1, Variance, 0, factor));
        Assert.Equal(1, factor[2] / expected, 1e-12);
        Assert.Equal(new StationaryCovariance(1, Variance, family).Evaluate(0, distance) / factor[0], factor[2]);
    }

    [Theory]
    [InlineData(GaussianProcessKernel.Exponential, 746, 0, 157)]
    [InlineData(GaussianProcessKernel.Matern32, 746, 157, 116952)]
    [InlineData(GaussianProcessKernel.Matern52, 746, 39141, 29121172)]
    [InlineData(GaussianProcessKernel.SquaredExponential, 746, 0, 314)]
    public void APolynomialCanRescueAnUnderflowedExponential(GaussianProcessKernel family, double t,
        int units, int slopeUnits)
    {
        // In units of 2^-1074, multiply exp(1074 ln(2) − 746) by each polynomial before rounding.
        var distance = family switch
        {
            GaussianProcessKernel.Matern32 => t / Math.Sqrt(3),
            GaussianProcessKernel.Matern52 => t / Math.Sqrt(5),
            GaussianProcessKernel.SquaredExponential => Math.Sqrt(2 * t),
            _ => t,
        };
        var cached = double.NaN;
        for (var i = 0; i < 2; i++)
        {
            var value = StationaryCovariance.Correlation(family, 0, distance, 1, ref cached, out var derivative);
            Assert.Equal(units * double.Epsilon, value);
            Assert.Equal(slopeUnits * double.Epsilon, derivative);
        }
    }

    [Fact]
    public void TheSquaredExponentialSlopeUsesTheFullSquaredDistance()
    {
        // r² = 2^-1074, but the exponent r²/2 rounds to zero.
        var value = StationaryCovariance.Correlation(GaussianProcessKernel.SquaredExponential,
            0, Math.ScaleB(1, -537), 1, out var derivative);
        Assert.Equal(1, value);
        Assert.Equal(double.Epsilon, derivative);
    }

    [Fact]
    public void TheLogLikelihoodCanFitWhenTheSquaredLengthOverflows()
    {
        // For an identity factor the only term of this size is −sum(z²)/2.
        Assert.Equal(-1.125e308, GaussianProcessFactor.LogLikelihood([1], [1.5e154]), 3e292);
        Assert.Equal(-1e308, GaussianProcessFactor.LogLikelihood([1, 0, 0, 1], [1e154, -1e154]), 3e292);
        Assert.Equal(double.NegativeInfinity, GaussianProcessFactor.LogLikelihood([1], [double.MaxValue]));
        Assert.Equal(double.NegativeInfinity, GaussianProcessFactor.LogLikelihood([1], [double.PositiveInfinity]));
    }

    [Fact]
    public void AnOutputThatOverlapsAnInputIsRejectedBeforeWriting()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] storage = [0, 1, 7, 7, 7, 7];
        AssertRejects(() => kernel.Fill(storage.AsSpan(0, 2), new TensorSpan<double>(storage.AsSpan(1), [2, 2])));
        AssertRejects(() => kernel.Cross(storage.AsSpan(0, 2), [3], new TensorSpan<double>(storage, [2, 1])));
        AssertRejects(() => kernel.Diagonal(storage.AsSpan(0, 2), storage));
        AssertRejects(() => kernel.Diagonal(storage.AsSpan(0, 2), storage.AsSpan(1)));
        AssertRejects(() => kernel.Cross([3], storage.AsSpan(0, 2), new TensorSpan<double>(storage, [1, 2])));
        Assert.Equal<double[]>([0, 1, 7, 7, 7, 7], storage);

        kernel.Fill(storage.AsSpan(0, 2), new TensorSpan<double>(storage.AsSpan(2), [2, 2]));
        Assert.Equal<double[]>([0, 1, 1, Math.Exp(-0.5), Math.Exp(-0.5), 1], storage);

        static void AssertRejects(Action action) =>
            Assert.Throws<NumericsArgumentException>("destination", action);
    }

    [Fact]
    public void ADiagonalDestinationThatIsTooShortIsRejectedBeforeWriting()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] destination = [7, 7];
        _ = Assert.Throws<NumericsArgumentException>("destination", () => kernel.Diagonal([0, 1, 2], destination));
        Assert.Equal<double[]>([7, 7], destination);
    }

    [Fact]
    public void ADiagonalLeavesTheRestOfALongerDestinationUnchanged()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 2);
        double[] destination = [7, 7, 7, 7];
        kernel.Diagonal([0, 1], destination);
        Assert.Equal<double[]>([2, 2, 7, 7], destination);
    }

    [Fact]
    public void EmptyInputsWriteNothing()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] output = [7];
        kernel.Fill([], new TensorSpan<double>(output, [0, 0]));
        kernel.Cross([], [1], new TensorSpan<double>(output, [0, 1]));
        kernel.Cross([1], [], new TensorSpan<double>(output, [1, 0]));
        kernel.Diagonal([], output);
        Assert.Equal([7.0], output);
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void ACovarianceNeverExceedsTheVariance(GaussianProcessKernel family)
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: double.MaxValue, family);
        for (var i = 0; i < 100_000; i++)
        {
            // Rounding matters only at distances this small.
            Assert.InRange(kernel.Evaluate(0, 1e-13 * i), 0, double.MaxValue);
        }
    }

    [Theory]
    [InlineData(0, 1, GaussianProcessKernel.Matern32, "lengthScale", 0.0)]
    [InlineData(double.PositiveInfinity, 1, GaussianProcessKernel.Matern32, "lengthScale", double.PositiveInfinity)]
    [InlineData(1, -1, GaussianProcessKernel.Matern32, "variance", -1.0)]
    [InlineData(1, double.NaN, GaussianProcessKernel.Matern32, "variance", double.NaN)]
    [InlineData(1, 1, (GaussianProcessKernel)4, "kernel", (GaussianProcessKernel)4)]
    public void AnInvalidParameterIsNamedInTheError(double lengthScale, double variance,
        GaussianProcessKernel family, string parameter, object actual)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(parameter,
            () => new StationaryCovariance(lengthScale, variance, family));
        Assert.Equal(actual, error.ActualValue);
    }
}
