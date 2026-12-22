// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.GaussianProcesses;

// Under severe cancellation it is more accurate to project out the observed
// directions first, then take the inner product of the remaining features.
internal sealed class AffinePosterior(double[] training, int width, CholeskyFactorization factor,
    double linearVariance, double constantVariance, double noiseVariance)
{
    internal double Covariance(in ReadOnlyTensorSpan<double> queries, int i, int j, ExactProductSum[]?[]? cache)
    {
        if (noiseVariance == 0 && factor.Order == width + (constantVariance == 0 ? 0 : 1))
        {
            // The accepted noiseless design spans the entire feature space.
            return 0;
        }

        var first = Project(queries, i, cache);
        var second = i == j ? first : Project(queries, j, cache);
        return InnerProduct(first, second).GetSum();
    }

    // Include an intercept coordinate and one independent noise coordinate per
    // observation. Apply their variances in the inner product so that no
    // rounded square root of the noise enters the projection.
    private ExactProductSum[] Project(in ReadOnlyTensorSpan<double> queries, int row, ExactProductSum[]?[]? cache)
    {
        if (cache?[row] is { } cached)
        {
            return cached;
        }

        var n = factor.Order;
        var residual = new ExactProductSum[checked(width + 1 + (noiseVariance == 0 ? 0 : n))];
        for (var j = 0; j < width; j++)
        {
            residual[j].AddProduct(queries[row, j], 1);
        }

        if (constantVariance != 0)
        {
            residual[width].AddProduct(1, 1);
        }

        var solver = new ProjectionSolver(factor);

        // In exact arithmetic P = I - Xᵀ(XXᵀ)⁻¹X satisfies P² = P (including
        // intercept and noise coordinates with their respective weights).
        // Reproject to remove round-off along observed directions when the
        // independent part is many orders of magnitude smaller than the input.
        for (var pass = 0; ; pass++)
        {
            var power = InnerProduct(residual, residual).MagnitudeExponent;
            if (power < -1075)
            {
                // Even before further projection the variance rounds to zero.
                Array.Clear(residual);
                break;
            }

            SetRightHandSide(residual, solver);
            var weights = solver.Solve(power - 96, pass, out var shift);
            if (weights is null)
            {
                break;
            }

            SubtractProjection(residual, weights, shift);
        }

        if (cache is not null)
        {
            cache[row] = residual;
        }

        return residual;
    }

    private void SetRightHandSide(ReadOnlySpan<ExactProductSum> residual, ProjectionSolver solver)
    {
        for (var i = 0; i < factor.Order; i++)
        {
            var sum = new ExactProductSum();
            for (var j = 0; j < width; j++)
            {
                var term = residual[j];
                term.Multiply(training[i * width + j]);
                sum.Add(term);
            }

            sum.Multiply(linearVariance);
            var intercept = residual[width];
            intercept.Multiply(constantVariance);
            sum.Add(intercept);
            if (noiseVariance != 0)
            {
                var noise = residual[width + 1 + i];
                noise.Multiply(noiseVariance);
                sum.Add(noise);
            }

            solver.Set(i, sum);
        }
    }

    private void SubtractProjection(ExactProductSum[] residual, ScaledLinearSolution weights, int shift)
    {
        // Every correction must stay in the span of the training rows. Rounding
        // coordinates independently here could add a component perpendicular
        // to that span, which no subsequent solve could remove.
        for (var i = 0; i < factor.Order; i++)
        {
            var (value, exponent) = weights.GetComponent(i);
            if (value == 0)
            {
                continue;
            }

            exponent += shift;
            for (var j = 0; j < width; j++)
            {
                residual[j].AddProduct(-value, training[i * width + j], exponent);
            }

            if (constantVariance != 0)
            {
                residual[width].AddProduct(-value, 1, exponent);
            }

            if (noiseVariance != 0)
            {
                residual[width + 1 + i].AddProduct(-value, 1, exponent);
            }
        }
    }

    private ExactProductSum InnerProduct(ReadOnlySpan<ExactProductSum> a, ReadOnlySpan<ExactProductSum> b)
    {
        var sum = Dot(a[..width], b[..width]);
        sum.Multiply(linearVariance);
        var intercept = a[width];
        intercept.Multiply(b[width]);
        intercept.Multiply(constantVariance);
        sum.Add(intercept);
        if (noiseVariance != 0)
        {
            var noise = Dot(a[(width + 1)..], b[(width + 1)..]);
            noise.Multiply(noiseVariance);
            sum.Add(noise);
        }

        return sum;
    }

    private static ExactProductSum Dot(ReadOnlySpan<ExactProductSum> a, ReadOnlySpan<ExactProductSum> b)
    {
        var sum = new ExactProductSum();
        for (var j = 0; j < a.Length; j++)
        {
            var term = a[j];
            term.Multiply(b[j]);
            sum.Add(term);
        }

        return sum;
    }
}
