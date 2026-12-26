// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

/// <summary>Gaussian process regression for one real-valued response.</summary>
public static class GaussianProcessRegressors
{
    /// <summary>
    /// Configures exact conditioning with zero prior mean, a fixed kernel and independent Gaussian
    /// observation noise. The same finite nonnegative noise variance applies to every observation.
    /// No numerical jitter is added. Fitting rejects positive noise that cannot be resolved
    /// at the scale of a training diagonal in double precision.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The noise variance is negative or not finite.</exception>
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (!double.IsFinite(noiseVariance) || noiseVariance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(noiseVariance),
                "Observation noise variance must be finite and nonnegative.");
        }

        return new ExactGaussianProcessRegressor(kernel, noiseVariance);
    }

    /// <summary>
    /// Estimates array storage in bytes for an exact fit, excluding inputs, object headers and
    /// arithmetic temporaries. Includes the training covariance, Cholesky factor, feature copy,
    /// ordered targets, weights, optional weight exponents and pivot permutation. A likelihood
    /// retry needs temporary storage for three additional doubles per observation. Also excludes the
    /// training covariances that a model keeps after a refined prediction.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A count is not positive.</exception>
    /// <exception cref="OverflowException">A matrix for these counts is too large for an array.</exception>
    public static long EstimateExactFitBytes(int observationCount, int featureCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(observationCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(featureCount);
        var square = (long)observationCount * observationCount;
        var data = (long)observationCount * featureCount;
        if (square > Array.MaxLength || data > Array.MaxLength)
        {
            throw new OverflowException("A dense training matrix exceeds the maximum array length.");
        }

        return sizeof(double) * (2 * square + data + 2L * observationCount) + 2L * sizeof(int) * observationCount;
    }

    // Subnormal numbers are one double.Epsilon apart, so their relative precision
    // degrades as the covariance approaches zero.
    internal static double RelativeTolerance(int observations, double variance) =>
        double.IsSubnormal(variance)
            ? 32.0 * observations * (double.Epsilon / variance)
            : Math.ScaleB(32.0 * observations, -52);
}

/// <summary>Fits a zero-mean Gaussian process by Cholesky factorization of the training covariance.</summary>
/// <remarks>
/// The training covariance including observation noise must be numerically positive definite.
/// Scaled diagonal pivoting chooses the largest remaining ratio of residual variance to
/// original variance. For n observations this ratio, the smallest eigenvalue of the training
/// correlation matrix, and the fraction of each diagonal due to positive observation noise
/// must exceed 32 × n × 2⁻⁵². For subnormal variances the tolerance increases with the
/// relative spacing. Zero noise requests a noiseless fit. A small correlation eigenvalue
/// can require additional work to refine the likelihood and predictions even when all
/// individual pivots are well resolved.
/// <para>
/// A fit throws <see cref="InvalidOperationException"/> if the covariance does not meet these limits, and
/// <see cref="OverflowException"/> if it, or the likelihood, is outside the range of a double or if a matrix is
/// too large for an array. The fitted model keeps a copy of the training rows.
/// </para>
/// </remarks>
public sealed class ExactGaussianProcessRegressor : Regressor<ExactGaussianProcessModel>
{
    internal ExactGaussianProcessRegressor(Kernel kernel, double noiseVariance)
    {
        Kernel = kernel;
        NoiseVariance = noiseVariance;
    }

    /// <summary>Fixed latent covariance function.</summary>
    public Kernel Kernel { get; }

    /// <summary>Variance of the independent Gaussian observation noise.</summary>
    public double NoiseVariance { get; }

    /// <inheritdoc/>
    protected override ExactGaussianProcessModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var n = targets.Length;
        var width = checked((int)features.Lengths[1]);
        GaussianProcessRegressors.EstimateExactFitBytes(n, width);
        var matrix = new double[checked(n * n)];
        Kernel.Symmetric(features, matrix);
        cancellationToken.ThrowIfCancellationRequested();
        var tolerance = AddNoise(features, matrix, n);
        var (factor, permutation, condition) = Factorize(matrix, n, tolerance, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // Keep the training rows and solved weights in factor order so future cross-covariances
        // need no permutation. The caller's feature and target buffers stay in their original order.
        var training = new double[checked(n * width)];
        // Keep the responses for refining severely canceled means. Rounding a
        // solved weight can otherwise erase a small component of the prediction.
        var orderedTargets = new double[n];
        for (var i = 0; i < n; i++)
        {
            var row = permutation[i];
            orderedTargets[i] = targets[row];
            for (var j = 0; j < width; j++)
            {
                training[i * width + j] = features[row, j];
            }
        }

        var system = new TrainingSystem(Kernel, NoiseVariance, training, width, factor);
        var weights = factor.SolveScaled(orderedTargets);
        var (likelihood, halfQuadratic) = LogLikelihood(system, weights, orderedTargets, condition, matrix, permutation,
            cancellationToken);
        return new ExactGaussianProcessModel(width, system, weights, likelihood, condition, orderedTargets,
            halfQuadratic);
    }

