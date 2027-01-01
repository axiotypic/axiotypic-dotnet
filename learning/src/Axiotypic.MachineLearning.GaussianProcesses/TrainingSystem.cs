// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// Keeps the training rows in pivot order and the rounded Cholesky factor of their response
// covariance A. To refine a solution, reconstruct entries of A at higher precision from the kernel
// and the noise variance. This avoids retaining a second dense matrix from the fit.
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

    // At identical inputs, contrasts between responses see only the fixed noise variance. Both K and its derivative
    // annihilate those contrasts, so replacing each response by its group mean leaves the slope unchanged. Do this
    // before solving, since even two doubles per weight can lose the sum of large opposing weights.
    internal AveragedResponses? AverageRepeatedResponses(ReadOnlySpan<double> targets)
    {
        if (NoiseVariance == 0)
        {
            // A noiseless fit with repeated rows would have failed the rank check.
            return null;
        }

        var indices = Enumerable.Range(0, Order).ToArray();
        Array.Sort(indices, (i, j) => Row(i).SequenceCompareTo(Row(j)));
        AveragedResponses? averaged = null;
        for (var start = 0; start < indices.Length;)
        {
            var end = start + 1;
            while (end < indices.Length && Row(indices[start]).SequenceEqual(Row(indices[end])))
            {
                end++;
            }

            if (end - start > 1)
            {
                averaged ??= new AveragedResponses(targets);
                var group = indices.AsSpan(start, end - start);
                var sum = new ExactProductSum();
                foreach (var i in group)
                {
                    sum.AddProduct(targets[i], 1);
                }

                // A mean halfway between doubles can differ from the other sites only in its remainder.
                // Keep the remainder's scale separate until the refined solve scales the responses.
                var mean = sum.GetSum(group.Length);
                sum.AddProduct(-mean, group.Length);
                var remainder = sum.GetNormalizedSum(group.Length);
                foreach (var i in group)
                {
                    averaged.Values[i] = mean;
                    averaged.Remainders[i] = remainder;
                }
            }

            start = end;
        }

        return averaged;
    }

    internal sealed class AveragedResponses(ReadOnlySpan<double> targets)
    {
        internal double[] Values { get; } = targets.ToArray();

        internal (double Value, int Exponent)[] Remainders { get; } = new (double, int)[targets.Length];
    }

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

    // The derivative of the log marginal likelihood with respect to log(ℓ), for the length scale ℓ of a kernel that is
    // the only part of A to depend on it. With α = A⁻¹y and D the derivative of A, it is ½(αᵀDα − tr(A⁻¹D)). See
    // equation 5.9 in https://gaussianprocess.org/gpml/chapters/RW5.pdf. D is symmetric with a zero diagonal, so the sum
    // over the pairs below it needs no half. The inverse comes from the factor of the fit. The matrix is scratch. The
    // result is not finite if A⁻¹ leaves the range of a double, which it can do although every pivot of A is normal. It is
    // not a number if the responses are so large that a derivative below that range could matter.
    internal double LogLengthScaleDerivative(DistanceKernel kernel, ScaledLinearSolution weights, Span<double> matrix,
        CancellationToken cancellationToken)
    {
        // A small variance could take D below the range of a double although α makes up for it. Divide D by a power of two
        // that leaves the variance in [1, 4), and multiply α by its root and A⁻¹ by the power. In an ordinary fit no product
        // rounds differently.
        var halfPower = Math.ILogB(kernel.Maximum) >> 1;
        var alpha = new double[Order];
        for (var i = 0; i < alpha.Length; i++)
        {
            var (value, exponent) = weights.GetComponent(i);
            alpha[i] = Math.ScaleB(value, exponent + halfPower);
        }

        // The factor used the original covariances. A pair of unscaled weights below 2^450 each can lift an
        // underflow error of 2^-1074 to at most 2^-174. The exponential derivative also needs the square root
        // of a squared distance. Even 2^31 lost squares change that root by less than 2^-521. Bound the scaled
        // weights by 2^180 so this error stays below 2^-128 after the variance (< 4) and up to 2^31 pairs.
        if (VectorKernels.MaxAbs(alpha) > Math.ScaleB(1, Math.Min(180, 450 + halfPower)))
        {
            return double.NaN;
        }

        double[] inverse;
        try
        {
            inverse = Factor.CopyInverse();
        }
        catch (OverflowException)
        {
            return double.NaN;
        }

        cancellationToken.ThrowIfCancellationRequested();
        kernel.WithVariance(Math.ScaleB(kernel.Maximum, -2 * halfPower)).LogLengthScaleDerivatives(Rows, matrix);
        var scale = Math.ScaleB(1, 2 * halfPower);
        double quadratic = 0;
        double trace = 0;
        for (var i = 1; i < alpha.Length; i++)
        {
            var derivatives = matrix.Slice(i * Order, i);
            quadratic += alpha[i] * PinnedPrimitives.Dot<double>(derivatives, alpha.AsSpan(0, i));
            var entries = inverse.AsSpan(i * Order, i);
            PinnedPrimitives.Multiply<double>(entries, scale, entries);
            trace += PinnedPrimitives.Dot<double>(derivatives, entries);
        }

        return quadratic - trace;
    }

    // Refine the mean bᵀA⁻¹y by solving Aw = b for the query weights and accumulating wᵀy.
    // targetNormPower estimates the binary scale of yᵀA⁻¹y from half the quadratic used in the log density.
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

    // Solve Aw = b starting with w = 0 and remainder b. Accumulate sum + factor × wᵀy as w improves.
    // normPower gives the binary scale of factor² × yᵀA⁻¹y for the stopping test.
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
