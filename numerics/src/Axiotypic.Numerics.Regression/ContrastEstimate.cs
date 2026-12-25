// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>A joint Wald test. A null denominator denotes the asymptotic chi-squared reference.</summary>
public readonly record struct WaldTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int? DenominatorDegreesOfFreedom, double PValue);

/// <summary>A two-sided test with a normal reference when degrees of freedom are absent.</summary>
/// <remarks>
/// The statistic and the p-value are NaN if the estimate and its standard error are both zero, as they are for a contrast
/// with only zero weights.
/// </remarks>
public readonly record struct MarginalEstimate(double Estimate, double StandardError, double Statistic,
    int? DegreesOfFreedom, double PValue)
{
    /// <summary>Returns a two-sided interval around the estimate on the linear predictor scale.</summary>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        var critical = Reference(DegreesOfFreedom).UpperQuantile((1 - level) / 2);
        return (Math.FusedMultiplyAdd(-critical, StandardError, Estimate), Math.FusedMultiplyAdd(critical, StandardError, Estimate));
    }

    /// <summary>Gets the difference between an estimate and a target, in standard errors.</summary>
    internal static double GetStatistic(double estimate, double target, double error)
    {
        // Two large numbers of opposite sign can differ by more than a double can hold. Half of each is then exact.
        var difference = estimate - target;
        return double.IsFinite(difference) ? difference / error : (0.5 * estimate - 0.5 * target) / (0.5 * error);
    }

    internal static ContinuousDistribution Reference(int? df)
        => df is int degrees ? new StudentTDistribution(degrees) : new NormalDistribution(0, 1);
}

/// <summary>Linear estimates with their joint covariance and marginal two-sided tests against zero.</summary>
public sealed class ContrastEstimate
{
    private readonly double[] _values;
    private readonly double[] _covariance;
    private readonly double[] _errors;
    private readonly int? _df;

    internal ContrastEstimate(Contrast contrast, RegressionFit fit) : this(contrast, fit, contrast, new int[contrast.RowCount])
    {
    }

    /// <summary>Reports a contrast that the fit evaluates in the columns of its own schema.</summary>
    /// <param name="contrast">The contrast to report.</param>
    /// <param name="fit">The fit.</param>
    /// <param name="fitted">The contrast in the schema of the fit.</param>
    /// <param name="exponents">The power of two that multiplies each fitted row to give the row to report.</param>
    internal ContrastEstimate(Contrast contrast, RegressionFit fit, Contrast fitted, int[] exponents)
    {
        Contrast = contrast;
        _df = fit is GaussianFit ? fit.DegreesOfFreedom : null;
        _values = new double[contrast.RowCount];
        _errors = new double[contrast.RowCount];
        _covariance = new double[checked(contrast.RowCount * contrast.RowCount)];
        var factors = new double[checked(contrast.RowCount * fit.Rank)];
        for (var i = 0; i < contrast.RowCount; i++)
        {
            var weights = fitted.RowSpan(i);
            var factor = factors.AsSpan(i * fit.Rank, fit.Rank);
            _values[i] = Math.ScaleB(fit.EstimateRow(weights, factor), exponents[i]);
            if (!double.IsFinite(_values[i]))
            {
                throw new OverflowException("Contrast estimate overflowed.");
            }

            foreach (ref var component in factor)
            {
                component = Math.ScaleB(component, exponents[i]);
                _errors[i] = double.Hypot(_errors[i], component);
            }

            // Marginal inference uses the norm directly even when its square is out of range.
            _covariance[i * _values.Length + i] = _errors[i] * _errors[i];
            for (var j = 0; j < i; j++)
            {
                var value = TensorPrimitives.Dot<double>(factor, factors.AsSpan(j * fit.Rank, fit.Rank));
                _covariance[i * _values.Length + j] = _covariance[j * _values.Length + i] = value;
            }
        }
    }

    /// <summary>Gets the labeled rows in evaluation order.</summary>
    public Contrast Contrast { get; }
    /// <summary>Gets the estimates without subtracting a hypothesis target.</summary>
    public ReadOnlySpan<double> Values => _values;
    /// <summary>Gets the joint covariance, indexed by contrast row.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_values.Length, _values.Length]);
    /// <summary>Gets a marginal estimate, standard error, test against zero and confidence interval.</summary>
    public MarginalEstimate this[int row] => Test(row, 0);

    internal MarginalEstimate Test(int row, double target)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _values.Length);
        var error = _errors[row];
        var statistic = MarginalEstimate.GetStatistic(_values[row], target, error);
        return new(_values[row], error, statistic, _df,
            2 * MarginalEstimate.Reference(_df).UpperProbability(Math.Abs(statistic)));
    }
}
