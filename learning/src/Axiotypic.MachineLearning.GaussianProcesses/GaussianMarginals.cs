// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>One normal distribution per query row, given the training data.</summary>
/// <remarks>
/// A marginal describes one predicted value on its own. The values can still be correlated.
/// To find the uncertainty in their sum or difference, use
/// <see cref="ExactGaussianProcessModel.PredictJointLatent(System.Numerics.Tensors.Tensor{double})"/>
/// for the underlying function.
/// This result owns the arrays and exposes read-only views in query order.
/// </remarks>
/// <example>
/// A normal distribution puts about 95% of its probability within 1.96 standard deviations
/// of its mean. Use the variance of a new reading for an interval for that reading. This
/// interval applies to one query, even when you predict at many inputs.
/// <code language="csharp">
/// using System;
/// using System.Numerics.Tensors;
/// using Axiotypic.MachineLearning.GaussianProcesses;
/// using Axiotypic.Statistics.GaussianProcesses;
///
/// var x = Tensor.Create&lt;double&gt;([0], [1, 1]);
/// var kernel = Kernels.Exponential(variance: 2, lengthScale: 1);
/// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1).Fit(x, [3.0]);
/// var reading = model.PredictObservations(x);
/// double halfWidth = 1.96 * Math.Sqrt(reading.Variance[0]);
/// double lower = reading.Mean[0] - halfWidth;
/// double upper = reading.Mean[0] + halfWidth;
/// Console.WriteLine($"{lower:F2} to {upper:F2}"); // About -0.53 to 4.53
/// </code>
/// </example>
public sealed class GaussianMarginals
{
    private readonly double[] _mean;
    private readonly double[] _variance;

    internal GaussianMarginals(double[] mean, double[] variance, int clampedVarianceCount)
    {
        _mean = mean;
        _variance = variance;
        ClampedVarianceCount = clampedVarianceCount;
    }

    /// <summary>The expected value at each input. The function and a new measurement have the same
    /// mean because the measurement error has mean zero.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>The uncertainty at each input, in squared response units.</summary>
    /// <remarks>
    /// <c>PredictLatent</c> reports the variance of the underlying function. <c>PredictObservations</c>
    /// includes the noise variance of a new measurement as well. Use <c>Math.Sqrt(result.Variance[i])</c>
    /// for the standard deviation in the original units.
    /// </remarks>
    public ReadOnlySpan<double> Variance => _variance;

    /// <summary>How many small negative function variances caused by rounding were set to zero.</summary>
    /// <remarks>The count excludes exact zeros. For new measurements the correction happens before
    /// adding the noise variance, so a corrected entry can have a positive final variance.</remarks>
    public int ClampedVarianceCount { get; }
}
