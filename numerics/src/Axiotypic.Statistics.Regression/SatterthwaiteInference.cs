// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Satterthwaite variance matching for fixed effects, including the multi-row approximation in appendix A of
// Kuznetsova, Brockhoff and Christensen (2017), https://doi.org/10.18637/jss.v082.i13.
//
// Differentiate the likelihood in linear covariance components. Write the marginal covariance
// as V = s² (I + Z L S L'Z'). The components are the distinct entries of S, at S = I, and V
// itself in place of the residual variance. V is linear in them, so a direction that leaves
// V unchanged has zero curvature exactly, and the degrees of freedom do not depend on the
// choice of coordinates at an optimum. Finite differences of the profile score amplify its
// rounding error, which grows with the ratio of the group variance to the residual variance.
internal static class SatterthwaiteInference
{
    // The factor U with U'U = X'V^-1 X at s = 1, the products Q'E_i Q of its orthonormal basis, the scale
    // of each component, the scaled information and the change of each component in a Newton step.
    private sealed record Curvature(double[] Root, double[][] Products, double[] Scales, double[] Information,
        double[] Change);

    /// <summary>What to do about a singular fit, for the error and for the warning in a printed fit.</summary>
    internal const string SingularAdvice = "Use KenwardRoger, which needs a REML fit. Do not remove a group term that belongs " +
        "to the design only because its estimated variance is zero.";

    internal static string Describe(SmallSampleProblem problem) => problem switch
    {
        SmallSampleProblem.Singular => "Satterthwaite's method has no test for a singular fit, where a group variance is near " +
            "zero or group effects are perfectly correlated. " + SingularAdvice,
        SmallSampleProblem.NotInterior => "The fit is not close enough to an interior maximum of the likelihood. " +
            "Refit with a smaller tolerance. If the new fit is singular, use KenwardRoger, which needs a REML fit.",
        SmallSampleProblem.Indefinite => "The observed information is not positive definite.",
        SmallSampleProblem.OutOfRange => "Could not evaluate the Gaussian likelihood at the optimum.",
        SmallSampleProblem.LostDigits => RegressionFit.LostDigits,
        // An identified model also gives this too far from the maximum.
        _ => "The variance parameters are not locally identifiable at the fitted estimates. Remove a redundant group term, " +
            "or refit with a smaller tolerance.",
    };

    internal static SmallSampleOutcome<SatterthwaiteSummary> Evaluate(MixedModelFit fit)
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
        try
        {
            if (Evaluate(fit, design) is not { } curvature)
            {
                return new(SmallSampleProblem.Unidentified);
            }

            // The optimizer bounds the gradient for the factor itself. The relative error that this leaves
            // in a variance grows with the factor, and the observed information is sensitive to it. Move
            // to the stationary point when the error could matter. Stop once rounding keeps the steps
            // from shrinking.
            var factors = fit.Factors.ToArray();
            var length = Length(curvature);
            for (var iteration = 0; iteration < 30 && length > 1e-6; iteration++)
            {
                factors = design.MoveFactors(factors, curvature.Change);
                design.Update(factors);
                if (Evaluate(fit, design) is not { } next)
                {
                    return new(SmallSampleProblem.Unidentified);
                }

                var remaining = Length(next);
                if (!(remaining < length))
                {
                    break;
                }

                (curvature, length) = (next, remaining);
            }

            // Rounding leaves much shorter steps. A long one means that a variance is still falling
            // toward zero, where these moments do not apply, or that the steps did not converge.
            return length <= 0.01 ? new(Summarize(curvature, fit.Rank)) : new(SmallSampleProblem.NotInterior);
        }
        catch (Exception error) when (error is NumericsArgumentException or InvalidOperationException)
        {
            return new(SmallSampleProblem.Indefinite, error);
        }
        catch (OverflowException error)
        {
            return new(SmallSampleProblem.OutOfRange, error);
        }

