// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// Decides when rounding the training covariance can spoil a prediction enough to need higher precision.
// Nearly identical observations with little noise can have a difference with very small
// variance. Rounding the covariance can then hide most of the uncertainty in that difference.
// The scales bound the training standard deviations. A subnormal squared pivot widens the bounds to
// zero and infinity, disabling shortcuts that rely on them.
internal readonly record struct GaussianProcessCondition(double RefinementThreshold, double MinimumCrossMagnitude,
    double SmallestScale, double LargestScale)
{
    // For training covariance A = LLᵀ and query covariances b, ‖L⁻¹b‖² is the variance
    // explained by the observations. Bound its square root without solving a system for b.
    // ‖L⁻¹b‖ ≤ ProjectionGain × max(|bᵢ| / √Aᵢᵢ).
    internal double ProjectionGain { get; private init; }

    // At this scale, errors in the training covariance can cost half the significand.
    private static readonly double RefinementLimit = Math.ScaleB(1, -26);

    // A small pivot or correlation eigenvalue can affect even a large mean.
    internal bool RequiresRefinement => RefinementThreshold == 1;

    // For w = A⁻¹b the posterior variance v is the variance of the prediction error f(x) − wᵀy.
    // The independent training noise alone contributes σ²‖w‖², so v is at least that large.
    // To first order, rounding A by δA changes v by wᵀδA w, a relative error of at most ‖δA‖ / σ². Compared with
    // solutions of 200 bits, smooth kernels had errors below 2n × 2^-53 × max(Aᵢᵢ) / σ² for up to 1,600 rows. If the noise
    // is at least n × 2^-26 of the largest variance, v therefore keeps half the significand and needs only the usual
    // cancellation test. This does not cover the covariance of two queries, which can be much smaller than either variance.
    internal double VarianceThreshold => NoiseLimitsVarianceErrors && !RequiresRefinement
        ? RefinementLimit : RefinementThreshold;

    private bool NoiseLimitsVarianceErrors { get; init; }

    // The correlation eigenvalue bound n × 2^-47 allows a gain of at most
    // 2^24 on a vector of n errors each bounded by one unit in normalized
    // coordinates. Reserve 80 bits for a full significand and cancellation.
    private const int MinimumProjectionPower = -1022 + 24 + 80;
    internal static readonly double MinimumProjectionMagnitude = Math.ScaleB(1, MinimumProjectionPower);

    // Rounding the training covariance changes the explained variance of a query by a relative error
    // of about 2^-52 / λ_min(C), where C is the correlation matrix. Widen the usual half-significand
    // cancellation test by 1 / λ_min(C). No pivot is a smaller fraction of its variance than λ_min(C),
    // so the smallest fraction gives a first estimate. Compare each pivot to its own original variance,
    // in permutation order.
    private static GaussianProcessCondition FromPivots(ReadOnlySpan<double> matrix, CholeskyFactorization factor,
        ReadOnlySpan<int> permutation)
    {
        var smallest = 1.0;
        var smallestScale = double.PositiveInfinity;
        var largestScale = 0.0;
        for (var i = 0; i < factor.Order; i++)
        {
            var pivot = factor.GetLDiagonal(i);
            if (pivot < Math.ScaleB(1, -511)) // Subnormal squared pivot.
            {
                // No scale bounds the effect of a lost covariance.
                return new GaussianProcessCondition(1, double.PositiveInfinity, 0, double.PositiveInfinity);
            }

            var row = permutation[i];
            var scale = Math.Sqrt(matrix[row * factor.Order + row]);
            smallestScale = Math.Min(smallestScale, scale);
            largestScale = Math.Max(largestScale, scale);
            var fraction = pivot / scale;
            smallest = Math.Min(smallest, fraction * fraction);
        }

        // Normal pivots give sqrt(Aᵢᵢ) ≥ Lᵢᵢ ≥ 2^-511. Normalizing a lost
        // cross entry can therefore amplify it by another 2^511. The full
        // projection norm is at least max|bᵢ| / largestScale.
        var minimumCrossMagnitude = Math.ScaleB(largestScale, MinimumProjectionPower + 511);
        return new GaussianProcessCondition(Math.Min(1, RefinementLimit / smallest), minimumCrossMagnitude,
            smallestScale, largestScale);
    }

    // A positive final pivot can overstate the smallest eigenvalue by orders of magnitude.
    // Test the correlation matrix C so that changing the units of a row does not change
    // the criterion. The fitted factor owns its data, leaving the covariance as scratch.
    internal static GaussianProcessCondition Check(Span<double> matrix, CholeskyFactorization factor,
        ReadOnlySpan<int> permutation, double noiseVariance, double tolerance,
        CancellationToken cancellationToken)
    {
        var condition = FromPivots(matrix, factor, permutation);
        var n = factor.Order;
        var largestVariance = 0.0;
        for (var i = 0; i < n; i++)
        {
            ref var diagonal = ref matrix[i * n + i];
            largestVariance = Math.Max(largestVariance, diagonal);
            diagonal = Math.Sqrt(diagonal);
        }

        // For a positive semidefinite kernel the smallest normalized noise variance
        // bounds the eigenvalues from below. The pivots are close enough if they
        // come within a factor of two of that bound.
        var noiseBound = noiseVariance / largestVariance;
        condition = condition with { NoiseLimitsVarianceErrors = noiseBound >= Math.ScaleB(n, -26) };
        if (!condition.RequiresRefinement && RefinementLimit > 2 * condition.RefinementThreshold * noiseBound)
        {
            var threshold = RefinementLimit * EstimateInverseNorm(matrix, factor, permutation);
            condition = condition with { RefinementThreshold = Math.Clamp(threshold, condition.RefinementThreshold, 1) };
        }

        // First try to certify both numerical rank and accuracy with a single
        // shift. If the estimate already requires refinement, only rank matters.
        // Allow another tolerance for round-off.
        var shift = condition.RequiresRefinement ? tolerance : Math.Max(tolerance, RefinementLimit);
        if (noiseBound > 2 * shift)
        {
            return condition with { ProjectionGain = Gain(n, noiseBound) };
        }

        // Keep the correlations in the upper triangle. Both shifted tests can
        // then use the lower triangle and diagonal as independent scratch space.
        var largestCorrelation = 0.0;
        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = matrix.Slice(i * n, n);
            for (var j = i + 1; j < n; j++)
            {
                // Divide separately to avoid forming a product of extreme scales.
                row[j] = row[j] / matrix[j * n + j] / row[i];
                largestCorrelation = Math.Max(largestCorrelation, Math.Abs(row[j]));
            }
        }

        var offDiagonalBound = (n - 1) * largestCorrelation;
        if (ExceedsShift(matrix, n, offDiagonalBound, shift, cancellationToken))
        {
            return condition with { ProjectionGain = Gain(n, shift) };
        }

        // Collective near-dependence can leave every individual pivot large.
        // Keep a valid fit in this range and refine its predictions and likelihood.
        if (shift > tolerance && (noiseBound > 2 * tolerance
            || ExceedsShift(matrix, n, offDiagonalBound, tolerance, cancellationToken)))
        {
            return condition with { RefinementThreshold = 1, ProjectionGain = Gain(n, tolerance) };
        }

        throw new NumericsArgumentException("The smallest correlation eigenvalue must exceed the tolerance.");
    }

    // With D = diag(A) and the correlation matrix C, ‖L⁻¹b‖² = (D^-½ b)ᵀ C⁻¹ (D^-½ b). That is at most
    // n × max(bᵢ² / Aᵢᵢ) divided by the smallest eigenvalue of C. Halve the eigenvalue for the rounding
    // errors in A and in the test that bounds it.
    private static double Gain(int n, double smallestEigenvalue) => Math.Sqrt(2 * n / smallestEigenvalue);

    // Estimates 1 / λ_min(C) by inverse iteration, given the square roots of the variances on the diagonal of the
    // matrix. Each growth factor of the vector is a lower bound, and they never decrease. If v is the unit eigenvector
    // for λ_min(C) and x the unit start, the last of k factors is at least |vᵀx|^(1/k) / λ_min(C). A random start makes
    // vᵀx about 1/√n, so four solves give a good part of the true value.
    private static double EstimateInverseNorm(ReadOnlySpan<double> matrix, CholeskyFactorization factor,
        ReadOnlySpan<int> permutation)
    {
        var n = factor.Order;
        var random = new Philox(seed: 1);
        var vector = new double[n];
        for (var i = 0; i < n; i++)
        {
            vector[i] = random.NextDouble() - 0.5;
        }

        var growth = 0.0;
        for (var step = 0; step < 4; step++)
        {
            // With A = D C D for the diagonal D of square roots, C⁻¹ x = D A⁻¹ D x.
            var norm = DenseMatrix.Norm(vector);
            for (var i = 0; i < n; i++)
            {
                vector[i] = vector[i] / norm * matrix[permutation[i] * (n + 1)];
            }

            factor.Solve(vector, vector);
            for (var i = 0; i < n; i++)
            {
                vector[i] *= matrix[permutation[i] * (n + 1)];
            }

            growth = DenseMatrix.Norm(vector);
        }

        return growth;
    }

    private static bool ExceedsShift(Span<double> matrix, int n, double offDiagonalBound, double shift,
        CancellationToken cancellationToken)
    {
        // Establish positive definiteness of C − shift I by strict diagonal
        // dominance when possible, otherwise by Cholesky.
        var shiftedDiagonal = 1 - shift;
        if (offDiagonalBound < shiftedDiagonal)
        {
            return true;
        }

        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = matrix.Slice(i * n, i);
            for (var j = 0; j < i; j++)
            {
                var previous = matrix.Slice(j * n, j + 1);
                row[j] = (matrix[j * n + i] - PinnedPrimitives.Dot<double>(row[..j], previous[..j])) / previous[j];
            }

            var pivot = shiftedDiagonal - PinnedPrimitives.Dot<double>(row, row);
            if (!(pivot > 0))
            {
                return false;
            }

            matrix[i * n + i] = Math.Sqrt(pivot);
        }

        return true;
    }
}
