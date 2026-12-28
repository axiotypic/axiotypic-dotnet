// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.ConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

internal enum ConditioningStatus
{
    InvalidInput,
    InvalidCovariance,
    SingularInnovation,
    LossOfPrecision,
    Success,
}

// All arrays and the covariance storage belong to the caller. No result aliases an input.
internal sealed record GaussianUpdate(double[] Residual, double[] Mean, NumericMatrix<double> Covariance,
    double LogDensity);

/// <summary>One finite Gaussian conditional.</summary>
/// <remarks>
/// The design has one row per observation. The cross block has one row per state coordinate.
/// See docs/bayesian-compendium-plan.md for the two covariance identities and input checks.
/// </remarks>
internal static partial class GaussianConditioning
{
    internal static (Status Status, GaussianUpdate? Update) Linear(ReadOnlySpan<double> mean, in MatrixView prior,
        in MatrixView design, ReadOnlySpan<double> offset, in MatrixView noise, ReadOnlySpan<double> observation) =>
        Observe(mean, prior, design, offset, noise, observation, linear: true);

    internal static (Status Status, GaussianUpdate? Update) Joint(ReadOnlySpan<double> mean, in MatrixView prior,
        in MatrixView cross, ReadOnlySpan<double> observationMean, in MatrixView innovation, ReadOnlySpan<double> observation) =>
        Observe(mean, prior, cross, observationMean, innovation, observation, linear: false);

    // The two covariance-only paths stop before computing a residual or a log determinant.
    internal static (Status Status, NumericMatrix<double> Covariance) LinearCovariance(in MatrixView prior,
        in MatrixView design, in MatrixView noise) => Covariance(prior, design, noise, linear: true);

    internal static (Status Status, NumericMatrix<double> Covariance) JointCovariance(in MatrixView prior,
        in MatrixView cross, in MatrixView innovation) => Covariance(prior, cross, innovation, linear: false);

    private sealed record Conditional(InnovationFactor Factor, ExactProductSum[][] Weights,
        NumericMatrix<double> Covariance);

    private static (Status, NumericMatrix<double>) Covariance(in MatrixView prior, in MatrixView relation,
        in MatrixView variance, bool linear)
    {
        var (status, conditional) = Prepare(prior, relation, variance, linear);
        return (status, conditional?.Covariance ?? default);
    }

    private static (Status, GaussianUpdate?) Observe(ReadOnlySpan<double> mean, in MatrixView prior, in MatrixView relation,
        ReadOnlySpan<double> location, in MatrixView variance, ReadOnlySpan<double> observation, bool linear)
    {
        if (prior.Rank != 2 || variance.Rank != 2 || mean.Length != prior.Lengths[0]
            || observation.Length != variance.Lengths[0] || location.Length != observation.Length
            || !VectorKernels.AllFinite(mean) || !VectorKernels.AllFinite(location)
            || !VectorKernels.AllFinite(observation))
        {
            return (Status.InvalidInput, null);
        }

        var (status, conditional) = Prepare(prior, relation, variance, linear);
        if (conditional is null)
        {
            return (status, null);
        }

        // The published residual can round away a small reading that survives in m + Kv.
        // Keep the products and sums unrounded through the mean update.
        var residual = new double[observation.Length];
        var differences = new ExactProductSum[residual.Length];
        for (var i = 0; i < residual.Length; i++)
        {
            ref var value = ref differences[i];
            value.AddProduct(observation[i], 1);
            value.AddProduct(-location[i], 1);
            if (linear)
            {
                for (var j = 0; j < mean.Length; j++)
                {
                    value.AddProduct(-relation[i, j], mean[j]);
                }
            }

            residual[i] = value.GetSum();
        }

        if (!VectorKernels.AllFinite(residual))
        {
            return (Status.LossOfPrecision, null);
        }

        var posteriorMean = new double[mean.Length];
        for (var i = 0; i < mean.Length; i++)
        {
            var sum = conditional.Factor.Determinant;
            sum.Multiply(mean[i]);
            for (var j = 0; j < differences.Length; j++)
            {
                var term = differences[j];
                term.Multiply(conditional.Weights[i][j]);
                sum.Add(term);
            }

            posteriorMean[i] = sum.GetSum(conditional.Factor.Determinant);
        }

        var density = conditional.Factor.LogDensity(differences);
        if (!double.IsFinite(density) || !VectorKernels.AllFinite(posteriorMean))
        {
            return (Status.LossOfPrecision, null);
        }

        return (Status.Success, new GaussianUpdate(residual, posteriorMean, conditional.Covariance, density));
    }

