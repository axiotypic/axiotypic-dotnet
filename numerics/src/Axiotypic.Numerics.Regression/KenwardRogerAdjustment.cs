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
    private readonly CoefficientFactor _adjusted;
    private readonly double[] _covariance;
    private readonly double[][] _derivatives;
    private readonly double[] _weights;

    internal KenwardRogerInference(MixedModelFit fit)
    {
        if (fit.IsSingular)
        {
            throw new InvalidOperationException("Kenward-Roger inference requires an interior covariance estimate.");
        }

        _fit = fit;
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
        _derivatives = new double[s][];
        _derivatives[^1] = new double[checked(p * p)];
        for (var i = 0; i < p; i++)
        {
            _derivatives[^1][i * p + i] = 1;
        }

        for (var i = 0; i < components.Length; i++)
        {
            var derivative = new double[p * p];
            var trace = 0.0;
            foreach (var (r, c) in components[i])
            {
                trace += a[r * d + c];
                AddOuterProduct(derivative, h, p, r, c);
            }

            _derivatives[i] = derivative;
            information[i * s + s - 1] = information[(s - 1) * s + i] = 0.5 * trace;
            for (var j = 0; j <= i; j++)
            {
                // Expected information = tr(A H_i A H_j) / 2.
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

        _weights = InvertInformation(information, s);

        // Phi_A = B (I + 2 H' C H) B' for C = sum_ij W_ij E_i A E_j and the components E_i.
        var correction = new double[a.Length];
        for (var i = 0; i < components.Length; i++)
        {
            for (var j = 0; j < components.Length; j++)
            {
                var weight = _weights[i * s + j];
                foreach (var (r, c) in components[i])
                {
                    foreach (var (u, v) in components[j])
                    {
                        correction[r * d + v] += weight * a[c * d + u];
                    }
                }
            }
        }

        var adjusted = (double[])_derivatives[^1].Clone();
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
                var destination = adjusted.AsSpan(j * p, p);
                TensorPrimitives.MultiplyAdd<double>(row, 2 * h[r * p + j], destination, destination);
            }
        }

        Symmetrize(adjusted, p);

        // With the Cholesky factor K of the middle matrix, B K is a factor of Phi_A.
        var middle = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(adjusted, [p, p])).GetL();
        var root = new double[p * p];
        for (var i = 0; i < p; i++)
        {
            for (var k = 0; k < p; k++)
            {
                TensorPrimitives.MultiplyAdd<double>(middle.AsSpan(k * p, k + 1), fit.Root[i * p + k],
                    root.AsSpan(i * p, k + 1), root.AsSpan(i * p, k + 1));
            }
        }

        _adjusted = new CoefficientFactor(fit.Coefficients, root);
        _covariance = CoefficientFactor.GetCovariance(root, p);
    }

    private static void AddOuterProduct(double[] matrix, double[] h, int p, int r, int c)
    {
        for (var j = 0; j < p; j++)
        {
            var destination = matrix.AsSpan(j * p, p);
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

    private static double[] InvertInformation(double[] information, int n)
    {
        // Check identification independently of the units of the components.
        var scales = new double[n];
        for (var i = 0; i < n; i++)
        {
            scales[i] = Math.Sqrt(information[i * n + i]);
            if (!(scales[i] > 0) || !double.IsFinite(scales[i]))
            {
                throw Unidentified();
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
            throw Unidentified();
        }

        var factor = CholeskyFactorization.Create(matrix);
        var inverse = new double[information.Length];
        for (var i = 0; i < n; i++)
        {
            var row = inverse.AsSpan(i * n, n);
            row[i] = 1;
            factor.Solve(row, row);
            TensorPrimitives.Divide<double>(row, scales[i], row);
            TensorPrimitives.Divide<double>(row, scales, row);
        }

        Symmetrize(inverse, n);
        return inverse;

        static InvalidOperationException Unidentified() => new("The REML variance components are not identifiable.");
    }
}
