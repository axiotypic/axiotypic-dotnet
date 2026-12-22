// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

// Satterthwaite variance matching for fixed effects, including the multi-row approximation
// of Kuznetsova, Brockhoff and Christensen (2017), doi:10.18637/jss.v082.i13.
internal sealed class SatterthwaiteInference
{
    private readonly int _residualCount;
    private readonly double[][] _derivatives;
    private readonly CholeskyFactorization _information;

    internal SatterthwaiteInference(MixedModelFit fit, double[] factors)
    {
        if (fit.IsSingular)
        {
            throw new InvalidOperationException("Satterthwaite inference requires an interior covariance estimate.");
        }

        _residualCount = fit.Method == MixedModelMethod.RestrictedMaximumLikelihood
            ? fit.ObservationCount - fit.Rank : fit.ObservationCount;
        var solver = new MixedModelSolver(fit.Specification, fit.Method, fit.Factorization);
        var n = factors.Length;
        _derivatives = new double[n][];
        var information = new double[checked(n * n)];
        var point = factors.ToArray();
        var plus = new double[n];
        var minus = new double[n];
        var units = new double[n];
        for (var j = 0; j < n; j++)
        {
            units[j] = Math.Max(Math.Abs(factors[j]), 1 / solver.ColumnMagnitude(j));
        }

        // Differentiate the analytic profile score and the profiled covariance together.
        // Work in local predictor units to keep a rescaling of a slope from changing the step.
        var step = Math.Cbrt(Math.BitIncrement(1.0) - 1);
        for (var j = 0; j < n; j++)
        {
            var h = step * units[j];
            point[j] = factors[j] + h;
            var upper = solver.Profile(point, plus);
            point[j] = factors[j] - h;
            var lower = solver.Profile(point, minus);
            point[j] = factors[j];
            for (var i = 0; i < n; i++)
            {
                information[i * n + j] = units[i] * (plus[i] - minus[i]) / (2 * step);
            }

            for (var k = 0; k < upper.Length; k++)
            {
                upper[k] = (upper[k] - lower[k]) / (2 * step);
            }

            _derivatives[j] = upper;
        }

        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < j; i++)
            {
                var average = 0.5 * (information[i * n + j] + information[j * n + i]);
                information[i * n + j] = information[j * n + i] = average;
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(information, [n, n]);
        try
        {
            var spectrum = SymmetricEigenDecomposition.ComputeEigenvalues(matrix);
            // Include the independent residual log-scale curvature in the conditioning check.
            // A flat one-parameter profile can otherwise pass on round-off alone because
            // its smallest and largest eigenvalues are the same.
            var scaleInformation = 0.5 * _residualCount;
            var smallest = Math.Min(scaleInformation, spectrum[0]);
            var largest = Math.Max(scaleInformation, spectrum[^1]);
            if (!(smallest > 1e-10 * largest))
            {
                throw new InvalidOperationException("The variance parameters are not locally identifiable.");
            }

            _information = CholeskyFactorization.Create(matrix);
        }
        catch (NumericsArgumentException error)
        {
            throw new InvalidOperationException("The observed information is not positive definite.", error);
        }
    }

    internal double DegreesOfFreedom(ReadOnlySpan<double> weights, double variance)
    {
        if (!(variance > 0) || !double.IsFinite(variance))
        {
            throw new ArgumentException("Supply a contrast with finite positive variance.", nameof(weights));
        }

        // With a = log(sigma² / profiled sigma²), the negative log likelihood separates
        // into the profile criterion and m/2 (a + exp(-a) - 1). Thus a contributes 2/m
        // to Var(log contrast variance), independently of the relative factor coordinates.
        var gradient = new double[_derivatives.Length];
        for (var k = 0; k < gradient.Length; k++)
        {
            var derivative = _derivatives[k];
            var sum = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                sum += weights[i] * TensorPrimitives.Dot(weights, derivative.AsSpan(i * weights.Length, weights.Length));
            }

            gradient[k] = sum / variance;
        }

        var solved = _information.Solve(gradient);
        var relativeVariance = 2.0 / _residualCount + TensorPrimitives.Dot<double>(gradient, solved);
        if (!(relativeVariance > 0) || !double.IsFinite(relativeVariance))
        {
            throw new InvalidOperationException("The contrast variance uncertainty is not estimable.");
        }

        return 2 / relativeVariance;
    }

    internal static double JointDegreesOfFreedom(ReadOnlySpan<double> degrees)
    {
        // Match the expected sum of squared t statistics. Preserve the common df even
        // when its second moment does not exist. For mixed components follow lmerTest.
        var min = TensorPrimitives.Min(degrees);
        // The fitted variance components and numerical derivatives can separate equal
        // degrees by several parts per million. Below two the fallback is discontinuous.
        if (TensorPrimitives.Max(degrees) - min <= 1e-4 * min)
        {
            return TensorPrimitives.Sum(degrees) / degrees.Length;
        }

        if (min <= 2)
        {
            return 2;
        }

        var sum = 0.0;
        foreach (var df in degrees)
        {
            sum += 1 / (df - 2);
        }

        return 2 + degrees.Length / sum;
    }
}
