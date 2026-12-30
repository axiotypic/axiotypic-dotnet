// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Fits a Gaussian process to one response per training row using the full covariance matrix.</summary>
/// <remarks>
/// <para>
/// Create a regressor with <see cref="GaussianProcessRegressors.Exact(Kernel, double)"/>. Pass <c>Fit</c> an n × p matrix
/// of features and a vector of n responses. Each row is one observation and each column one feature.
/// Both dimensions must be positive and all values finite. The model copies the features and stores
/// the responses relative to the prior mean. It uses the features in the units supplied and keeps the
/// kernel and noise parameters fixed.
/// </para>
/// <para>
/// Use <c>FitSpan</c> for a view of a matrix, including a slice with gaps between rows.
/// <c>Fit</c> and <c>FitSpan</c> throw <see cref="ArgumentException"/> for a shape mismatch or a
/// nonfinite value. The weighted fitting methods throw <see cref="NotSupportedException"/>.
/// </para>
/// <para>
/// Let K[i,j] be the kernel evaluated at training rows i and j. The covariance matrix A of the responses
/// is K with <see cref="NoiseVariance"/> added to each diagonal entry. Independent errors add variance
/// to each response without changing the covariance between different responses. Given responses y,
/// the fit solves Aα = y for coefficients α. It reorders rows and columns together and writes A = LLᵀ
/// in that order. This Cholesky factorization turns one system into two triangular systems that are
/// easier to solve. With a <see cref="Trend"/>, K includes the covariance from its coefficients and y holds
/// the responses less the prior mean.
/// </para>
/// <para>
/// A must be positive definite, meaning that every nonzero linear combination of the responses has
/// positive variance. For example, two identical inputs with zero noise would give a difference with
/// zero variance. Such a fit fails even if the responses agree. A model can also run out of independent
/// information at distinct inputs. For example, a random straight line has only an intercept and a
/// slope, so two heights at distinct inputs already determine a third. Three noiseless readings of
/// that line give a singular matrix. No extra noise is added automatically.
/// </para>
/// <para>
/// At each step the fit chooses the row with the largest fraction of its original variance still
/// unexplained by the rows already selected. For n rows, each selected fraction and the smallest
/// eigenvalue of the training correlation matrix must exceed 32 × n × 2⁻⁵². If the noise variance is
/// positive, its fraction of each diagonal entry must also exceed this limit. For subnormal variances
/// the limit increases to account for the wider relative spacing of representable values near zero.
/// </para>
/// <para>
/// Fitting throws <see cref="InvalidOperationException"/> if the matrix fails these checks or a
/// numerical refinement fails. It throws <see cref="OverflowException"/> if a matrix is too large for
/// an array or the covariance or log marginal likelihood exceeds the range of a <see cref="double"/>.
/// </para>
/// </remarks>
public sealed class ExactGaussianProcessRegressor : Regressor<ExactGaussianProcessModel>
{
    // The covariance of two latent values, with the coefficients of the trend integrated out.
    private readonly Kernel _covariance;

    internal ExactGaussianProcessRegressor(Kernel kernel, double noiseVariance, LinearTrend? trend)
    {
        Kernel = kernel;
        NoiseVariance = noiseVariance;
        Trend = trend;
        _covariance = trend?.AddCovariance(kernel) ?? kernel;
    }

    /// <summary>The fixed kernel that gives the covariance of two function values before fitting, without the
    /// covariance that a trend adds.</summary>
    public Kernel Kernel { get; }

    /// <summary>The prior for a linear trend, or null for a prior mean of zero.</summary>
    public LinearTrend? Trend { get; }

    /// <summary>The variance of the independent measurement error in each response, in squared response
    /// units. Zero requests a noiseless fit.</summary>
    public double NoiseVariance { get; }

