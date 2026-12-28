// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

// Kenward & Roger (1997), Small Sample Inference for Fixed Effects from Restricted
// Maximum Likelihood, Biometrics 53, 983-997. Linear covariance components as in
// Halekoh & Højsgaard (2014), doi:10.18637/jss.v059.i09.
public sealed partial class KenwardRogerInference
{
    private readonly MixedModelFit _fit;
    private readonly KenwardRogerSummary _summary;
    private readonly CoefficientFactor _adjusted;

    internal KenwardRogerInference(MixedModelFit fit, KenwardRogerSummary summary) =>
        (_fit, _summary, _adjusted) = (fit, summary, new CoefficientFactor(fit.Coefficients, summary.AdjustedFactor));

    internal static string Describe(SmallSampleProblem problem) => problem switch
    {
        SmallSampleProblem.Singular => "Kenward-Roger inference requires an interior covariance estimate.",
        SmallSampleProblem.LostDigits => RegressionFit.LostDigits,
        _ => "The REML variance components are not identifiable.",
    };

    /// <summary>Whether the calculation needs a matrix with more elements than an array can have.</summary>
    internal static bool IsTooLarge(MixedModelFit fit)
    {
        if (fit.IsSingular)
        {
            return false;
        }

        long effects = new MixedDesign(fit.Specification, fit.Factorization).Dimension;
        return effects * Math.Max(effects, fit.Rank) > Array.MaxLength;
    }

