// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>A two-sided population t test using the Kenward-Roger adjusted standard error.</summary>
public readonly record struct KenwardRogerTTest(double Estimate, double StandardError, double Statistic,
    double DegreesOfFreedom, double PValue)
{
    /// <summary>Gets the two-sided interval centered on the population contrast estimate.</summary>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}

/// <summary>A Kenward-Roger F test. Statistic includes the multiplicative Scaling adjustment.</summary>
public readonly record struct KenwardRogerFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue, double Scaling);

public sealed partial class MixedModelFit
{
    private readonly Lazy<SmallSampleOutcome<KenwardRogerSummary>>? _kenwardRoger;
    private KenwardRogerInference? _kenwardRogerInference;

    internal SmallSampleOutcome<KenwardRogerSummary> KenwardRogerOutcome => _kenwardRoger?.Value
        ?? throw new InvalidOperationException("Kenward-Roger inference requires a Gaussian REML fit.");

    /// <summary>Gets the cached Kenward-Roger adjustment for a nonsingular Gaussian REML fit.</summary>
    /// <remarks>After a reload this needs a file that was saved with <c>includeKenwardRoger</c>.</remarks>
    /// <exception cref="InvalidOperationException">The fit has no adjustment, or its file was saved without one.</exception>
    public KenwardRogerInference KenwardRoger => LazyInitializer.EnsureInitialized(ref _kenwardRogerInference,
        () => new(this, KenwardRogerOutcome.GetOrThrow(KenwardRogerInference.Describe)));
}

/// <summary>Small-sample inference for population coefficients in a Gaussian REML fit.</summary>
public sealed partial class KenwardRogerInference
{
    /// <summary>Gets the adjusted covariance in population schema order, leaving the original fit unchanged.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_summary.Adjusted.Span, [_fit.Rank, _fit.Rank]);

    /// <summary>Tests one population coefficient against zero.</summary>
    public KenwardRogerTTest GetCoefficientTest(int index) =>
        TTest(Contrast.ForColumn(_fit.Schema.Columns[index]).EqualTo());

