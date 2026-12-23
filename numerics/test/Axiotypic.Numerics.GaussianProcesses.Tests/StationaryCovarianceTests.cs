// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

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

    [Fact]
    public void AnOutputThatOverlapsAnInputIsRejectedBeforeWriting()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] storage = [0, 1, 7, 7, 7, 7];
        AssertRejects(() => kernel.Fill(storage.AsSpan(0, 2), new TensorSpan<double>(storage.AsSpan(1), [2, 2])));
        AssertRejects(() => kernel.Cross(storage.AsSpan(0, 2), [3], new TensorSpan<double>(storage, [2, 1])));
        AssertRejects(() => kernel.Cross([3], storage.AsSpan(0, 2), new TensorSpan<double>(storage, [1, 2])));
        Assert.Equal<double[]>([0, 1, 7, 7, 7, 7], storage);

        kernel.Fill(storage.AsSpan(0, 2), new TensorSpan<double>(storage.AsSpan(2), [2, 2]));
        Assert.Equal<double[]>([0, 1, 1, Math.Exp(-0.5), Math.Exp(-0.5), 1], storage);

        static void AssertRejects(Action action) =>
            Assert.Throws<NumericsArgumentException>("destination", action);
    }

    [Fact]
    public void EmptyInputsWriteNothing()
    {
        var kernel = new StationaryCovariance(lengthScale: 1, variance: 1);
        double[] none = [];
        kernel.Fill([], new TensorSpan<double>(none, [0, 0]));
        kernel.Cross([], [1], new TensorSpan<double>(none, [0, 1]));
        kernel.Cross([1], [], new TensorSpan<double>(none, [1, 0]));
        kernel.Diagonal([], none);
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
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
    [InlineData(1, 1, (GaussianProcessKernel)3, "kernel", (GaussianProcessKernel)3)]
    public void AnInvalidParameterIsNamedInTheError(double lengthScale, double variance,
        GaussianProcessKernel family, string parameter, object actual)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(parameter,
            () => new StationaryCovariance(lengthScale, variance, family));
        Assert.Equal(actual, error.ActualValue);
    }
}
