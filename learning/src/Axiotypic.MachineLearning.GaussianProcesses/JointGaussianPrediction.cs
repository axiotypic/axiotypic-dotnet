// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>The joint normal distribution of the underlying function at all query rows, given the
/// training data.</summary>
/// <remarks>
/// The result owns the mean vector and covariance matrix and exposes read-only views in query order.
/// The covariance describes how the uncertain function values vary together. It excludes the noise of
/// new measurements.
/// </remarks>
/// <example>
/// For a change from the first input to the second, subtract the means. In the variance, subtract
/// twice the covariance. Here the function is a line with an uncertain intercept and slope.
/// The intercept cancels in the rise from 1 to 2, leaving the slope. The variance is
/// <c>7/12 + 19/12 − 2 × 11/12 = 1/3</c>. A negative covariance would increase the variance
/// of a difference.
/// <code language="csharp">
/// using System.Numerics.Tensors;
/// using Axiotypic.MachineLearning.GaussianProcesses;
/// using Axiotypic.Statistics.GaussianProcesses;
///
/// var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
/// var kernel = Kernels.Constant(variance: 1) + Kernels.Linear(variance: 1);
/// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1).Fit(x, [1.0, 4.0, 4.0]);
/// var query = Tensor.Create(new double[] { 1, 2 }, [2, 1]);
/// var joint = model.PredictJointLatent(query);
/// var c = joint.Covariance;
/// double change = joint.Mean[1] - joint.Mean[0];           // 1
/// double variance = c[0, 0] + c[1, 1] - 2 * c[0, 1];     // 1/3
/// </code>
/// </example>
public sealed class JointGaussianPrediction
{
    private readonly double[] _mean;
    private readonly double[] _covariance;

    internal JointGaussianPrediction(double[] mean, double[] covariance, int clampedVarianceCount)
    {
        _mean = mean;
        _covariance = covariance;
        ClampedVarianceCount = clampedVarianceCount;
    }

    /// <summary>The expected function value at each query row after fitting.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>A symmetric q × q matrix for q query rows. Entry [i, j] is the covariance between
    /// the function values at rows i and j. Entry [i, i] is the variance at row i.</summary>
    /// <remarks>
    /// A positive covariance means that when one value is above its predicted mean, the other tends
    /// to be above its own mean too. A negative covariance indicates the opposite tendency.
    /// Repeated inputs refer to the same function value. Their difference has zero variance, so
    /// the matrix can be singular even when the individual variances are positive. A zero diagonal
    /// entry, even one due to rounding, has a zero row and column.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_mean.Length, _mean.Length]);

    /// <summary>How many small negative diagonal entries caused by rounding were set to zero.
    /// Exact zeros do not count.</summary>
    public int ClampedVarianceCount { get; }
}
