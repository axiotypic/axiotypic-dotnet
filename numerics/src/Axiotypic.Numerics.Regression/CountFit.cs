// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Numerics.Regression;

/// <summary>Logistic regression with known unit dispersion.</summary>
public sealed class BinomialFit : CountFit
{
    internal BinomialFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal BinomialFit(FitSummary summary, CountState state) : base(summary, state) { }
}

/// <summary>Poisson regression with a log link and known unit dispersion.</summary>
public sealed class PoissonFit : CountFit
{
    internal PoissonFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal PoissonFit(FitSummary summary, CountState state) : base(summary, state) { }
}

/// <summary>The part of a count fit that predictions and inference use. It has no value for each row.</summary>
/// <param name="Coefficients">The estimates in schema order.</param>
/// <param name="Factor">A square root of the covariance, with one row for each coefficient.</param>
/// <param name="Covariance">The coefficient covariance.</param>
/// <param name="Deviance">The residual deviance.</param>
/// <param name="LogLikelihood">The maximized log likelihood.</param>
internal sealed record CountState(ReadOnlyMemory<double> Coefficients, ReadOnlyMemory<double> Factor,
    ReadOnlyMemory<double> Covariance, double Deviance, double LogLikelihood);

/// <summary>Maximum-likelihood inference for canonical binomial and Poisson models.</summary>
/// <remarks>Every one is a <see cref="BinomialFit"/> or a <see cref="PoissonFit"/>.</remarks>
public closed class CountFit : RegressionFit // F# ignores closed, so the constructors stay private protected.
{
    // A loaded fit has none of these arrays, which have one entry for each training row.
    private readonly double[]? _means;
    private readonly double[]? _residuals;
    private readonly double[]? _pearson;
    private readonly double[]? _signedDeviance;
    private readonly double[]? _leverage;
    private readonly CountRow[]? _rows;

    private readonly CoefficientFactor _factor;

    private protected CountFit(RegressionSpec spec, CountSolution solution) : base(spec, solution.Iterations)
    {
        Coefficients = Schema.BindCoefficients(solution.Coefficients);
        var factor = solution.Factor;
        _means = spec.PredictMean(Coefficients);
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

        var covariance = new double[factor.Length];
        var p = solution.Coefficients.Length;
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var value = TensorPrimitives.Dot<double>(factor.AsSpan(i * p, p), factor.AsSpan(j * p, p));
                covariance[i * p + j] = covariance[j * p + i] = value;
            }
        }

        State = new CountState(solution.Coefficients, factor, covariance, solution.Deviance, solution.LogLikelihood);
        _factor = new CoefficientFactor(Coefficients, factor);
    }

    private protected CountFit(FitSummary summary, CountState state) : base(summary)
    {
        State = state;
        Coefficients = Schema.BindCoefficients(state.Coefficients.Span);
        _factor = new CoefficientFactor(Coefficients, state.Factor);
    }

    internal CountState State { get; }

    /// <inheritdoc/>
    public override CoefficientVector Coefficients { get; }
    /// <inheritdoc/>
    public override int Rank => State.Coefficients.Length;
    /// <inheritdoc/>
    public override ReadOnlyTensorSpan<double> Covariance => new(State.Covariance.Span, [Rank, Rank]);
    /// <inheritdoc/>
    public override ReadOnlySpan<double> FittedValues => _means ?? throw TrainingDataRequired;
    /// <inheritdoc/>
    public override ReadOnlySpan<double> Residuals => _residuals ?? throw TrainingDataRequired;
    /// <inheritdoc/>
    public override double Deviance => State.Deviance;
    /// <inheritdoc/>
    public override double LogLikelihood => State.LogLikelihood;
    /// <inheritdoc/>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        return RegressionSpec.PredictMean(rows, Coefficients, Summary.Link, offset);
    }

    /// <summary>Gets count-scale residuals divided by their fitted standard deviations.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> PearsonResiduals => _pearson ?? throw TrainingDataRequired;
    /// <summary>Gets the signed square roots of row contributions to deviance.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> DevianceResiduals => _signedDeviance ?? throw TrainingDataRequired;
    /// <summary>Gets the diagonal of the weighted projection matrix in observation order.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> Leverage => _leverage ?? throw TrainingDataRequired;
    internal ReadOnlySpan<CountRow> Rows => _rows ?? throw TrainingDataRequired;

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

    internal override double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor) =>
        _factor.EstimateRow(weights, factor);

    internal override double[] EstimateDifferences(Contrast? contrast, ReadOnlySpan<double> origins, Span<double> errors)
    {
        var coefficients = Coefficients.AsReadOnlySpan();
        var differences = contrast is null ? coefficients.ToArray() : contrast.Evaluate(Coefficients);
        errors.Clear();
        for (var i = 0; i < differences.Length; i++)
        {
            if (contrast is null)
            {
                errors[i] = UnitRoundoff * Math.Abs(coefficients[i]);
            }
            else
            {
                var row = contrast.RowSpan(i);
                for (var j = 0; j < row.Length; j++)
                {
                    errors[i] += UnitRoundoff * Math.Abs(row[j] * coefficients[j]);
                }
            }

            differences[i] -= origins[i];
        }

        return differences;
    }

    internal override double GetRoundingNoise(ReadOnlySpan<double> weights)
    {
        // A count has no rounding, but its linear predictor does. That is seldom more than 32 from zero. The length of the
        // factor is the standard error if the weighted linear predictors have a standard deviation of one.
        var length = 0.0;
        foreach (var row in Rows)
        {
            length = double.Hypot(length, row.RootWeight);
        }

        var factor = new double[Rank];
        _factor.GetRow(weights, factor);
        return UnitRoundoff / Math.Sqrt(3) * 32 * length / Math.Sqrt(ObservationCount) * RobustInference.Length(factor);
    }

    private protected override void ReadScores(Span<double> rows, Span<double> scores, Span<double> sizes,
        Span<double> leverage)
    {
        CountSolver.GetUnweightedRows(Specification, Rows).CopyTo(rows);
        Leverage.CopyTo(leverage);
        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] = Rows[i].Score;
            var count = Specification.Response is BinomialResponse binomial
                ? binomial.Trials[i] : ((PoissonResponse)Specification.Response).Counts[i];
            sizes[i] = Math.Abs(scores[i]) + count;
        }
    }

    internal override void MeasureTerms(Contrast contrast, ReadOnlySpan<double> scales, Span<Scaled> sizes) =>
        _factor.MeasureTerms(contrast, scales, sizes);

    private protected override int CopyFactorRow(int index, Span<double> row)
    {
        State.Factor.Span.Slice(index * row.Length, row.Length).CopyTo(row);
        return 0;
    }
}
