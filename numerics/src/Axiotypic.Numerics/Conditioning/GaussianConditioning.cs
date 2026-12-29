// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.GaussianConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

/// <summary>Updates the mean and covariance of a Gaussian vector after an observation that depends on it.</summary>
/// <remarks>
/// <para>
/// There are two ways to say how the vector x and the observation y are related. For y = Hx + b + e, with an
/// independent Gaussian error e, use <see cref="Linear"/>. If the vector and the observation already have a joint
/// covariance, use <see cref="Joint"/>. When both describe the same relation, they agree. If the error variance is tiny
/// beside the variance that x gives to y, prefer <see cref="Linear"/>. Adding the two can round the error away, and
/// <see cref="Joint"/> cannot recover it.
/// </para>
/// <para>
/// The covariance afterward does not depend on the values observed. <see cref="LinearCovariance"/> and
/// <see cref="JointCovariance"/> calculate it from the covariances alone, for example to choose what to measure.
/// </para>
/// <para>
/// Each method reads its inputs during the call and keeps no reference to them. No method adjusts an input to make the
/// calculation succeed. The intermediate sums are exact, so the cost rises steeply with the length of the observation.
/// If the errors of many entries are independent, condition on a few at a time and add the log densities.
/// </para>
/// </remarks>
public static partial class GaussianConditioning
{
    /// <summary>Conditions a Gaussian vector x on an observation y = Hx + b + e.</summary>
    /// <param name="mean">The mean of x before the observation, of length n.</param>
    /// <param name="covariance">The n by n covariance of x before the observation. It can be singular.</param>
    /// <param name="design">The matrix H, with a row for each of the d entries of y and a column for each entry of x.</param>
    /// <param name="offset">The known vector b, of length d. Use zeros if there is none.</param>
    /// <param name="errorCovariance">
    /// The d by d covariance of e, which has mean zero and is independent of x. It can be singular, and zero for an exact
    /// observation.
    /// </param>
    /// <param name="observation">The observed y, of length d.</param>
    /// <returns>The mean and covariance of x given y, or the reason why there are none.</returns>
    /// <remarks>
    /// Both triangles of a covariance are read and must agree exactly. If they can differ by rounding, copy one over the
    /// other first.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">
    /// An input is empty, has the wrong shape or has an entry that is not finite, or a covariance is not symmetric.
    /// </exception>
    public static GaussianConditioningResult Linear(ReadOnlySpan<double> mean, in MatrixView covariance,
        in MatrixView design, ReadOnlySpan<double> offset, in MatrixView errorCovariance, ReadOnlySpan<double> observation)
    {
        var (n, d) = CheckLinear(covariance, design, errorCovariance);
        CheckVector(mean, n);
        CheckVector(offset, d);
        CheckVector(observation, d);
        return Observe(mean, covariance, design, offset, errorCovariance, observation, linear: true);
    }

    /// <summary>Conditions a Gaussian vector x on an observation y that has a joint Gaussian distribution with it.</summary>
    /// <param name="mean">The mean of x before the observation, of length n.</param>
    /// <param name="covariance">The n by n covariance of x before the observation. It can be singular.</param>
    /// <param name="crossCovariance">
    /// The covariance of x with y, with a row for each entry of x and a column for each of the d entries of y.
    /// </param>
    /// <param name="observationMean">The mean of y before it is seen, of length d.</param>
    /// <param name="observationCovariance">
    /// The d by d covariance of y before it is seen, including any measurement error. It must be positive definite.
    /// </param>
    /// <param name="observation">The observed y, of length d.</param>
    /// <returns>The mean and covariance of x given y, or the reason why there are none.</returns>
    /// <remarks>
    /// The covariance of x and y together must be possible. It is not enough that each block is, or that each variance
    /// of the result is positive. Both triangles of a covariance are read and must agree exactly.
    /// </remarks>
    /// <inheritdoc cref="Linear" path="/exception"/>
    public static GaussianConditioningResult Joint(ReadOnlySpan<double> mean, in MatrixView covariance,
        in MatrixView crossCovariance, ReadOnlySpan<double> observationMean, in MatrixView observationCovariance,
        ReadOnlySpan<double> observation)
    {
        var (n, d) = CheckJoint(covariance, crossCovariance, observationCovariance);
        CheckVector(mean, n);
        CheckVector(observationMean, d);
        CheckVector(observation, d);
        return Observe(mean, covariance, crossCovariance, observationMean, observationCovariance, observation,
            linear: false);
    }