    internal static SmallSampleOutcome<KenwardRogerSummary> Evaluate(MixedModelFit fit)
    {
        if (fit.IsSingular)
        {
            return new(SmallSampleProblem.Singular);
        }

        if (fit.LosesDigits())
        {
            return new(SmallSampleProblem.LostDigits);
        }

        var design = new MixedDesign(fit.Specification, fit.Factorization);
        design.Update(fit.Factors);
        var (a, h) = design.ProjectGroups();
        var components = design.CovarianceComponents();
        var d = design.Dimension;
        var p = fit.Rank;
        var s = components.Length + 1;

        // Take the fitted marginal covariance V itself as the last direction,
        // in place of the residual identity. This is a fixed change of basis at
        // the fit. P V P = P for the REML projection, and P X = 0, so this
        // direction enters the information and derivatives but adds no bias term.
        //
        // The covariance of the coefficients is Phi = B B'. Keep each derivative as
        // the middle matrix M of B M B'. For V itself that is the identity. The rows
        // of B can cancel in a contrast, so the products with B come last.
        var information = new double[checked(s * s)];
        information[^1] = 0.5 * (fit.ObservationCount - p);
        var derivatives = new double[checked(components.Length * p * p)];
        for (var i = 0; i < components.Length; i++)
        {
            var derivative = derivatives.AsSpan(i * p * p, p * p);
            var trace = 0.0;
            foreach (var (r, c) in components[i])
            {
                trace += a[r * d + c];
                AddOuterProduct(derivative, h, p, r, c);
            }

            information[i * s + s - 1] = information[(s - 1) * s + i] = 0.5 * trace;
            for (var j = 0; j <= i; j++)
            {
                // Expected information = tr(A E_i A E_j) / 2.
                var product = 0.0;
                foreach (var (r, c) in components[i])
                {
                    foreach (var (u, v) in components[j])
                    {
                        product += a[c * d + u] * a[v * d + r];
                    }
                }

                information[i * s + j] = information[j * s + i] = 0.5 * product;
            }
        }

        if (HasOnlyRounding(components, information, s))
        {
            return new(SmallSampleProblem.Unidentified);
        }

        if (InvertInformation(information, s) is not { } weights)
        {
            return new(SmallSampleProblem.Unidentified);
        }

        // Phi_A = B (I + 2 H' C H) B' for C = sum_ij W_ij E_i A E_j and the components E_i.
        var correction = new double[a.Length];
        for (var i = 0; i < components.Length; i++)
        {
            for (var j = 0; j < components.Length; j++)
            {
                var weight = weights[i * s + j];
                foreach (var (r, c) in components[i])
                {
                    foreach (var (u, v) in components[j])
                    {
                        correction[r * d + v] += weight * a[c * d + u];
                    }
                }
            }
        }

        var middle = new double[checked(p * p)];
        for (var j = 0; j < p; j++)
        {
            middle[j * p + j] = 1;
        }

        var row = new double[p];
        for (var r = 0; r < d; r++)
        {
            Array.Clear(row);
            for (var c = 0; c < d; c++)
            {
                TensorPrimitives.MultiplyAdd<double>(h.AsSpan(c * p, p), correction[r * d + c], row, row);
            }

            for (var j = 0; j < p; j++)
            {
                var destination = middle.AsSpan(j * p, p);
                TensorPrimitives.MultiplyAdd<double>(row, 2 * h[r * p + j], destination, destination);
            }
        }

        // With the Cholesky factor K of the middle matrix, B K is a factor of Phi_A. The adjustment only adds to the
        // identity, so the matrix has a factor unless the components are so poorly identified that rounding decides.
        Symmetrize(middle, p);
        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(middle, [p, p]), out var factorization))
        {
            return new(SmallSampleProblem.Unidentified);
        }

        var lower = factorization.CopyL();
        var root = fit.CovarianceFactor.Span;
        var factor = new double[middle.Length];
        for (var i = 0; i < p; i++)
        {
            for (var k = 0; k < p; k++)
            {
                var destination = factor.AsSpan(i * p, k + 1);
                TensorPrimitives.MultiplyAdd<double>(lower.AsSpan(k * p, k + 1), root[i * p + k], destination, destination);
            }
        }

        return new(new KenwardRogerSummary(p, components.Length, CoefficientFactor.GetCovariance(factor, p), factor, derivatives, weights));
    }

    // The entries of A come from a subtraction from 1, so each has an absolute error of about 1e-16. If the data say nothing about a
    // variance, only that error is left in its trace. InvertInformation cannot tell, because it scales the diagonal to 1. The limit
    // is 1e-10 for each group. Fits of ordinary designs with a variance close to zero left 3e-8 or more for each group.
    //
    // The information of a covariance is zero if its two columns are free in different groups, although each variance then has
    // information. The error in an entry of one column is multiplied by an entry of the other, so the limit is for their sum.
    private static bool HasOnlyRounding((int Row, int Column)[][] components, double[] information, int s)
    {
        for (var i = 0; i < components.Length; i++)
        {
            var (row, column) = components[i][0];
            var left = row == column ? Trace(row) : information[i * s + i];
            var whole = row == column ? components[i].Length : Trace(row) + Trace(column);
            if (!(left > 1e-10 * whole))
            {
                return true;
            }
        }

        return false;

        // The trace of A over the groups for the variance of a column. The last column of the information has half of it.
        double Trace(int column)
        {
            var i = Array.FindIndex(components, component => component[0] == (column, column));
            return 2 * information[i * s + s - 1];
        }
    }

    private static void AddOuterProduct(Span<double> matrix, double[] h, int p, int r, int c)
    {
        for (var j = 0; j < p; j++)
        {
            var destination = matrix.Slice(j * p, p);
            TensorPrimitives.MultiplyAdd<double>(h.AsSpan(c * p, p), h[r * p + j], destination, destination);
        }
    }

    private static void Symmetrize(double[] matrix, int n)
    {
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var value = 0.5 * matrix[i * n + j] + 0.5 * matrix[j * n + i];
                matrix[i * n + j] = matrix[j * n + i] = value;
            }
        }
    }

    // Returns null if the components cannot be told apart.
    private static double[]? InvertInformation(double[] information, int n)
    {
        // Check identification independently of the units of the components.
        var scales = new double[n];
        for (var i = 0; i < n; i++)
        {
            scales[i] = Math.Sqrt(information[i * n + i]);
            if (!(scales[i] > 0) || !double.IsFinite(scales[i]))
            {
                return null;
            }

            for (var j = 0; j <= i; j++)
            {
                var entry = information[i * n + j] / scales[i] / scales[j];
                information[i * n + j] = information[j * n + i] = entry;
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(information, [n, n]);
        var values = SymmetricEigenDecomposition.ComputeEigenvalues(matrix);
        if (!(values[0] > 1e-10 * values[^1]))
        {
            return null;
        }

        var inverse = CholeskyFactorization.Create(matrix).CopyInverse();
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                inverse[i * n + j] = inverse[j * n + i] = inverse[i * n + j] / scales[i] / scales[j];
            }
        }

        return inverse;
    }
}

/// <summary>The matrices that give every Kenward-Roger test. None grows with the rows or groups.</summary>
/// <param name="Rank">The number of population coefficients, p.</param>
/// <param name="Components">The number of variance parameters of the groups, s.</param>
/// <param name="Adjusted">The adjusted covariance of the coefficients, p by p.</param>
/// <param name="AdjustedFactor">A matrix F for which F Fᵀ is the adjusted covariance, p by p.</param>
/// <param name="Derivatives">A matrix M for each parameter, s matrices of p by p. The derivative of the covariance is
/// B M Bᵀ for the factor B of the covariance. For the scale of all variances M is the identity, which is left out.</param>
/// <param name="Weights">The inverse of the expected information, s + 1 by s + 1.</param>
internal sealed record KenwardRogerSummary(int Rank, int Components, ReadOnlyMemory<double> Adjusted,
    ReadOnlyMemory<double> AdjustedFactor, ReadOnlyMemory<double> Derivatives, ReadOnlyMemory<double> Weights);
