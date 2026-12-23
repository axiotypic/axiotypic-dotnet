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
        _ = Assert.Throws<ArgumentException>("destination", () => kernel.Fill([0, 1], Matrix()));
        Assert.All(destination, entry => Assert.Equal(7, entry));

        TensorSpan<double> Matrix() => new(destination, [3, 3]);

        static void AssertRejects(string parameter, Action action) =>
            Assert.Throws<ArgumentOutOfRangeException>(parameter, action);
    }
}