    /// <summary>
    /// Calculates the covariance that a Gaussian vector x will have after an observation y = Hx + b + e, before y is seen.
    /// </summary>
    /// <inheritdoc cref="Linear" path="/param[@name='covariance']"/>
    /// <inheritdoc cref="Linear" path="/param[@name='design']"/>
    /// <inheritdoc cref="Linear" path="/param[@name='errorCovariance']"/>
    /// <returns>The covariance that <see cref="Linear"/> gives for any y, or the reason why there is none.</returns>
    /// <inheritdoc cref="Linear" path="/remarks"/>
    /// <inheritdoc cref="Linear" path="/exception"/>
    public static GaussianCovarianceResult LinearCovariance(in MatrixView covariance, in MatrixView design,
        in MatrixView errorCovariance)
    {
        _ = CheckLinear(covariance, design, errorCovariance);
        return Covariance(covariance, design, errorCovariance, linear: true);
    }

    /// <summary>
    /// Calculates the covariance that a Gaussian vector x will have after an observation y that has a joint Gaussian
    /// distribution with it, before y is seen.
    /// </summary>
    /// <inheritdoc cref="Joint" path="/param[@name='covariance']"/>
    /// <inheritdoc cref="Joint" path="/param[@name='crossCovariance']"/>
    /// <inheritdoc cref="Joint" path="/param[@name='observationCovariance']"/>
    /// <returns>The covariance that <see cref="Joint"/> gives for any y, or the reason why there is none.</returns>
    /// <inheritdoc cref="Joint" path="/remarks"/>
    /// <inheritdoc cref="Linear" path="/exception"/>
    public static GaussianCovarianceResult JointCovariance(in MatrixView covariance, in MatrixView crossCovariance,
        in MatrixView observationCovariance)
    {
        _ = CheckJoint(covariance, crossCovariance, observationCovariance);
        return Covariance(covariance, crossCovariance, observationCovariance, linear: false);
    }

    private sealed record Conditional(InnovationFactor Factor, ExactProductSum[][] Weights,
        NumericMatrix<double> Covariance);

    // Stops before it calculates a residual or a log determinant.
    private static GaussianCovarianceResult Covariance(in MatrixView prior, in MatrixView relation,
        in MatrixView variance, bool linear)
    {
        var (status, conditional) = Prepare(prior, relation, variance, linear);
        return new GaussianCovarianceResult(status, conditional?.Covariance ?? default);
    }

    private static GaussianConditioningResult Observe(ReadOnlySpan<double> mean, in MatrixView prior, in MatrixView relation,
        ReadOnlySpan<double> location, in MatrixView variance, ReadOnlySpan<double> observation, bool linear)
    {
        var (status, conditional) = Prepare(prior, relation, variance, linear);
        if (conditional is null)
        {
            return new GaussianConditioningResult(status);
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
            return new GaussianConditioningResult(Status.LossOfPrecision);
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
            return new GaussianConditioningResult(Status.LossOfPrecision);
        }

        return new GaussianConditioningResult(residual, posteriorMean, conditional.Covariance, density);
    }

    private static (Status, Conditional?) Prepare(in MatrixView prior, in MatrixView relation, in MatrixView variance,
        bool linear)
    {
        var status = linear ? CheckCovariance(prior) : CheckJointCovariance(prior, relation, variance);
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
