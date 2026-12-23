// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.GaussianProcesses;

/// <summary>Covariance functions with fixed, nonnegative variance parameters.</summary>
public static class Kernels
{
    /// <summary>Returns the same covariance <paramref name="variance"/> for every pair of rows.</summary>
    public static Kernel Constant(double variance)
    {
        ValidateVariance(variance);
        return new AffineKernel(linearVariance: 0, constantVariance: variance);
    }

    /// <summary>
    /// Returns the uncentered dot product of each pair of rows times <paramref name="variance"/>,
    /// compensating for rounding in products and sums.
    /// </summary>
    public static Kernel Linear(double variance)
    {
        ValidateVariance(variance);
        return new AffineKernel(linearVariance: variance, constantVariance: 0);
    }

    /// <summary>
    /// Returns a squared exponential kernel with a positive length scale shared across columns.
    /// For distance d and length scale ℓ the covariance is variance × exp(−½(d/ℓ)²).
    /// </summary>
    public static Kernel SquaredExponential(double variance, double lengthScale)
    {
        ValidateVariance(variance);
        if (!double.IsFinite(lengthScale) || lengthScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthScale), "Length scale must be finite and positive.");
        }

        return variance == 0 ? new AffineKernel(0, 0) : new SquaredExponentialKernel(variance, lengthScale);
    }

    /// <summary>
    /// Adds covariance functions on the same features. The grouping of nested sums does not affect
    /// the result: constant and linear terms combine into one, and the others follow from left to
    /// right with compensation for rounding.
    /// </summary>
    public static Kernel Sum(Kernel left, Kernel right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left is AffineKernel first && right is AffineKernel second
            ? first.Combine(second) : new SumKernel(left, right);
    }

    private static void ValidateVariance(double variance)
    {
        if (!double.IsFinite(variance) || variance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variance), "Variance must be finite and nonnegative.");
        }
    }
}
