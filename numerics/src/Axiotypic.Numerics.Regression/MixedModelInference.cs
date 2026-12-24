// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>A two-sided population contrast test with approximate fractional degrees of freedom.</summary>
public readonly record struct SatterthwaiteTTest(double Estimate, double StandardError, double Statistic,
    double DegreesOfFreedom, double PValue)
{
    /// <summary>Gets the two-sided interval for the contrast, centered on its estimate.</summary>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}

/// <summary>A joint population F test with a Satterthwaite denominator.</summary>
public readonly record struct SatterthwaiteFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue);

/// <summary>Population contrasts, their joint covariance and one small-sample test per row.</summary>
public sealed class MixedContrastEstimate
{
    private readonly double[] _values;
    private readonly double[] _covariance;
    private readonly SatterthwaiteInference _inference;

    internal MixedContrastEstimate(Contrast contrast, MixedModelFit fit, SatterthwaiteInference inference)
    {
        Contrast = contrast;
        _inference = inference;
        _values = contrast.Evaluate(fit.Coefficients);
        var n = contrast.RowCount;
        _covariance = new double[checked(n * n)];
        contrast.TransformCovariance(fit.Covariance, new TensorSpan<double>(_covariance, [n, n]));
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var average = 0.5 * (_covariance[i * n + j] + _covariance[j * n + i]);
                _covariance[i * n + j] = _covariance[j * n + i] = average;
            }
        }
    }

    /// <summary>Gets the labeled linear combinations in schema order.</summary>
    public Contrast Contrast { get; }
    /// <summary>Gets the population estimates on the linear predictor scale.</summary>
    public ReadOnlySpan<double> Values => _values;
    /// <summary>Gets the row-by-row covariance at the fitted variance components.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_values.Length, _values.Length]);
    /// <summary>Tests one contrast against zero using its own degrees of freedom.</summary>
    public SatterthwaiteTTest this[int row] => Test(row, 0, nameof(row));

    internal SatterthwaiteTTest Test(int row, double target, string parameter)
    {
        var weights = Contrast.RowSpan(row);
        var variance = Covariance[row, row];
        var df = _inference.DegreesOfFreedom(weights, variance, parameter);
        var error = Math.Sqrt(variance);
        var t = (_values[row] - target) / error;
        return new(_values[row], error, t, df, 2 * new StudentTDistribution(df).UpperProbability(Math.Abs(t)));
    }

    internal SatterthwaiteFTest Joint(ReadOnlySpan<double> target, string parameter)
    {
        var n = Contrast.RowCount;
        if (n == 1)
        {
            var test = Test(0, target[0], parameter);
            return new(test.Statistic * test.Statistic, 1, test.DegreesOfFreedom, test.PValue);
        }

        // Rotate the restrictions to uncorrelated components of L V Lᵀ.
        var decomposition = SymmetricEigenDecomposition.Create(Covariance);
        var eigenvalues = decomposition.Eigenvalues;
        if (!(eigenvalues[0] > n * (Math.BitIncrement(1.0) - 1) * eigenvalues[^1]))
        {
            throw new ArgumentException("Supply linearly independent restrictions.", parameter);
        }

        var vectors = decomposition.GetEigenvectors();
        var weights = new double[Contrast.ColumnCount];
        var degrees = new double[n];
        var statistic = 0.0;
        for (var k = 0; k < n; k++)
        {
            Array.Clear(weights);
            var difference = 0.0;
            for (var i = 0; i < n; i++)
            {
                var entry = vectors[i * n + k];
                difference += entry * (_values[i] - target[i]);
                var row = Contrast.RowSpan(i);
                for (var j = 0; j < row.Length; j++)
                {
                    weights[j] += entry * row[j];
                }
            }

            degrees[k] = _inference.DegreesOfFreedom(weights, eigenvalues[k], parameter);
            var t = difference / Math.Sqrt(eigenvalues[k]);
            statistic += t * t;
        }

        var df = SatterthwaiteInference.JointDegreesOfFreedom(degrees);
        var f = statistic / n;
        return new(f, n, df, new FDistribution(n, df).UpperProbability(f));
    }
}