    // Adds the noise to the diagonal and returns the tolerance for the pivots.
    private double AddNoise(in ReadOnlyTensorSpan<double> features, Span<double> matrix, int n)
    {
        var pivotTolerance = 0.0;
        for (var i = 0; i < n; i++)
        {
            ref var variance = ref matrix[i * n + i];
            variance += NoiseVariance;
            if (NoiseVariance > 0 && variance >= double.MaxValue / 2)
            {
                // The prior can round to either side of the last finite noisy diagonal.
                var diagonal = Kernel.ExactCovariance(features, i, features, i);
                diagonal.AddProduct(NoiseVariance, 1);
                variance = diagonal.GetSum();
            }

            if (!double.IsFinite(variance))
            {
                throw new OverflowException("The training covariance exceeded the range of double precision.");
            }

            // Every pivot can depend on the least precise entry in the training diagonal.
            var tolerance = GaussianProcessRegressors.RelativeTolerance(n, variance);
            if (tolerance >= 1)
            {
                throw new InvalidOperationException(
                    $"The training variance at row {i} is too small to resolve. Rescale the covariance.");
            }

            pivotTolerance = Math.Max(pivotTolerance, tolerance);
            // A distinct diagonal is insufficient. For example, 2^52 + 1 is exact but its
            // square root rounds to 2^26, erasing the noise in the posterior variance.
            if (NoiseVariance > 0 && NoiseVariance / variance <= tolerance)
            {
                throw new InvalidOperationException(
                    $"The positive noise variance is too small relative to the training diagonal at row {i}. " +
                    "Double precision cannot reliably resolve it during factorization.");
            }
        }

        return pivotTolerance;
    }

    // Leaves the matrix as scratch.
    private (CholeskyFactorization Factor, int[] Permutation, GaussianProcessCondition Condition) Factorize(
        double[] matrix, int n, double tolerance, CancellationToken cancellationToken)
    {
        try
        {
            var (factor, permutation) = CholeskyFactorization.CreatePivoted<double>(new(matrix, [n, n]), tolerance,
                triangle: null, cancellationToken);
            return (factor, permutation, GaussianProcessCondition.Check(matrix, factor, permutation, NoiseVariance,
                tolerance, cancellationToken));
        }
        catch (NumericsArgumentException error)
        {
            throw new InvalidOperationException(
                "The training covariance including observation noise must be numerically positive definite.", error);
        }
    }

    // Returns the log likelihood and yᵀA⁻¹y / 2. Uses the matrix and the permutation as scratch.
    private (double Likelihood, double HalfQuadratic) LogLikelihood(TrainingSystem system, ScaledLinearSolution weights,
        double[] targets, GaussianProcessCondition condition, double[] matrix, int[] permutation,
        CancellationToken cancellationToken)
    {
        // The unhalved quadratic can overflow even for a finite log density.
        var halfQuadratic = weights.DotOrInfinity(targets, 0.5);
        var logDeterminant = system.Factor.LogDeterminant();
        // If even a quarter of the quadratic overflows, the likelihood cannot fit.
        var withinRetryRange = double.IsFinite(halfQuadratic)
            || double.IsFinite(weights.DotOrInfinity(targets, 0.25));
        if (withinRetryRange && condition.RequiresRefinement)
        {
            // Recover the precision lost at subnormal or poorly resolved pivots.
            (halfQuadratic, logDeterminant) = ScaledLikelihoodTerms(system.Rows, targets, matrix, permutation,
                cancellationToken);
        }

        var logNormalization = -0.5 * (logDeterminant + targets.Length * Math.Log(2 * Math.PI));
        var likelihood = logNormalization - halfQuadratic;
        if (withinRetryRange && halfQuadratic >= double.MaxValue / 2)
        {
            // Rounded weights can put the quadratic on either side of overflow.
            // At the midpoint even the much smaller normalization decides the tie.
            likelihood = system.RefineLogLikelihood(targets, logNormalization, cancellationToken);
            // Prediction only needs a finite estimate of the target norm.
            halfQuadratic = logNormalization - likelihood;
        }

        return double.IsFinite(likelihood)
            ? (likelihood, halfQuadratic)
            : throw new OverflowException("The log marginal likelihood exceeded the range of double precision.");
    }

