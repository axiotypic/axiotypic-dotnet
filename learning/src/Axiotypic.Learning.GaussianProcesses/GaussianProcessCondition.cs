// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.GaussianProcesses;

// The scales are the square roots of the smallest and largest training variances.
internal readonly record struct GaussianProcessCondition(double RefinementThreshold, double MinimumCrossMagnitude,
    double SmallestScale, double LargestScale)
{
    // Bounds a projection by its covariances: ‖L⁻¹b‖ ≤ ProjectionGain × max(|bᵢ| / √Aᵢᵢ).
    internal double ProjectionGain { get; private init; }

    // At this scale, errors in the training covariance can cost half the significand.
    private static readonly double RefinementLimit = Math.ScaleB(1, -26);

    // A small pivot or correlation eigenvalue can affect even a large mean.
    internal bool RequiresRefinement => RefinementThreshold == 1;

    // The correlation eigenvalue bound n × 2^-47 allows a gain of at most
    // 2^24 on a vector of n errors each bounded by one unit in normalized
    // coordinates. Reserve 80 bits for a full significand and cancellation.
    private const int MinimumProjectionPower = -1022 + 24 + 80;
    internal static readonly double MinimumProjectionMagnitude = Math.ScaleB(1, MinimumProjectionPower);

    // A small pivot amplifies errors in the rounded Gram matrix. Widen the
    // usual half-significand cancellation test by the inverse pivot fraction.
    // Compare each pivot to its own original variance, in permutation order.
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
        // First try to certify both numerical rank and accuracy with a single
        // shift. If the pivots already require refinement, only rank matters.
        var shift = condition.RequiresRefinement ? tolerance : Math.Max(tolerance, RefinementLimit);
        var largestVariance = 0.0;
        for (var i = 0; i < n; i++)
        {
            ref var diagonal = ref matrix[i * n + i];
            largestVariance = Math.Max(largestVariance, diagonal);
            diagonal = Math.Sqrt(diagonal);
        }

        // For a positive semidefinite kernel the smallest normalized noise variance
        // bounds the eigenvalues from below. Allow another tolerance for round-off.
        var noiseBound = noiseVariance / largestVariance;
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
                row[j] = (matrix[j * n + i] - TensorPrimitives.Dot<double>(row[..j], previous[..j])) / previous[j];
            }

            var pivot = shiftedDiagonal - TensorPrimitives.Dot<double>(row, row);
            if (!(pivot > 0))
            {
                return false;
            }

            matrix[i * n + i] = Math.Sqrt(pivot);
        }

        return true;
    }
}