public sealed partial class MixedModelFit
{
    private readonly Lazy<SatterthwaiteInference>? _inference;

    /// <summary>Estimates population contrasts for a nonsingular Gaussian ML or REML fit.</summary>
    /// <remarks>The observed information is computed on first use and shared across contrasts.</remarks>
    public MixedContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        return Estimate(contrast, nameof(contrast));
    }

    private MixedContrastEstimate Estimate(Contrast contrast, string parameter)
    {
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted population schema.", parameter);
        }

        if (_inference is null)
        {
            throw new InvalidOperationException("Satterthwaite inference requires a Gaussian mixed model.");
        }

        return new(contrast, this, _inference.Value);
    }

    /// <summary>Tests one Gaussian population coefficient against zero.</summary>
    public SatterthwaiteTTest GetCoefficientTest(int index) => Estimate(Contrast.ForColumn(Schema.Columns[index]))[0];

    /// <summary>Tests a single Gaussian population contrast against its specified value.</summary>
    public SatterthwaiteTTest TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1)
        {
            throw new ArgumentException("Supply a single restriction.", nameof(hypothesis));
        }

        return Estimate(hypothesis.Contrast, nameof(hypothesis)).Test(0, hypothesis.Target[0], nameof(hypothesis));
    }

    /// <summary>Tests independent Gaussian population restrictions using a small-sample F reference.</summary>
    public SatterthwaiteFTest WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount > Schema.ColumnCount)
        {
            throw new ArgumentException("There are more restrictions than coefficients.", nameof(hypothesis));
        }

        if (hypothesis.Contrast.RowCount == 1)
        {
            return Estimate(hypothesis.Contrast, nameof(hypothesis)).Joint(hypothesis.Target, nameof(hypothesis));
        }

        // Normalize the coefficients before forming L V Lᵀ. This keeps the eigenspaces
        // and their denominator degrees of freedom invariant to the units of each row.
        // Unit coordinate restrictions retain the usual lmerTest decomposition.
        var (contrast, scales) = NormalizeRestrictions(hypothesis);
        var targets = hypothesis.Target.ToArray();
        TensorPrimitives.Divide<double>(targets, scales, targets);
        return Estimate(contrast, nameof(hypothesis)).Joint(targets, nameof(hypothesis));
    }

    internal (Contrast Contrast, double[] Scales) NormalizeRestrictions(LinearHypothesis hypothesis)
    {
        var contrast = hypothesis.Contrast;
        if (contrast.Schema != Schema || contrast.RowCount > Schema.ColumnCount)
        {
            throw new ArgumentException("Supply independent restrictions on the fitted population schema.", nameof(hypothesis));
        }

        var rows = new Contrast[contrast.RowCount];
        var scales = new double[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var weights = contrast.RowSpan(i).ToArray();
            scales[i] = Math.Abs(TensorPrimitives.MaxMagnitude<double>(weights));
            if (!(scales[i] > 0))
            {
                throw new ArgumentException("Each restriction needs a nonzero coefficient.", nameof(hypothesis));
            }

            TensorPrimitives.Divide<double>(weights, scales[i], weights);
            rows[i] = Contrast.Linear(contrast.Schema, weights, contrast.Labels[i]);
        }

        return (Contrast.Stack(rows), scales);
    }

    internal static (double Lower, double Upper) ConfidenceInterval(double estimate, double error, double degrees, double level)
    {
        StudentTInference.ValidateLevel(level);

        var critical = new StudentTDistribution(degrees).UpperQuantile((1 - level) / 2);
        return (Math.FusedMultiplyAdd(-critical, error, estimate), Math.FusedMultiplyAdd(critical, error, estimate));
    }
}
