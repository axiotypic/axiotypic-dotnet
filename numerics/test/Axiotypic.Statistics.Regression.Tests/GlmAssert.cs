// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Regression;

/// <summary>Comparisons for fits of a <see cref="GlmSpec"/>.</summary>
/// <remarks>
/// The tolerance is the rule for deterministic results in docs/categorical-models-checks.md. It was set before any of the
/// comparisons ran.
/// </remarks>
internal static class GlmAssert
{
    internal static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(actual - expected) <= 1e-10 + 1e-8 * Math.Abs(expected), $"Expected {expected:R}, got {actual:R}.");

    internal static void Near(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Near(expected[i], actual[i]);
        }
    }

    /// <summary>Compares two square matrices after multiplying the first by a number.</summary>
    internal static void Near(ReadOnlyTensorSpan<double> expected, ReadOnlyTensorSpan<double> actual, double scale = 1)
    {
        Assert.Equal(expected.Lengths[0], actual.Lengths[0]);
        for (var i = 0; i < expected.Lengths[0]; i++)
        {
            for (var j = 0; j < expected.Lengths[1]; j++)
            {
                Near(scale * expected[i, j], actual[i, j]);
            }
        }
    }

    /// <summary>Checks every number that does not have one entry for each row.</summary>
    internal static void NearSummary(RegressionFit expected, ExtendedGlmFit actual)
    {
        Near(expected.Coefficients.AsReadOnlySpan(), actual.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, actual.Covariance);
        Near(expected.Deviance, actual.Deviance);
        Near(expected.LogLikelihood, actual.LogLikelihood!.Value);
        Near(expected is GaussianFit gaussian ? gaussian.ResidualVariance : 1, actual.Dispersion!.Value);
        Assert.Equal(expected.Rank, actual.Rank);
        Assert.Equal(expected.ObservationCount, actual.ObservationCount);
        Assert.Equal(expected.DegreesOfFreedom, actual.DegreesOfFreedom);
    }
}