    /// <summary>Tests one population contrast against a specified value.</summary>
    public KenwardRogerTTest TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1)
        {
            throw new ArgumentException("Supply a single restriction.", nameof(hypothesis));
        }

        var (contrast, scales) = _fit.NormalizeRestrictions(hypothesis);
        var estimate = contrast.Evaluate(_fit.Coefficients)[0];
        var error = StandardErrors(Transform(contrast, Covariance), 1)[0];
        var (df, _) = Reference(contrast, nameof(hypothesis));
        var t = (estimate - hypothesis.Target[0] / scales[0]) / error;
        return new(estimate * scales[0], error * scales[0], t, df, 2 * new StudentTDistribution(df).UpperProbability(Math.Abs(t)));
    }

    /// <summary>Tests linearly independent population restrictions with a scaled F statistic.</summary>
    public KenwardRogerFTest WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        var q = hypothesis.Contrast.RowCount;
        if (q == 1)
        {
            var test = TTest(hypothesis);
            return new(test.Statistic * test.Statistic, 1, test.DegreesOfFreedom, test.PValue, 1);
        }

        var (contrast, scales) = _fit.NormalizeRestrictions(hypothesis);
        var (df, scaling) = Reference(contrast, nameof(hypothesis));
        var difference = contrast.Evaluate(_fit.Coefficients);
        var adjusted = Transform(contrast, Covariance);
        var errors = StandardErrors(adjusted, q);
        for (var i = 0; i < q; i++)
        {
            difference[i] = (difference[i] - hypothesis.Target[i] / scales[i]) / errors[i];
        }

        Standardize(adjusted, errors);
        var factor = CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(adjusted, [q, q]));
        var f = scaling * TensorPrimitives.Dot<double>(difference, factor.Solve(difference)) / q;
        return new(f, q, df, new FDistribution(q, df).UpperProbability(f), scaling);
    }

    // Forms a symmetric L M Lᵀ.
    internal static double[] Transform(Contrast contrast, ReadOnlyTensorSpan<double> matrix)
    {
        var q = contrast.RowCount;
        var result = new double[checked(q * q)];
        contrast.TransformCovariance(matrix, new TensorSpan<double>(result, [q, q]));
        Symmetrize(result, q);
        return result;
    }

    private static double[] StandardErrors(double[] matrix, int q)
    {
        var errors = new double[q];
        for (var i = 0; i < q; i++)
        {
            errors[i] = Math.Sqrt(matrix[i * q + i]);
            if (!(errors[i] > 0) || !double.IsFinite(errors[i]))
            {
                throw new InvalidOperationException("The contrast variance is not estimable.");
            }
        }

        return errors;
    }

    private static void Standardize(double[] matrix, double[] errors)
    {
        var q = errors.Length;
        for (var i = 0; i < q; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var value = matrix[i * q + j] / errors[i] / errors[j];
                matrix[i * q + j] = matrix[j * q + i] = value;
            }
        }
    }

    // Moment matching uses the original covariance Phi. The adjusted covariance
    // enters only the Wald statistic. Standardize the restrictions before solving
    // so predictor units cannot change the numerical rank of a joint hypothesis.
    private (double Degrees, double Scaling) Reference(Contrast contrast, string parameter)
    {
        var q = contrast.RowCount;
        var covariance = Transform(contrast, _fit.Covariance);
        var errors = StandardErrors(covariance, q);
        Standardize(covariance, errors);
        var matrix = new ReadOnlyTensorSpan<double>(covariance, [q, q]);
        var eigenvalues = SymmetricEigenDecomposition.ComputeEigenvalues(matrix);
        if (!(eigenvalues[0] > q * (Math.BitIncrement(1.0) - 1) * eigenvalues[^1]))
        {
            throw new ArgumentException("Supply linearly independent restrictions.", parameter);
        }

        // U_i = (L Phi L')^-1 L (d Phi / d theta_i) L'.
        var factor = CholeskyFactorization.Create(matrix);
        var s = _summary.Components + 1;
        var weights = _summary.Weights.Span;
        var products = new double[s][];
        var traces = new double[s];
        for (var i = 0; i < s; i++)
        {
            var derivative = new ReadOnlyTensorSpan<double>(_summary.Derivative(i), [_fit.Rank, _fit.Rank]);
            products[i] = Transform(contrast, derivative);
            Standardize(products[i], errors);
            var product = new TensorSpan<double>(products[i], [q, q]);
            factor.SolveMany(product, product);
            for (var j = 0; j < q; j++)
            {
                traces[i] += product[j, j];
            }
        }

        var a1 = 0.0;
        var a2 = 0.0;
        for (var i = 0; i < s; i++)
        {
            for (var j = 0; j < s; j++)
            {
                var weight = weights[i * s + j];
                a1 += weight * traces[i] * traces[j];
                var trace = 0.0;
                for (var r = 0; r < q; r++)
                {
                    for (var c = 0; c < q; c++)
                    {
                        trace += products[i][r * q + c] * products[j][c * q + r];
                    }
                }

                a2 += weight * trace;
            }
        }

        return MatchMoments(q, a1, a2);
    }

    private static (double Degrees, double Scaling) MatchMoments(int q, double a1, double a2)
    {
        // When all component derivatives are proportional to the restriction
        // covariance, a1 = q * a2 and the reference is exactly F(q, 2q / a2).
        // This includes every single restriction. Use the closed form up to
        // roundoff to avoid the indeterminate z / v1 at two denominator df.
        var degrees = 2.0 * q / a2;
        var scaling = 1.0;
        if (q > 1 && Math.Abs(a1 - q * a2) > 1e-10 * q * a2)
        {
            // Kenward & Roger (1997), modified moments. Use the limiting
            // ratios for coincident zeros and the near-two convention of pbkrtest.
            var b = (a1 + 6 * a2) / (2 * q);
            var g = ((q + 1) * a1 - (q + 4) * a2) / ((q + 2) * a2);
            var h = b / (3 * q + 2 * (1 - g));
            var v0 = 1 + g * h;
            var v1 = 1 - (q - g) * h;
            var v2 = 1 - (q + 2 - g) * h;
            var z = 1 - a2 / q;
            var ratio = Math.Abs(z) < 1e-14 && Math.Abs(v1) < 1e-14 ? 1 : z / v1;
            var numerator = ratio * ratio * (Math.Abs(v0) < 1e-10 ? 0 : v0);
            degrees = 4 + (q + 2) * v2 / (numerator - v2);
            scaling = Math.Abs(degrees - 2) < 0.01 ? 1 : degrees * z / (degrees - 2);
        }

        if (!(degrees > 0 && scaling > 0) || !double.IsFinite(degrees) || !double.IsFinite(scaling))
        {
            throw new InvalidOperationException("The Kenward-Roger reference distribution is not estimable.");
        }

        return (degrees, scaling);
    }
}