    /// <inheritdoc/>
    protected override ExactGaussianProcessModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var responses = PrepareResponses(features, targets);
        return Condition(features, responses, new double[checked(targets.Length * targets.Length)], cancellationToken);
    }

    // Checks the size of the fit and returns the responses less the prior mean.
    internal ReadOnlySpan<double> PrepareResponses(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets)
    {
        var width = checked((int)features.Lengths[1]);
        if (Trend is not null && Trend.FeatureCount != width)
        {
            throw new ArgumentException(
                $"The trend has {Trend.FeatureCount} slopes, but the features have {width} columns.", nameof(features));
        }

        GaussianProcessRegressors.EstimateExactFitBytes(targets.Length, width);
        return Trend is null ? targets : Trend.Residuals(features, targets);
    }

    // Fits prepared responses. The matrix has room for the training covariance and is left as scratch, so that a search
    // over the parameters can use it again.
    internal ExactGaussianProcessModel Condition(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> responses,
        double[] matrix, CancellationToken cancellationToken)
    {
        var n = responses.Length;
        var width = checked((int)features.Lengths[1]);
        _covariance.Symmetric(features, matrix);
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
            orderedTargets[i] = responses[row];
            for (var j = 0; j < width; j++)
            {
                training[i * width + j] = features[row, j];
            }
        }

        var system = new TrainingSystem(_covariance, NoiseVariance, training, width, factor);
        var weights = factor.SolveScaled(orderedTargets);
        var likelihood = LogLikelihood(system, weights, orderedTargets, condition, matrix, permutation,
            cancellationToken);
        return new ExactGaussianProcessModel(Kernel, Trend, width, system, weights, likelihood, condition, orderedTargets);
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
                var diagonal = _covariance.ExactCovariance(features, i, features, i);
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

    // In the normal log density, HalfQuadratic = yᵀA⁻¹y / 2 measures the size of the responses
    // relative to their covariance. Prediction also uses it because 2 × HalfQuadratic = ‖L⁻¹y‖².
    // The original matrix and permutation are now available as scratch space.
    private LikelihoodTerms LogLikelihood(TrainingSystem system, ScaledLinearSolution weights,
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
            ? new LikelihoodTerms(likelihood, logNormalization, halfQuadratic)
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
            var diagonal = _covariance.ExactCovariance(training, i, training, i);
            diagonal.AddProduct(NoiseVariance, 1);
            var exponent = diagonal.MagnitudeExponent >> 1;
            exponents[i] = exponent;
            exponentSum += exponent;
            diagonal.Multiply(1, -2 * exponent);

            // Store B = L Lᵀ. Keep each L entry's leading double in the lower
            // triangle and its rounding remainder in the upper triangle.
            // Rounding even one multiplier can erase bits of the next pivot
            // when the training rows are almost parallel.
            var response = new ExactProductSum();
            response.AddProduct(targets[i], 1, -exponent);
            var row = matrix.Slice(i * n, n);
            var tails = Tails(matrix, n, i);
            for (var j = 0; j < i; j++)
            {
                var entry = _covariance.ExactCovariance(training, i, training, j);
                entry.Multiply(1, -exponent - exponents[j]);
                var other = matrix.Slice(j * n, j);
                var otherTails = Tails(matrix, n, j);
                SubtractDot(ref entry, row[..j], other);
                SubtractDot(ref entry, row[..j], otherTails);
                SubtractDot(ref entry, tails[..j], other);
                SubtractDot(ref entry, tails[..j], otherTails);

                var (high, low) = Divide(entry, matrix[j * n + j], diagonalTails[j]);
                row[j] = high;
                tails[j] = low;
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

        // The remainders of row i fill the part of row n - 1 - i above the diagonal, so that they are contiguous.
        static Span<double> Tails(Span<double> matrix, int n, int i) => matrix.Slice((n - 1 - i) * n + n - i, i);

        static void SubtractDot(ref ExactProductSum sum, ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            var product = ExactDotProduct.Compute(a, b);
            product.Multiply(-1);
            sum.Add(product);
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
