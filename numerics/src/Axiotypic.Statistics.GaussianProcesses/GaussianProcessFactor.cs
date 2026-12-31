// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// For n inputs, the caller supplies n × n entries in row order. The lower triangle holds the
// Cholesky factor L, where L Lᵀ = K + diagonal × I. K is the kernel matrix and the diagonal
// adjustment can include observation noise and jitter. Reusing this buffer avoids allocating
// a square matrix at every step of a sampler.
internal static class GaussianProcessFactor
{
    // Above the diagonal, cache the exponential factor in each correlation for the gradient
    // calculation. For Matérn kernels the polynomial factor is applied separately. A NaN means
    // that the gradient must use the tail formula. Discard the buffer on failure.
    internal static bool TryFactor(ReadOnlySpan<double> inputs, GaussianProcessKernel kernel, double scale,
        double variance, double diagonal, Span<double> lower)
    {
        if (!(scale > 0 && variance > 0 && diagonal >= 0) || !double.IsFinite(scale) ||
            !double.IsFinite(variance + diagonal))
        {
            return false;
        }

        var n = inputs.Length;
        for (var i = 0; i < n; i++)
        {
            var row = lower.Slice(i * n, n);
            for (var j = 0; j <= i; j++)
            {
                var covariance = variance + diagonal;
                if (i != j)
                {
                    covariance = StationaryCovariance.EvaluateFinite(kernel, inputs[i], inputs[j], scale, variance,
                        out lower[j * n + i]);
                }

                var residual = covariance - PinnedPrimitives.Dot<double>(row[..j], lower.Slice(j * n, j));
                if (i == j)
                {
                    if (!(residual > 0) || !double.IsFinite(residual))
                    {
                        return false;
                    }

                    row[j] = Math.Sqrt(residual);
                }
                else
                {
                    row[j] = residual / lower[j * n + j];
                }
            }
        }

        return true;
    }

    // Forward substitution solves L z = right. For residuals with covariance L Lᵀ, z has
    // identity covariance (whitened residuals). The result can replace right in place.
    internal static void SolveLower(ReadOnlySpan<double> lower, ReadOnlySpan<double> right, Span<double> result)
    {
        var n = right.Length;
        for (var i = 0; i < n; i++)
        {
            var residual = right[i] - PinnedPrimitives.Dot<double>(lower.Slice(i * n, i), result[..i]);
            result[i] = residual / lower[i * n + i];
        }
    }

    // Back substitution solves Lᵀ x = z in place. After SolveLower, this completes the solve
    // for (L Lᵀ) x = right without forming the inverse.
    internal static void SolveTranspose(ReadOnlySpan<double> lower, Span<double> result)
    {
        var n = result.Length;
        for (var i = n - 1; i >= 0; i--)
        {
            result[i] /= lower[i * n + i];
            var remaining = result[..i];
            VectorKernels.FusedMultiplyAdd(lower.Slice(i * n, i), -result[i], remaining, remaining);
        }
    }

    // In the multivariate normal log density, the squared length of the whitened residuals
    // measures the lack of fit. The determinant of L Lᵀ is the product of the squared diagonal
    // entries of L, so half its logarithm is the sum of their logarithms.
    internal static double LogLikelihood(ReadOnlySpan<double> lower, ReadOnlySpan<double> whitened)
    {
        var n = whitened.Length;
        var squared = PinnedPrimitives.Dot(whitened, whitened);
        var value = -0.5 * (n * Math.Log(2 * Math.PI) + squared);
        if (double.IsPositiveInfinity(squared) && VectorKernels.AllFinite(whitened))
        {
            // The squared length can overflow while half of it still fits.
            var half = new ExactProductSum();
            foreach (var z in whitened)
            {
                half.AddProduct(z, z, -1);
            }

            value = -half.GetSum() - 0.5 * n * Math.Log(2 * Math.PI);
        }

        for (var i = 0; i < n; i++)
        {
            value -= Math.Log(lower[i * n + i]);
        }

        return value;
    }
}