        static double Length(Curvature curvature) => Math.Abs(TensorPrimitives.MaxMagnitude<double>(curvature.Change.AsSpan()[..^1]));
    }

    // Keep only what the tests read. The products also hold a row and a column for the residual.
    private static SatterthwaiteSummary Summarize(Curvature curvature, int p)
    {
        var products = new double[checked(curvature.Products.Length * p * p)];
        for (var k = 0; k < curvature.Products.Length; k++)
        {
            for (var i = 0; i < p; i++)
            {
                curvature.Products[k].AsSpan(i * (p + 1), p).CopyTo(products.AsSpan((k * p + i) * p));
            }
        }

        return new(p, curvature.Root, products, curvature.Scales, curvature.Information);
    }

    // Returns null if the variance parameters cannot be told apart.
    private static Curvature? Evaluate(MixedModelFit fit, MixedDesign design)
    {
        var restricted = fit.Method == MixedModelMethod.RestrictedMaximumLikelihood;
        var p = fit.Rank;
        var m = restricted ? fit.ObservationCount - p : fit.ObservationCount;
        var d = design.Dimension;
        var system = design.GroupSystem();
        var (columns, root) = Orthogonalize(fit, design, system);

        // The last column holds u / s for the conditional modes u of the spherical coordinates.
        // This s maximizes the likelihood for the given factors, so its own derivative is zero.
        var dispersion = PinnedPrimitives.SumOfSquares<double>(columns[p]) / m;
        PinnedPrimitives.Divide<double>(columns[p], Math.Sqrt(dispersion), columns[p]);

        var projection = design.GroupProjection(system);
        var components = design.CovarianceComponents();
        var s = components.Length;
        var width = p + 1;
        var turned = new double[s][][];
        var products = new double[s][];
        for (var i = 0; i < s; i++)
        {
            turned[i] = new double[width][];
            products[i] = new double[width * width];
            for (var k = 0; k < width; k++)
            {
                turned[i][k] = Turn(components[i], columns[k].AsSpan(0, d));
                for (var l = 0; l < width; l++)
                {
                    products[i][k * width + l] = PinnedPrimitives.Dot<double>(turned[i][k], columns[l].AsSpan(0, d));
                }
            }
        }

        var size = s + 1;
        var information = new double[size * size];
        var gradient = new double[size];
        var scales = new double[size];
        var cancellation = 0.0;
        information[^1] = 0.5 * m;
        scales[s] = Math.Sqrt(0.5 * m);
        for (var j = 0; j < s; j++)
        {
            // tr(A E_i A E_j) for A = K^-1 N needs every pair of levels. Obtain it as the
            // derivative of tr(A E_i), which needs only the entries within each level.
            var derivative = system.DifferentiateInverse(design.GroupDerivative(j));
            var projected = new double[width][];
            for (var k = 0; k < width; k++)
            {
                projected[k] = design.ProjectGroups(system, turned[j][k]);
            }

            var b = products[j];
            var trace = Trace(design, components[j], projection);
            for (var k = 0; restricted && k < p; k++)
            {
                trace -= b[k * width + k];
            }

            for (var i = 0; i <= j; i++)
            {
                var overlap = Trace(design, components[i], components[j], projection);
                var determinant = Trace(design, components[i], derivative) + overlap;
                if (i == j)
                {
                    // The expected information with known population coefficients. REML retains only
                    // rounding error of it when the population design spans the group effects.
                    scales[j] = Math.Sqrt(0.5 * determinant);
                    if (!(scales[j] > 0))
                    {
                        return null;
                    }

                    cancellation = Math.Max(cancellation, overlap / determinant);
                }

                var a = products[i];
                var quadratic = PinnedPrimitives.Dot<double>(turned[i][p], projected[p]);
                for (var k = 0; k < p; k++)
                {
                    quadratic -= a[k * width + p] * b[k * width + p];
                    if (restricted)
                    {
                        determinant -= 2 * PinnedPrimitives.Dot<double>(turned[i][k], projected[k]);
                        determinant += PinnedPrimitives.Dot<double>(a.AsSpan(k * width, p), b.AsSpan(k * width, p));
                    }
                }

                information[i * size + j] = information[j * size + i] = quadratic - 0.5 * determinant;
            }

            gradient[j] = 0.5 * (trace - b[^1]);
            information[j * size + s] = information[s * size + j] = b[^1] - 0.5 * trace;
        }

        // Overlapping group terms make K nearly singular when their variance is large. A small group
        // variance leaves tr(A E_j A E_j) as a small difference of larger traces. Allow for the rounding
        // error that each adds to a direction with no curvature.
        var tolerance = Math.Max(1e-10, 64 * (Math.BitIncrement(1.0) - 1) * Math.Max(system.DiagonalInflation(), cancellation));
        if (Factor(information, scales, tolerance) is not { } factor)
        {
            return null;
        }

        PinnedPrimitives.Divide<double>(gradient, scales, gradient);
        var change = factor.Solve(gradient);
        PinnedPrimitives.Divide<double>(change, scales, change);
        PinnedPrimitives.Negate<double>(change, change);
        return new(root, products, scales, information, change);
    }

    // Each column b of [X, e], for the marginal residual e, gives a stacked vector of K^-1 L'Z'b and
    // b - Z L K^-1 L'Z'b. The inner products of these vectors are those of V^-1 with s = 1, formed without
    // the cancellation in X'X - X'Z L K^-1 L'Z'X. Return an orthonormal basis for the population
    // columns, followed by the remainder of e, and the triangular factor U with U'U = X'V^-1 X.
    private static (double[][] Columns, double[] Root) Orthogonalize(MixedModelFit fit, MixedDesign design, MixedSystem system)
    {
        var spec = fit.Specification;
        var n = fit.ObservationCount;
        var p = fit.Rank;
        var d = design.Dimension;
        var beta = fit.Coefficients.AsReadOnlySpan();
        var response = ((GaussianResponse)spec.Response).Values;
        var columns = new double[p + 1][];
        var root = new double[p * p];
        for (var k = 0; k <= p; k++)
        {
            var column = columns[k] = new double[d + n];
            var modes = column.AsSpan(0, d);
            var rows = column.AsSpan(d);
            for (var i = 0; i < n; i++)
            {
                rows[i] = k < p ? spec.Design[i, k]
                    : response[i] - (spec.Offset?.Values[i] ?? 0) - PinnedPrimitives.Dot(spec.Design.RowSpan(i), beta);
                design.AddRow(i, rows[i], modes);
            }

            system.Solve(modes, modes);
            for (var i = 0; i < n; i++)
            {
                rows[i] -= design.Multiply(i, modes);
            }

            // The second pass restores the orthogonality that a nearly dependent column loses in the first.
            for (var pass = 0; pass < 2; pass++)
            {
                for (var l = 0; l < k; l++)
                {
                    var dot = PinnedPrimitives.Dot<double>(columns[l], column);
                    PinnedPrimitives.MultiplyAdd<double>(columns[l], -dot, column, column);
                    if (k < p)
                    {
                        root[l * p + k] += dot;
                    }
                }
            }

            if (k < p)
            {
                var norm = root[k * p + k] = PinnedPrimitives.Norm<double>(column);
                PinnedPrimitives.Divide<double>(column, norm, column);
            }
        }

        return (columns, root);
    }

    private static CholeskyFactorization? Factor(double[] information, double[] scales, double tolerance)
    {
        var n = scales.Length;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                information[i * n + j] /= scales[i] * scales[j];
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(information, [n, n]);
        var spectrum = SymmetricEigenDecomposition.ComputeEigenvalues(matrix);
        if (!(spectrum[0] > tolerance * spectrum[^1]))
        {
            return null;
        }

        return CholeskyFactorization.Create(matrix);
    }

    // E x for the symmetric pattern of one covariance component.
    private static double[] Turn((int Row, int Column)[] component, ReadOnlySpan<double> vector)
    {
        var result = new double[vector.Length];
        foreach (var (r, c) in component)
        {
            result[r] += vector[c];
        }

        return result;
    }

    private static double Trace(MixedDesign design, (int Row, int Column)[] component, double[] matrix)
    {
        var sum = 0.0;
        foreach (var (r, c) in component)
        {
            sum += matrix[design.GroupEntry(r, c)];
        }

        return sum;
    }

    // tr(E_i A E_j). Only entries within the same level contribute.
    private static double Trace(MixedDesign design, (int Row, int Column)[] left, (int Row, int Column)[] right, double[] matrix)
    {
        var sum = 0.0;
        var targets = right.ToLookup(x => x.Column, x => x.Row);
        foreach (var (r, c) in left)
        {
            foreach (var u in targets[r])
            {
                sum += matrix[design.GroupEntry(c, u)];
            }
        }

        return sum;
    }
}