    private static (Status, Conditional?) Prepare(in MatrixView prior, in MatrixView relation, in MatrixView variance,
        bool linear)
    {
        if (!ValidShapes(prior, relation, variance, linear) || !ValidEntries(prior, symmetric: true)
            || !ValidEntries(variance, symmetric: true) || !ValidEntries(relation, symmetric: false))
        {
            return (Status.InvalidInput, null);
        }

        var status = linear ? CheckCovariance(prior) : CheckJoint(prior, relation, variance);
        if (linear && status == Status.Success)
        {
            status = CheckCovariance(variance);
        }

        if (status != Status.Success)
        {
            return (status, null);
        }

        var cross = CrossCovariance(prior, relation, linear);
        var factor = FormInnovation(cross, relation, variance, linear);
        status = factor.Factor();
        if (status != Status.Success)
        {
            return (status, null);
        }

        // K = W / det(S). Carry W through the state update and covariance calculations.
        var weights = cross;
        foreach (var row in weights)
        {
            factor.Solve(row);
        }

        var posterior = linear
            ? Joseph(prior, relation, variance, weights, factor.Determinant)
            : Schur(prior, relation, weights, factor.Determinant);
        if (!Finite(posterior) || CheckCovariance(posterior.AsTensorSpan()) != Status.Success)
        {
            return (Status.LossOfPrecision, null);
        }

        return (Status.Success, new Conditional(factor, weights, posterior));
    }

    // Do not round PHᵀ before forming HPHᵀ. Even a rank-one prior can cancel large design coefficients.
    private static ExactProductSum[][] CrossCovariance(in MatrixView prior, in MatrixView relation, bool linear)
    {
        var n = (int)prior.Lengths[0];
        var d = (int)relation.Lengths[linear ? 0 : 1];
        var cross = new ExactProductSum[n][];
        for (var i = 0; i < n; i++)
        {
            var row = cross[i] = new ExactProductSum[d];
            for (var j = 0; j < d; j++)
            {
                if (linear)
                {
                    for (var k = 0; k < n; k++)
                    {
                        row[j].AddProduct(prior[i, k], relation[j, k]);
                    }
                }
                else
                {
                    row[j].AddProduct(relation[i, j], 1);
                }
            }
        }

        return cross;
    }

    private static InnovationFactor FormInnovation(ExactProductSum[][] cross, in MatrixView relation,
        in MatrixView variance, bool linear)
    {
        var d = (int)variance.Lengths[0];
        var rows = new ExactProductSum[d][];
        for (var i = 0; i < d; i++)
        {
            var row = rows[i] = new ExactProductSum[i + 1];
            for (var j = 0; j <= i; j++)
            {
                row[j].AddProduct(variance[i, j], 1);
                if (linear)
                {
                    for (var k = 0; k < cross.Length; k++)
                    {
                        var term = cross[k][j];
                        term.Multiply(relation[i, k]);
                        row[j].Add(term);
                    }
                }
            }
        }

        return new InnovationFactor(rows);
    }

    private static NumericMatrix<double> Schur(in MatrixView prior, in MatrixView cross,
        ExactProductSum[][] weights, in ExactProductSum determinant)
    {
        var n = weights.Length;
        var result = new NumericMatrix<double>(n, n);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = determinant;
                sum.Multiply(prior[i, j]);
                for (var k = 0; k < weights[i].Length; k++)
                {
                    var product = weights[i][k];
                    product.Multiply(-cross[j, k]);
                    sum.Add(product);
                }

                result[i, j] = result[j, i] = sum.GetSum(determinant);
            }
        }

        return result;
    }

    // For D = det(S), W = DK and A = DI − WH, the Joseph numerator is APAᵀ + WRWᵀ.
    // Keep R separate and round only after dividing by D², even for noiseless constraints.
    private static NumericMatrix<double> Joseph(in MatrixView prior, in MatrixView design, in MatrixView noise,
        ExactProductSum[][] weights, in ExactProductSum determinant)
    {
        var n = weights.Length;
        var remaining = new ExactProductSum[n][];
        for (var i = 0; i < n; i++)
        {
            var row = remaining[i] = new ExactProductSum[n];
            row[i] = determinant;
            for (var j = 0; j < n; j++)
            {
                for (var k = 0; k < weights[i].Length; k++)
                {
                    var product = weights[i][k];
                    product.Multiply(-design[k, j]);
                    row[j].Add(product);
                }
            }
        }

        var divisor = determinant;
        divisor.Multiply(determinant);
        var result = new NumericMatrix<double>(n, n);
        var sums = new ExactProductSum[n];
        for (var i = 0; i < n; i++)
        {
            AddCovarianceRow(remaining, prior, i, sums);
            AddCovarianceRow(weights, noise, i, sums);
            for (var j = 0; j <= i; j++)
            {
                result[i, j] = result[j, i] = sums[j].GetSum(divisor);
                sums[j] = default;
            }
        }

        return result;
    }

    // Add the lower triangle of row i of B V Bᵀ, reusing each entry of B V across the row.
    private static void AddCovarianceRow(ExactProductSum[][] transform, in MatrixView covariance, int i,
        ExactProductSum[] sums)
    {
        var row = transform[i];
        for (var k = 0; k < row.Length; k++)
        {
            var entry = new ExactProductSum();
            for (var j = 0; j < row.Length; j++)
            {
                var term = row[j];
                term.Multiply(covariance[j, k]);
                entry.Add(term);
            }

            for (var j = 0; j <= i; j++)
            {
                var term = entry;
                term.Multiply(transform[j][k]);
                sums[j].Add(term);
            }
        }
    }
}