    // Rounding can perturb a small pivot or eigenvalue substantially before
    // factorization, even when all entries remain in the normal range.
    // Rebuild B = S⁻¹ A S⁻¹ from the original kernel terms in pivot order.
    // Each Sᵢᵢ = 2^eᵢ brings Bᵢᵢ into [1, 4), even for mixed row scales.
    // The discarded covariance and permutation supply the scratch storage.
    private (double HalfQuadratic, double LogDeterminant) ScaledLikelihoodTerms(
        in ReadOnlyTensorSpan<double> training, ReadOnlySpan<double> targets, Span<double> matrix,
        Span<int> exponents, CancellationToken cancellationToken)
    {
        var n = targets.Length;
        var diagonalTails = new double[n];
        var z = new (double High, double Low)[n];
        var halfQuadratic = new ExactProductSum();
        var logDeterminant = new ExactProductSum();
        var exponentSum = 0;
        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var diagonal = Kernel.ExactCovariance(training, i, training, i);
            diagonal.AddProduct(NoiseVariance, 1);
            var exponent = diagonal.MagnitudeExponent >> 1;
            exponents[i] = exponent;
            exponentSum += exponent;
            diagonal.Multiply(1, -2 * exponent);

            // Store B = L Lᵀ. Keep each L entry's leading double in the lower
            // triangle and its rounding remainder in the transposed position.
            // Rounding even one multiplier can erase bits of the next pivot
            // when the training rows are almost parallel.
            var response = new ExactProductSum();
            response.AddProduct(targets[i], 1, -exponent);
            var row = matrix.Slice(i * n, n);
            for (var j = 0; j < i; j++)
            {
                var entry = Kernel.ExactCovariance(training, i, training, j);
                entry.Multiply(1, -exponent - exponents[j]);
                for (var k = 0; k < j; k++)
                {
                    SubtractProduct(ref entry, row[k], matrix[k * n + i], matrix[j * n + k], matrix[k * n + j]);
                }

                var (high, low) = Divide(entry, matrix[j * n + j], diagonalTails[j]);
                row[j] = high;
                matrix[j * n + i] = low;
                SubtractProduct(ref diagonal, high, low, high, low);
                SubtractProduct(ref response, high, low, z[j].High, z[j].Low);
            }

            var pivot = diagonal.GetSum();
            if (!(pivot > 0))
            {
                throw new InvalidOperationException("The scaled training covariance must be positive definite.");
            }

            logDeterminant.AddProduct(Math.Log(pivot), 1);
            var root = Math.Sqrt(pivot);
            row[i] = root;
            diagonal.AddProduct(-root, root);
            diagonalTails[i] = diagonal.GetSum(2 * root);

            // Solve L z = S⁻¹ y and accumulate zᵀz / 2 without first rounding z.
            z[i] = Divide(response, root, diagonalTails[i]);
            var (leading, remainder) = z[i];
            halfQuadratic.AddProduct(leading, leading, -1);
            halfQuadratic.AddProduct(leading, remainder);
            halfQuadratic.AddProduct(remainder, remainder, -1);
        }

        logDeterminant.AddProduct(2 * exponentSum, Math.Log(2));
        return (halfQuadratic.GetSum(), logDeterminant.GetSum());

        static (double High, double Low) Divide(ExactProductSum value, double divisor, double tail)
        {
            var high = value.GetSum(divisor);
            if (!double.IsFinite(high))
            {
                throw new OverflowException("The log marginal likelihood exceeded the range of double precision.");
            }

            value.AddProduct(-high, divisor);
            value.AddProduct(-high, tail);
            return (high, value.GetSum(divisor));
        }

        static void SubtractProduct(ref ExactProductSum sum, double a, double aTail, double b, double bTail)
        {
            sum.AddProduct(-a, b);
            sum.AddProduct(-a, bTail);
            sum.AddProduct(-aTail, b);
            sum.AddProduct(-aTail, bTail);
        }
    }
}
