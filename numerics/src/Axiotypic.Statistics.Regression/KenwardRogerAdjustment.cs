// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

// The method of Kenward and Roger (1997), https://doi.org/10.2307/2533558, for linear covariance components. The code
// follows appendix A.1 of Halekoh and Højsgaard (2014), https://doi.org/10.18637/jss.v059.i09, and section 2 of
// Alnosaier and Birkes (2026), https://ph02.tci-thaijo.org/index.php/thaistat/article/view/264632.
public sealed partial class KenwardRogerInference
{
    private readonly MixedModelFit _fit;
    private readonly KenwardRogerSummary _summary;
    private readonly CoefficientFactor _adjusted;

    internal KenwardRogerInference(MixedModelFit fit, KenwardRogerSummary summary) =>
        (_fit, _summary, _adjusted) = (fit, summary, new CoefficientFactor(fit.Coefficients, summary.AdjustedFactor));

    internal static string Describe(SmallSampleProblem problem) => problem switch
    {
        // Only a file from version 0.24.0 or earlier gives this.
        SmallSampleProblem.Singular => "The version of the library that saved this file had no Kenward-Roger adjustment for a " +
            "singular fit. Fit the model again.",
        SmallSampleProblem.LostDigits => RegressionFit.LostDigits,
        _ => "The REML variance components are not identifiable.",
    };

    /// <summary>Whether the calculation needs a matrix with more elements than an array can have.</summary>
    internal static bool IsTooLarge(MixedModelFit fit) =>
        IsTooLarge(new MixedDesign(fit.Specification, fit.Factorization), fit.Rank);

    private static bool IsTooLarge(MixedDesign design, int rank)
    {
        long effects = design.Dimension;
        return effects * Math.Max(effects, rank) > Array.MaxLength;
    }

    internal static SmallSampleOutcome<KenwardRogerSummary> Evaluate(MixedModelFit fit)
    {
        if (fit.LosesDigits())
        {
            return new(SmallSampleProblem.LostDigits);
        }

        // At a singular covariance, as at any other, take the derivatives for every component. pbkrtest does the same.
        // Halekoh and Højsgaard (2014), section 7, have no clear answer for this case.
        var design = new MixedDesign(fit.Specification, fit.Factorization);
        if (IsTooLarge(design, fit.Rank))
        {
            // This needs no SmallSampleProblem for a saved file, because Save refuses such a fit first.
            throw new InvalidOperationException("The Kenward-Roger adjustment needs a matrix with more elements than " +
                "an array can have. It works for at most 46,340 group effects.");
        }

        design.Update(fit.Factors);
        var (a, h) = fit.IsSingular ? design.ProjectSingularGroups(fit.Factors) : design.ProjectGroups();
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

        // The check in InvertInformation scales the information first, which hides that an entry can be only rounding.
        if (!(WeightError(correction, d, components, weights) <= 0.01))
        {
            return new(SmallSampleProblem.Unidentified);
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
                PinnedPrimitives.MultiplyAdd<double>(h.AsSpan(c * p, p), correction[r * d + c], row, row);
            }

            for (var j = 0; j < p; j++)
            {
                var destination = middle.AsSpan(j * p, p);
                PinnedPrimitives.MultiplyAdd<double>(row, 2 * h[r * p + j], destination, destination);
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
                PinnedPrimitives.MultiplyAdd<double>(lower.AsSpan(k * p, k + 1), root[i * p + k], destination, destination);
            }
        }

        return new(new KenwardRogerSummary(p, components.Length, CoefficientFactor.GetCovariance(factor, p), factor, derivatives, weights));
    }

    // The information of a combination E of the components is tr(A E A E) / 2, so an error in A changes it by up to that error times
    // tr(E A E). The trace of C is at least the ratio of the two for every E, so it is how far the weights magnify an error in A.
    // The entries of A come from a subtraction from at most about 1, so the error is about 1e-16 however little is left. Allow for 1e-15.
    // Return the relative error that the weights, and so the adjusted covariance and the degrees of freedom, can then have.
    //
    // If nothing is left of a component, the trace of C has only rounding errors for it, and they can cancel. Add what an error of
    // 1e-15 in A contributes to the trace.
    private static double WeightError(double[] correction, int d, (int Row, int Column)[][] components, double[] weights)
    {
        const double error = 1e-15;
        var trace = 0.0;
        for (var r = 0; r < d; r++)
        {
            trace += correction[r * d + r];
        }

        var rounding = 0.0;
        for (var i = 0; i < components.Length; i++)
        {
            rounding += weights[i * (components.Length + 1) + i] * components[i].Length;
        }

        return error * (Math.Abs(trace) + error * rounding);
    }

    private static void AddOuterProduct(Span<double> matrix, double[] h, int p, int r, int c)
    {
        for (var j = 0; j < p; j++)
        {
            var destination = matrix.Slice(j * p, p);
            PinnedPrimitives.MultiplyAdd<double>(h.AsSpan(c * p, p), h[r * p + j], destination, destination);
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
