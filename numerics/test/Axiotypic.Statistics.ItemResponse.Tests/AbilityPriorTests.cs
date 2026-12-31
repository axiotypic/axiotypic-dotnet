// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

public sealed class AbilityPriorTests
{
    [Fact]
    public void AMixtureHasTheMeanAndTheSpreadOfItsCurves()
    {
        // The variance is the average of the variances, 0.4, plus the variance of the means, 0.75.
        var prior = AbilityPrior.Mixture([1, 3], [-1, 1], [Math.Sqrt(0.7), Math.Sqrt(0.3)]);

        Assert.Equal(0.5, prior.Mean, 1e-15);
        Assert.Equal(Math.Sqrt(1.15), prior.StandardDeviation, 1e-15);
        Assert.Equal("a mix of 2 normal curves with a mean of 0.5 and a standard deviation of 1.072", prior.ToString());
    }

    [Fact]
    public void TheSizeOfTheWeightsDoesNotMatter()
    {
        var small = AbilityPrior.Mixture([1e-300, 3e-300], [-1, 1], [1, 1]);
        var large = AbilityPrior.Mixture([5e307, 1.5e308], [-1, 1], [1, 1]);

        Assert.Equal(0.5, small.Mean, 1e-15);
        Assert.Equal(0.5, large.Mean, 1e-15);
    }

    [Fact]
    public void ANormalCurveKeepsItsValues()
    {
        var prior = AbilityPrior.Normal(0.25, 1.5);

        Assert.Equal((0.25, 1.5), (prior.Mean, prior.StandardDeviation));
        Assert.Equal((0, 1), (AbilityPrior.StandardNormal.Mean, AbilityPrior.StandardNormal.StandardDeviation));
    }

    [Theory]
    [InlineData(1_000.1)]
    [InlineData(-1_000.1)]
    [InlineData(double.NaN)]
    public void AMeanOutsideItsLimitsIsAnError(double mean)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(mean), () => AbilityPrior.Normal(mean, 1));
        Assert.Throws<ArgumentOutOfRangeException>("means", () => AbilityPrior.Mixture([1, 1], [0, mean], [1, 1]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.0099)]
    [InlineData(10.1)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void ASpreadOutsideItsLimitsIsAnError(double deviation)
    {
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => AbilityPrior.Normal(0, deviation));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviations",
            () => AbilityPrior.Mixture([1, 1], [0, 0], [1, deviation]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AWeightMustBeFiniteAndPositive(double weight)
    {
        Assert.Throws<ArgumentOutOfRangeException>("weights", () => AbilityPrior.Mixture([1, weight], [0, 0], [1, 1]));
    }

    [Fact]
    public void TheListsOfAMixtureMustFitTogether()
    {
        Assert.Throws<ArgumentException>("weights", () => AbilityPrior.Mixture([], [], []));
        Assert.Throws<ArgumentException>("means", () => AbilityPrior.Mixture([1, 1], [0], [1, 1]));
        Assert.Throws<ArgumentException>("standardDeviations", () => AbilityPrior.Mixture([1, 1], [0, 0], [1]));
        Assert.Throws<ArgumentNullException>("weights", () => AbilityPrior.Mixture(null!, [0], [1]));
        Assert.Throws<ArgumentNullException>("means", () => AbilityPrior.Mixture([1], null!, [1]));
        Assert.Throws<ArgumentNullException>("standardDeviations", () => AbilityPrior.Mixture([1], [0], null!));
    }
}
