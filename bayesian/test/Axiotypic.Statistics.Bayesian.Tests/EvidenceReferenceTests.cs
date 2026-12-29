// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent integrals for the examples in docs/bayesian-compendium-plan.md.</summary>
public sealed class EvidenceReferenceTests
{
    internal const double Tolerance = 1e-12;
    internal const double FirstProbability = 0.5641803271417954;
    internal const double CorrelatedDensity = -3.630421427529236;

    [Fact]
    public void IntegratingTheNormalPriorsAlsoGivesTheSimulationErrorScale()
    {
        // Convolution adds the prior variance to the measurement variance.
        var first = Math.Exp(LogNormal(10, 8, 10));
        var second = Math.Exp(LogNormal(10, 10, 25));
        var probability = first / (first + second);
        Assert.Equal(FirstProbability, probability, Tolerance);

        // Squaring the measurement density halves its variance and leaves a constant multiplier.
        var relativeVariance = RelativeVariance(8, 1, first) + RelativeVariance(10, 16, second);
        var error = probability * (1 - probability) * Math.Sqrt(relativeVariance / 65536);
        Assert.Equal(0.0005630901146566995, error, Tolerance);

        static double RelativeVariance(double mean, double variance, double integral) =>
            Math.Exp(LogNormal(10, mean, variance + 4.5)) / (6 * Math.Sqrt(Math.PI) * integral * integral) - 1;
    }

    [Fact]
    public void OneSharedRateSurvivesTheBatchBoundary()
    {
        // A two-node rule integrates every cubic under Beta(2, 3). Check the first three raw moments.
        var low = (3 - Math.Sqrt(2)) / 7;
        var high = (3 + Math.Sqrt(2)) / 7;
        var weight = (0.4 - low) / (high - low);
        double Average(Func<double, double> f) => (1 - weight) * f(low) + weight * f(high);
        Assert.Equal(0.4, Average(p => p), Tolerance);
        Assert.Equal(0.2, Average(p => p * p), Tolerance);
        Assert.Equal(4.0 / 35, Average(p => p * p * p), Tolerance);

        // The ordered outcomes are 1, 0, 1. The first two give a Beta(3, 4) posterior.
        var first = Average(p => p * (1 - p));
        var together = Average(p => p * (1 - p) * p);
        Assert.Equal(1.0 / 5, first, Tolerance);
        Assert.Equal(3.0 / 7, together / first, Tolerance);
        Assert.Equal(3.0 / 35, together, Tolerance);
        var separate = Average(p => p) * Average(p => 1 - p) * Average(p => p);
        Assert.Equal(0.096, separate, Tolerance);
        Assert.True(Math.Abs(separate - together) > 0.01);
    }

    [Fact]
    public void BothConditionalOrdersRecoverTheOriginalJointDensity()
    {
        // Marginal mean (2, 0), covariance [[5, 2], [2, 4]], residual (1, -1).
        var joint = -Math.Log(2 * Math.PI) - Math.Log(16) / 2 - 13.0 / 32;
        Assert.Equal(CorrelatedDensity, joint, Tolerance);
        Assert.Equal(joint, LogNormal(3, 2, 5) + LogNormal(-1, 0.4, 3.2), Tolerance);
        Assert.Equal(joint, LogNormal(-1, 0, 4) + LogNormal(3, 1.5, 4), Tolerance);
    }

    private static double LogNormal(double value, double mean, double variance) =>
        -0.5 * (Math.Log(2 * Math.PI * variance) + (value - mean) * (value - mean) / variance);
}
