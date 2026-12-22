// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

// A query projected onto the training rows, without rounding away small terms
// from a sum of kernels. Only used when double precision loses the residual.
internal sealed class KernelProjection
{
    private const int OverflowPrecisionBits = 160;
    private readonly ExactProductSum[] _cross;
    private readonly ExactProductSum[] _residual;
    private readonly ExactProductSum[] _negativeWeights;

    internal KernelProjection(Kernel kernel, in ReadOnlyTensorSpan<double> training, CholeskyFactorization factor,
        double noise, in ReadOnlyTensorSpan<double> queries, int row)
    {
        _cross = Cross(kernel, training, queries, row);
        _residual = (ExactProductSum[])_cross.Clone();
        _negativeWeights = new ExactProductSum[factor.Order];
        var prior = kernel.ExactCovariance(queries, row, queries, row);
        Refine(kernel, training, factor, noise, _residual, prior, this);
    }

    private static ExactProductSum[] Cross(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        in ReadOnlyTensorSpan<double> queries, int row, int weightPower = 0)
    {
        var result = new ExactProductSum[training.Lengths[0]];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = kernel.ExactCovariance(queries, row, training, i, weightPower);
        }

        return result;
    }

    internal static double RefineMean(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        CholeskyFactorization factor, double noise, in ReadOnlyTensorSpan<double> queries, int row,
        ReadOnlySpan<double> targets, int targetNormPower)
    {
        var coefficients = new ExactProductSum[targets.Length];
        var smallestPivotPower = int.MaxValue;
        for (var i = 0; i < targets.Length; i++)
        {
            coefficients[i].AddProduct(targets[i], 1);
            smallestPivotPower = Math.Min(smallestPivotPower, Math.ILogB(factor.GetLDiagonal(i)));
        }

        // For A w = c, |w_i| ≤ √(cᵀA⁻¹c) / √(A_ii λ_min(C)). The fit checks
        // λ_min(C) ≥ 2^-47 for the correlation matrix C, and √A_ii ≥ L_ii.
        // Allow 25 bits for the eigenvalue and rounding the norm exponents.
        // Errors in A are amplified by both the target and query weights.
        var queryNormPower = kernel.ExactCovariance(queries, row, queries, row).MagnitudeExponent;
        var weightPower = Math.Max(0, (targetNormPower >> 1) + 25 - smallestPivotPower)
            + Math.Max(0, (queryNormPower >> 1) + 25 - smallestPivotPower);
        var (value, near) = Refine(kernel, training, factor, noise, Cross(kernel, training, queries, row, weightPower),
            default, null, coefficients, targetNormPower, weightPower);
        return near ? PredictionBoundary.Round(value, kernel, training, noise, queries, row,
            weightPower: weightPower, targets: targets) : value;
    }

    internal static double RefineLogLikelihood(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        CholeskyFactorization factor, double noise, ReadOnlySpan<double> targets, double logNormalization,
        CancellationToken cancellationToken)
    {
        // Refine A w = y. Keep the quadratic separate so a near tie can
        // use the determinant directly instead of a rounded normalization.
        var residual = new ExactProductSum[targets.Length];
        var coefficients = new ExactProductSum[targets.Length];
        for (var i = 0; i < targets.Length; i++)
        {
            residual[i].AddProduct(targets[i], 1);
            coefficients[i].AddProduct(targets[i], -0.5);
        }

        // Near overflow (y/2)ᵀA⁻¹(y/2) < 2^1024.
        return Refine(kernel, training, factor, noise, residual, default, null, coefficients,
            normPower: 1024, logNormalization: logNormalization, cancellationToken: cancellationToken).Value;
    }

    // Refine k(x,z) - w_xᵀ b_z directly, with -b_z in place of the responses.
    // For a noisy diagonal include the new observation's variance before rounding.
    internal static double RefineCovariance(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        CholeskyFactorization factor, double noise, in ReadOnlyTensorSpan<double> queries, int first, int second,
        double queryNoise = 0)
    {
        var coefficients = Cross(kernel, training, queries, second);
        var residual = first == second ? (ExactProductSum[])coefficients.Clone()
            : Cross(kernel, training, queries, first);
        for (var i = 0; i < coefficients.Length; i++)
        {
            coefficients[i].Multiply(-1);
        }

        var prior = kernel.ExactCovariance(queries, first, queries, second);
        prior.AddProduct(queryNoise, 1);
        var normPower = first == second ? prior.MagnitudeExponent
            : kernel.ExactCovariance(queries, second, queries, second).MagnitudeExponent;
        var (value, near) = Refine(kernel, training, factor, noise, residual, prior, null, coefficients, normPower);
        return near && first == second && queryNoise > 0
            ? PredictionBoundary.Round(value, kernel, training, noise, queries, first, prior) : value;
    }

    // Either retain a projection for reuse across a joint prediction, or refine
    // a single scalar result plus the product of the weights and coefficients.
    private static (double Value, bool Near) Refine(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        CholeskyFactorization factor, double noise, ExactProductSum[] residual, ExactProductSum result,
        KernelProjection? projection, ReadOnlySpan<ExactProductSum> coefficients = default,
        int normPower = 0, int weightPower = 0, double? logNormalization = null,
        CancellationToken cancellationToken = default)
    {
        var n = factor.Order;
        var solver = new ProjectionSolver(factor);
        // Retain at most 2,048 off-diagonal entries across passes. This fits
        // a 64-row triangle and keeps temporary storage bounded for large fits.
        ExactProductSum?[]? entries = null;
        for (var pass = 0; ; pass++)
        {
            int negligiblePower;
            if (projection is not null)
            {
                var power = projection.InnerProduct(result, projection).MagnitudeExponent;
                negligiblePower = Math.Max(-1075, power) - 96;
            }
            else
            {
                // A tiny correction can decide whether a scalar prediction or likelihood
                // rounds to the largest finite double or to infinity.
                var power = Math.Max(-1075, result.MagnitudeExponent);
                var precisionBits = power >= 1022 ? OverflowPrecisionBits : 56;

                // Bound |δᵀc|² by (δᵀAδ)(cᵀA⁻¹c). For cross-covariances
                // the second factor is bounded by the second query's prior.
                negligiblePower = 2 * (power - precisionBits) - normPower;
            }

            for (var i = 0; i < n; i++)
            {
                solver.Set(i, residual[i]);
            }

            var correction = solver.Solve(negligiblePower, pass, out var shift);
            if (correction is null)
            {
                // Even with an exact solution, a rounded log determinant can
                // put the likelihood on the wrong side of the midpoint.
                if (projection is null && NearOverflowMidpoint(result)
                    && (logNormalization.HasValue || Array.Exists(residual, static term => term.Sign != 0)))
                {
                    return FinishScalar(kernel, training, noise, residual, coefficients, result, weightPower,
                        logNormalization.HasValue, cancellationToken);
                }

                if (logNormalization is double normalization)
                {
                    result.AddProduct(normalization, 1);
                }

                return (result.GetSum(), projection is null && NearOverflowMidpoint(result));
            }

            // Refine w by solving A δ = b - A w with the cached factor.
            entries ??= new ExactProductSum?[Math.Min(n * (n - 1) / 2, 2048)];
            for (var i = 0; i < n; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (value, exponent) = correction.GetComponent(i);
                exponent += shift;

                // A is symmetric. Evaluate the high-precision kernel once for
                // each pair and use the same entry in both rows of A δ.
                var offset = i * (i - 1) / 2;
                for (var j = 0; j < i; j++)
                {
                    var (other, otherExponent) = correction.GetComponent(j);
                    if (value == 0 && other == 0)
                    {
                        continue;
                    }

                    var index = offset + j;
                    var entry = index < entries.Length
                        ? entries[index] ??= kernel.ExactCovariance(training, i, training, j, weightPower)
                        : kernel.ExactCovariance(training, i, training, j, weightPower);
                    var transposed = entry;
                    entry.Multiply(-value, exponent);
                    residual[j].Add(entry);
                    transposed.Multiply(-other, otherExponent + shift);
                    residual[i].Add(transposed);
                }

                if (value == 0)
                {
                    continue;
                }

                var diagonal = kernel.ExactCovariance(training, i, training, i, weightPower);
                diagonal.Multiply(-value, exponent);
                residual[i].Add(diagonal);
                residual[i].AddProduct(-value, noise, exponent);
                if (projection is not null)
                {
                    projection._negativeWeights[i].AddProduct(-value, 1, exponent);
                }
                else
                {
                    var contribution = coefficients[i];
                    contribution.Multiply(value, exponent);
                    result.Add(contribution);
                }
            }
        }
    }

    // Allow two bits for rounding up the exponents in the correction bound.
    private static bool NearOverflowMidpoint(in ExactProductSum result) =>
        result.MagnitudeExponent == 1023
        && DistanceFromOverflowMidpoint(result).MagnitudeExponent <= 1023 - OverflowPrecisionBits + 2;

    private static ExactProductSum DistanceFromOverflowMidpoint(in ExactProductSum result)
    {
        var distance = new ExactProductSum();
        distance.AddMagnitude(result);
        distance.AddProduct(-1, 1, 1024);
        distance.AddProduct(1, 1, 970);
        return distance;
    }

    internal static ExactProductSum[][] TrainingSystem(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        double noise, ReadOnlySpan<ExactProductSum> rightHandSide, int weightPower, CancellationToken cancellationToken,
        List<ExponentialTail>? omitted = null)
    {
        var n = rightHandSide.Length;
        var rows = new ExactProductSum[n][];
        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[i] = new ExactProductSum[n - i + 1];
            for (var j = i; j < n; j++)
            {
                row[j - i] = kernel.ExactCovariance(training, j, training, i, weightPower, omitted);
            }

            row[0].AddProduct(noise, 1);
            row[^1] = rightHandSide[i];
        }

        return rows;
    }

    // Resolve a possible tie by adding cᵀA⁻¹r as a single fraction, with
    // the same kernel terms used to form the final residual r.
    private static (double Value, bool Near) FinishScalar(Kernel kernel, in ReadOnlyTensorSpan<double> training,
        double noise, ReadOnlySpan<ExactProductSum> residual, ReadOnlySpan<ExactProductSum> coefficients,
        ExactProductSum result, int weightPower, bool likelihood, CancellationToken cancellationToken)
    {
        var n = residual.Length;
        var rows = TrainingSystem(kernel, training, noise, residual, weightPower, cancellationToken);
        var denominator = ExactPositiveDefiniteSolve.Solve(rows, cancellationToken);
        result.Multiply(denominator);
        for (var i = 0; i < n; i++)
        {
            var term = rows[i][^1];
            term.Multiply(coefficients[i]);
            result.Add(term);
        }

        if (likelihood)
        {
            return (LikelihoodBoundary.Round(n, result, denominator), false);
        }

        // This solve was requested only within the overflow window. A
        // discarded correlation can still reverse either rounding direction.
        return (result.GetSum(denominator), true);
    }

    // k(x,z) - w_xᵀ b_z - (b_x - A w_x)ᵀ w_z is the inner product of the
    // remaining features. Projection errors enter only through their product.
    internal ExactProductSum InnerProduct(ExactProductSum prior, KernelProjection other)
    {
        for (var i = 0; i < _cross.Length; i++)
        {
            var term = _negativeWeights[i];
            term.Multiply(other._cross[i]);
            prior.Add(term);
            term = _residual[i];
            term.Multiply(other._negativeWeights[i]);
            prior.Add(term);
        }

        return prior;
    }
}
