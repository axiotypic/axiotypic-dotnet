// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Logistic regression with known unit dispersion.</summary>
public sealed class BinomialFit : CountFit
{
    internal BinomialFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }
}

/// <summary>Poisson regression with a log link and known unit dispersion.</summary>
public sealed class PoissonFit : CountFit
{
    internal PoissonFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }
}

/// <summary>Maximum-likelihood inference for canonical binomial and Poisson models.</summary>
public abstract class CountFit : RegressionFit
{
    private readonly CoefficientVector? _coefficients;
    private readonly double[]? _factor;
    private readonly double[]? _covariance;
    private readonly double[]? _means;
    private readonly double[]? _residuals;
    private readonly double _deviance;
    private readonly double _logLikelihood;

    private readonly double[]? _pearson;
    private readonly double[]? _signedDeviance;
    private readonly double[]? _leverage;
    private readonly CountRow[]? _rows;

    private protected CountFit(RegressionSpec spec, CountSolution solution) : base(spec, solution.Status, solution.Iterations)
    {
        if (solution.Status != FitStatus.Success)
        {
            return;
        }

        _coefficients = Schema.BindCoefficients(solution.Coefficients);
        var factor = solution.Factor;
        _factor = factor;
        _deviance = solution.Deviance;
        _logLikelihood = solution.LogLikelihood;
        _means = spec.PredictMean(_coefficients);
        _residuals = new double[ObservationCount];
        _pearson = new double[ObservationCount];
        _signedDeviance = new double[ObservationCount];
        _leverage = solution.Leverage;
        _rows = solution.Rows;
        for (var i = 0; i < ObservationCount; i++)
        {
            var row = _rows[i];
            _residuals[i] = spec.Response is BinomialResponse binomial
                ? (double)binomial.Successes[i] / binomial.Trials[i] - _means[i]
                : ((PoissonResponse)spec.Response).Counts[i] - _means[i];
            _pearson[i] = row.Score == 0 ? 0 : row.Score / row.RootWeight;
            _signedDeviance[i] = Math.CopySign(Math.Sqrt(row.Deviance), row.Score);
        }

        _covariance = new double[factor.Length];
        var p = Rank;
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var value = TensorPrimitives.Dot<double>(factor.AsSpan(i * p, p), factor.AsSpan(j * p, p));
                _covariance[i * p + j] = _covariance[j * p + i] = value;
            }
        }
    }

    /// <inheritdoc/>
    public override CoefficientVector Coefficients => _coefficients ?? throw Unavailable();
    /// <inheritdoc/>
    public override int Rank => _coefficients is null ? throw Unavailable() : Specification.Design.ColumnCount;
    /// <inheritdoc/>
    public override ReadOnlyTensorSpan<double> Covariance => new(_covariance ?? throw Unavailable(), [Rank, Rank]);
    /// <inheritdoc/>
    public override ReadOnlySpan<double> FittedValues => _means ?? throw Unavailable();
    /// <inheritdoc/>
    public override ReadOnlySpan<double> Residuals => _residuals ?? throw Unavailable();
    /// <inheritdoc/>
    public override double Deviance => _coefficients is null ? throw Unavailable() : _deviance;
    /// <inheritdoc/>
    public override double LogLikelihood => _coefficients is null ? throw Unavailable() : _logLikelihood;
    /// <inheritdoc/>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
        => Specification.PredictMean(rows, Coefficients, offset);

    /// <summary>Gets count-scale residuals divided by their fitted standard deviations.</summary>
    public ReadOnlySpan<double> PearsonResiduals => _pearson ?? throw Unavailable();
    /// <summary>Gets the signed square roots of row contributions to deviance.</summary>
    public ReadOnlySpan<double> DevianceResiduals => _signedDeviance ?? throw Unavailable();
    /// <summary>Gets the diagonal of the weighted projection matrix in observation order.</summary>
    public ReadOnlySpan<double> Leverage => _leverage ?? throw Unavailable();
    internal ReadOnlySpan<CountRow> Rows => _rows ?? throw Unavailable();

    /// <summary>Tests a coefficient against zero with a two-sided normal reference.</summary>
    public MarginalEstimate GetCoefficientTest(int index) => Estimate(Contrast.ForColumn(Schema.Columns[index]))[0];

    /// <summary>Tests independent linear restrictions with an asymptotic chi-squared reference.</summary>
    public override WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        var statistic = WaldStatistic(hypothesis);
        var df = hypothesis.Contrast.RowCount;
        return new(statistic, df, null, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }

    private protected override void RequireInference()
    {
        if (Status != FitStatus.Success)
        {
            throw Unavailable();
        }
    }

    internal override double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor)
    {
        var p = Rank;
        factor.Clear();
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j < p; j++)
            {
                factor[j] = Math.FusedMultiplyAdd(weights[i], _factor![i * p + j], factor[j]);
            }
        }

        var estimate = TensorPrimitives.Dot(weights, Coefficients.AsReadOnlySpan());
        return double.IsFinite(estimate) ? estimate : throw new OverflowException("Contrast estimate overflowed.");
    }
}
