// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The part of a count fit that predictions and inference use. It has no value for each row.</summary>
/// <param name="Coefficients">The estimates in schema order.</param>
/// <param name="Factor">A square root of the covariance, with one row for each coefficient.</param>
/// <param name="Covariance">The coefficient covariance.</param>
/// <param name="Deviance">The residual deviance.</param>
/// <param name="LogLikelihood">The maximized log likelihood.</param>
internal sealed record CountState(ReadOnlyMemory<double> Coefficients, ReadOnlyMemory<double> Factor,
    ReadOnlyMemory<double> Covariance, double Deviance, double LogLikelihood);

/// <summary>Maximum-likelihood inference for canonical binomial and Poisson models.</summary>
/// <remarks>
/// <para>
/// The coefficients describe log odds of success for binomial data and log expected counts for Poisson
/// data. The usual standard errors use the variance specified by the model. Tests and intervals use
/// large-sample approximations, which can be poor with few events or nearly separated data.
/// </para>
/// Each fit is a <see cref="BinomialFit"/> or a <see cref="PoissonFit"/>.
/// </remarks>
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
        _means = new double[ObservationCount];
        _residuals = new double[ObservationCount];
        _pearson = new double[ObservationCount];
        _signedDeviance = new double[ObservationCount];
        _leverage = solution.Leverage;
        _rows = solution.Rows;
        for (var i = 0; i < ObservationCount; i++)
        {
            var row = _rows[i];
            _means[i] = solution.FittedMean(spec, i);
            _residuals[i] = spec.Response is BinomialResponse binomial
                ? (double)binomial.Successes[i] / binomial.Trials[i] - _means[i]
                : ((PoissonResponse)spec.Response).Counts[i] - _means[i];
            _pearson[i] = row.Score == 0 ? 0 : row.Score / row.RootWeight;
            _signedDeviance[i] = Math.CopySign(Math.Sqrt(row.Deviance), row.Score);
        }

        var covariance = CoefficientFactor.GetCovariance(factor, solution.Coefficients.Length);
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
    /// <summary>Predicts a probability per trial for binomial data or an expected count for Poisson data.</summary>
    /// <remarks>
    /// For a binomial prediction, multiply the probability by the number of new trials to get the expected
    /// number of successes. For a Poisson fit with an exposure offset, the prediction already includes the
    /// new exposure. Divide by that exposure to get a rate per unit.
    /// <para>
    /// Predictions use the rounded coefficients. If a predictor is large relative to its spread, subtract a common
    /// origin before fitting a model with an intercept. Otherwise predictions can lose digits that
    /// <see cref="FittedValues"/> retains from the solver.
    /// </para>
    /// </remarks>
    /// <param name="rows">New predictors encoded with the fitted schema.</param>
    /// <param name="offset">One offset per row of the same kind used in training, or null if none was used.</param>
    /// <returns>Means in row order, with NaN for rows with missing inputs.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="OverflowException">The predictor or mean overflows for a row with complete inputs.</exception>
    /// <example>
    /// The fitted log odds at x = −1 and x = 1 are opposites. At x = 0 the log odds are zero.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([-1d, 1], name: "x");
    /// var hits = Series.Create([1, 4], name: "hits");
    /// var spec = Binomial(hits, 5).On(Intercept + x);
    /// var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([0d], name: "x")];
    /// double probability = fit.PredictMean(fit.Schema.Transform(next))[0]; // 0.5
    /// double expected = 12 * probability; // 6 successes on average in 12 new trials
    /// </code>
    /// </example>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        return RegressionSpec.PredictMean(rows, Coefficients, Summary.Link, offset);
    }

    /// <summary>Calculates an interval for the mean of each new row.</summary>
    /// <remarks>
    /// <para>
    /// The interval describes how uncertain the mean is, and not how much single outcomes vary around it. Each interval is for
    /// one row alone. Over many repeated samples from the model, about 95% of the intervals at a level of 0.95 would contain the
    /// true mean.
    /// </para>
    /// <para>
    /// The linear predictor is the log odds for binomial data, or the log of the expected count for Poisson data. The interval is
    /// first calculated there, with a normal distribution. The inverse link then turns its two ends into means. So a probability
    /// stays between 0 and 1 and an expected count is never negative, but the mean is usually not in the middle. The normal
    /// distribution is a large-sample approximation, which can be poor with few events or nearly separated data.
    /// </para>
    /// An offset or exposure is a known number. It moves the interval and adds no uncertainty. An upper limit is infinite if it is
    /// too large for a double.
    /// </remarks>
    /// <param name="rows">New predictors encoded with the fitted schema.</param>
    /// <param name="offset">One offset per row of the same kind used in training, or null if none was used.</param>
    /// <param name="level">The confidence level, between 0 and 1. The default is 0.95.</param>
    /// <returns>One interval per row, on the scale of <see cref="PredictMean"/>. A row with a missing input gives NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="OverflowException">The predictor or mean overflows for a row with complete inputs.</exception>
    /// <example>
    /// At x = 0 the log odds are zero and their standard error is 0.79. A 95% interval for the log odds goes from −1.55 to 1.55.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([-1d, 1], name: "x");
    /// var hits = Series.Create([1, 4], name: "hits");
    /// var fit = GeneralizedLinearModel.FitBinomial(Binomial(hits, 5).On(Intercept + x)).GetFitOrThrow();
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([0d], name: "x")];
    /// var interval = fit.GetConfidenceIntervals(fit.Schema.Transform(next), level: 0.95)[0];
    /// // The probability is 0.5, with limits of about 0.175 and 0.825.
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let x = Series.Create([| -1.; 1. |], name = "x")
    /// let hits = Series.Create([| 1; 4 |], name = "hits")
    /// let fit = GeneralizedLinearModel.FitBinomial(Binomial(hits, 5).On(Intercept + Effect x)).GetFitOrThrow()
    /// let next = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 0. |], name = "x"))
    /// let interval = fit.GetConfidenceIntervals(fit.Schema.Transform next, level = 0.95)[0]
    /// </code>
    /// </example>
    public FittedInterval[] GetConfidenceIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(rows);
        StudentTInference.ValidateLevel(level);
        var means = PredictMean(rows, offset);
        var critical = CountErrors.GetCritical(level);
        var intervals = new FittedInterval[means.Length];
        var factor = new double[Rank];
        for (var i = 0; i < means.Length; i++)
        {
            if (double.IsNaN(means[i]))
            {
                intervals[i] = new(double.NaN, double.NaN, double.NaN);
                continue;
            }

            var row = rows.RowSpan(i);
            var predictor = NumericInput.Dot(row, Coefficients.AsReadOnlySpan()) + (offset is null ? 0 : offset.Values[i]);
            var (lower, upper) = CountErrors.GetLimits(State.Factor.Span, row, predictor, critical, factor);
            // Rounding in the inverse link must not move a limit past the mean.
            intervals[i] = new(means[i], Math.Min(RegressionSpec.Mean(Summary.Link, lower), means[i]),
                Math.Max(RegressionSpec.Mean(Summary.Link, upper), means[i]));
        }

        return intervals;
    }

    /// <summary>Gets count-scale residuals divided by their fitted standard deviations.</summary>
    /// <remarks>
    /// <para>
    /// A Pearson residual measures a discrepancy in units of the model's standard deviation for that row.
    /// For grouped binomial data the numerator is observed successes minus expected successes. In contrast,
    /// <see cref="Residuals"/> subtracts probabilities from observed proportions.
    /// </para>
    /// See section 5.1 of <see href="https://doi.org/10.1111/j.2517-6161.1984.tb01288.x">Green (1984)</see>, and equation 3.18 of
    /// <see href="https://grodri.github.io/glms/notes/c3.pdf">Rodríguez (2007)</see> for logistic regression.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> PearsonResiduals => _pearson ?? throw TrainingDataRequired;
    /// <summary>Gets the signed square roots of row contributions to deviance.</summary>
    /// <remarks>
    /// <para>
    /// A row above its fitted mean has a positive residual. The sum of the squared deviance residuals equals
    /// the residual deviance, so a large absolute value identifies a row that contributes heavily to it.
    /// </para>
    /// See section 5.1 of <see href="https://doi.org/10.1111/j.2517-6161.1984.tb01288.x">Green (1984)</see>, and equation 3.19 of
    /// <see href="https://grodri.github.io/glms/notes/c3.pdf">Rodríguez (2007)</see> for logistic regression.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> DevianceResiduals => _signedDeviance ?? throw TrainingDataRequired;
    /// <summary>Gets the diagonal of the weighted projection matrix in observation order.</summary>
    /// <remarks>
    /// <para>
    /// Leverage measures how strongly a row can pull its fitted value toward its own observation. Values near
    /// one indicate high leverage. A high-leverage row can have a small residual. The leverages sum to the
    /// rank of the fitted design, apart from rounding.
    /// </para>
    /// See section 3.8.3 of <see href="https://grodri.github.io/glms/notes/c3.pdf">Rodríguez (2007)</see> for logistic regression.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> Leverage => _leverage ?? throw TrainingDataRequired;
    internal ReadOnlySpan<CountRow> Rows => _rows ?? throw TrainingDataRequired;

    /// <summary>Tests a coefficient against zero with a two-sided normal reference.</summary>
    /// <param name="index">Zero-based coefficient position in the training schema.</param>
    /// <returns>A Wald test using the coefficient divided by its estimated standard error as a z statistic.</returns>
    public MarginalEstimate GetCoefficientTest(int index) => Estimate(Contrast.ForColumn(Schema.Columns[index]))[0];

    /// <summary>Tests independent linear restrictions with an asymptotic chi-squared reference.</summary>
    /// <inheritdoc/>
    public override WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        var statistic = WaldStatistic(hypothesis);
        var df = hypothesis.Contrast.RowCount;
        return new(statistic, df, null, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }

    internal override double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor) =>
        _factor.EstimateRow(weights, factor);

    // Both parts of the gradient use the same coefficients. Add their projections before taking the norm.
    private protected double GradientError(ReadOnlySpan<double> gradient, ReadOnlySpan<double> smallGradient)
    {
        var row = new double[gradient.Length];
        _factor.GetRow(gradient, row);
        if (smallGradient.IsEmpty)
        {
            return ScaledNorm.Measure(row).Restore();
        }

        var small = new double[row.Length];
        _factor.GetRow(smallGradient, small);
        var norm = new ScaledNorm();
        for (var i = 0; i < row.Length; i++)
        {
            norm.Add(new Scaled(row[i], 0).AddSmall(small[i]));
        }

        return norm.Length.Restore();
    }

    // The standard error if no terms canceled: the magnitude for each coefficient times its standard error, added up.
    private protected Scaled GetLargestGradientError(ReadOnlySpan<double> magnitudes, ReadOnlySpan<double> smallMagnitudes)
    {
        var factor = State.Factor.Span;
        var terms = new Scaled[magnitudes.Length];
        var errors = new Scaled[magnitudes.Length];
        for (var i = 0; i < terms.Length; i++)
        {
            terms[i] = new Scaled(magnitudes[i], 0).AddSmall(smallMagnitudes.IsEmpty ? 0 : smallMagnitudes[i]);
            errors[i] = GetLength(factor.Slice(i * terms.Length, terms.Length), []);
        }

        return Scaled.SumOfMagnitudes(terms, errors);
    }

    // The error for the gradient / divisor. Rounds each projection once, after its terms have canceled. The result is
    // infinite only if it does not fit in a double.
    private protected double GradientError(ReadOnlySpan<ExactProductSum> gradient, double divisor)
    {
        var factor = State.Factor.Span;
        var norm = new ScaledNorm();
        for (var j = 0; j < gradient.Length; j++)
        {
            var projection = new ExactProductSum();
            for (var i = 0; i < gradient.Length; i++)
            {
                var term = gradient[i];
                term.Multiply(factor[i * gradient.Length + j]);
                projection.Add(term);
            }

            var (significand, exponent) = projection.GetNormalizedSum();
            norm.Add(new Scaled(significand, exponent));
        }

        return new Scaled(norm.Length.Value / divisor, norm.Length.Exponent).Restore();
    }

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
