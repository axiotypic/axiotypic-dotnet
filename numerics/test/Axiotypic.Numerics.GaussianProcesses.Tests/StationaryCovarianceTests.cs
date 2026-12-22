// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
}
