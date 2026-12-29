// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// The training rows in factor order, with the covariance matrix A of their responses. A includes the noise. The factor
// of A is rounded. Its solutions are refined with covariances that are accurate to more than a thousand bits.
internal sealed class TrainingSystem(Kernel kernel, double noiseVariance, double[] rows, int featureCount,
    CholeskyFactorization factor)
{
    internal Kernel Kernel { get; } = kernel;

    internal double NoiseVariance { get; } = noiseVariance;

    internal CholeskyFactorization Factor { get; } = factor;

    internal TrainingCovariances Covariances { get; } = new(kernel, rows, factor.Order, featureCount);

    internal int Order => Factor.Order;

    internal ReadOnlyTensorSpan<double> Rows => new(rows, [Order, featureCount]);

    internal ReadOnlySpan<double> Row(int index) => rows.AsSpan(index * featureCount, featureCount);

    // The covariances of a query with every training row.
    internal ExactProductSum[] Cross(in ReadOnlyTensorSpan<double> queries, int row, int weightPower,
        CancellationToken cancellationToken)
    {
        var training = Rows;
        var result = new ExactProductSum[Order];
        for (var i = 0; i < result.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[i] = Kernel.ExactCovariance(queries, row, training, i, weightPower);
        }

        return result;
    }

    // Returns bᵀA⁻¹y for the covariances b of a query, rounded once. The norm yᵀA⁻¹y must be below 2^targetNormPower.
    internal double RefineMean(in ReadOnlyTensorSpan<double> queries, int row, ReadOnlySpan<double> targets,
        int targetNormPower, CancellationToken cancellationToken)
    {
        var smallestPivotPower = int.MaxValue;
        for (var i = 0; i < Order; i++)
        {
            smallestPivotPower = Math.Min(smallestPivotPower, Math.ILogB(Factor.GetLDiagonal(i)));
        }

        // For A w = c, |w_i| ≤ √(cᵀA⁻¹c) / √(A_ii λ_min(C)). The fit checks
        // λ_min(C) ≥ 2^-47 for the correlation matrix C, and √A_ii ≥ L_ii.
        // Allow 25 bits for the eigenvalue and rounding the norm exponents.
        // Errors in A are amplified by both the target and query weights.
        var queryNormPower = Kernel.ExactCovariance(queries, row, queries, row).MagnitudeExponent;
        var weightPower = Math.Max(0, (targetNormPower >> 1) + 25 - smallestPivotPower)
            + Math.Max(0, (queryNormPower >> 1) + 25 - smallestPivotPower);
        var remainder = Cross(queries, row, weightPower, cancellationToken);
        return AddWeightedTargets(default, remainder, Covariances.AtLeast(weightPower), targets,
            1, targetNormPower, cancellationToken);
    }

    // Returns logNormalization - yᵀA⁻¹y / 2, rounded once.
    internal double RefineLogLikelihood(ReadOnlySpan<double> targets, double logNormalization,
        CancellationToken cancellationToken)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(logNormalization, 1);
        var remainder = new ExactProductSum[targets.Length];
        for (var i = 0; i < targets.Length; i++)
        {
            remainder[i].AddProduct(targets[i], 1);
        }

        // Near overflow (y/2)ᵀA⁻¹(y/2) < 2^1024.
        return AddWeightedTargets(sum, remainder, Covariances.AtLeast(0), targets, -0.5, 1024, cancellationToken);
    }

    // Solves A w = b, where the remainder starts at b, and returns the sum plus factor × wᵀy. The squared norm
    // factor² × yᵀA⁻¹y must be below 2^normPower.
    private double AddWeightedTargets(ExactProductSum sum, ExactProductSum[] remainder,
        TrainingCovariances.Table covariances, ReadOnlySpan<double> targets, double factor, int normPower,
        CancellationToken cancellationToken)
    {
        for (var step = 0; ; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The part of the result that is still missing is at most √(rᵀA⁻¹r × factor² × yᵀA⁻¹y).
            var power = Math.Max(-1075, sum.MagnitudeExponent);
            var correction = Correction.Solve(Factor, remainder);
            if (correction.NormPower <= 2 * (power - 56) - normPower)
            {
                return sum.GetSum();
            }

            ThrowIfStalled(step);
            Subtract(remainder, covariances, correction, cancellationToken);
            var change = new ExactProductSum();
            for (var i = 0; i < targets.Length; i++)
            {
                var (value, exponent) = correction[i];
                change.AddProduct(value, targets[i], exponent);
            }

            change.Multiply(factor);
            sum.Add(change);
        }
    }

    internal static void ThrowIfStalled(int step)
    {
        if (step == Correction.MaxSteps)
        {
            throw new InvalidOperationException("The posterior projection did not converge. Rescale the features.");
        }
    }

    // Subtracts A δ from the remainder.
    internal void Subtract(ExactProductSum[] remainder, TrainingCovariances.Table covariances, Correction correction,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < remainder.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (value, exponent) = correction[i];

            // A is symmetric. Use the entry for each pair in both rows of A δ.
            for (var j = 0; j < i; j++)
            {
                var (other, otherExponent) = correction[j];
                if (value == 0 && other == 0)
                {
                    continue;
                }

                // On a cache miss each pair can require more than a thousand bits of precision.
                cancellationToken.ThrowIfCancellationRequested();
                var entry = covariances.Get(i, j);
                var transposed = entry;
                entry.Multiply(-value, exponent);
                remainder[j].Add(entry);
                transposed.Multiply(-other, otherExponent);
                remainder[i].Add(transposed);
            }

            if (value != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var diagonal = covariances.Get(i, i);
                diagonal.AddProduct(NoiseVariance, 1);
                diagonal.Multiply(-value, exponent);
                remainder[i].Add(diagonal);
            }
        }
    }
}
