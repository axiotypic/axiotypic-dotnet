// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The standard errors, tests and intervals of a fit for one choice of the dispersion.</summary>
/// <remarks>
/// <para>
/// The variance of an observation is the dispersion times the variance law at its mean, divided by its precision. A binomial
/// or Poisson model fixes the dispersion at 1. Real counts often vary more, and then its standard errors are too small.
/// <see cref="ExtendedGlmFit.WithDispersion"/> creates this object and does not change the fit.
/// </para>
/// <para>
/// An estimated dispersion is itself uncertain, so the tests use a t or an F distribution with the degrees of freedom of the
/// fit. For a Gaussian model these are exact. For any other model they are approximations for large samples, like the normal
/// and chi-squared distributions for a known dispersion. <see cref="Warnings"/> names data for which they are known to be
/// poor.
/// </para>
/// </remarks>
/// <example>
/// The counts vary about two and a half times as much as Poisson counts with the same mean. So the standard error is about
/// 1.6 times that of the Poisson model.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
///
/// var design = new DesignMatrixBuilder(5).Intercept().Build();
/// var spec = GlmSpec.Create(design, Response.Poisson([1, 3, 6, 2, 9]), MeanLink.Log, VarianceLaw.Poisson);
/// var fit = Glm.Fit(spec).GetFitOrThrow();
/// var scaled = fit.WithDispersion(Dispersion.Pearson);
/// double dispersion = scaled.Dispersion;                           // 53.5 / 21 = 2.548
/// double error = scaled.GetCoefficientTest(0).StandardError;       // √(2.548 / 21) = 0.348
/// </code>
/// </example>
public sealed class ScaledInference
{
    // How many units of rounding in a predictor can be left after a fit.
    private const double Rounding = 64 * DoubleConstants.MachineEpsilon;

    // The largest expected count that is small, and the largest part of the rows that can have one without a warning.
    private const double SmallCount = 5;
    private const double SmallPart = 0.2;

    // An ordinary Gaussian fit has its own tests, which keep more digits. Every other fit uses the factor.
    private readonly GaussianFit? _gaussian;
    private readonly CoefficientFactor? _factor;
    private readonly double[] _unitCovariance;
    private readonly double[] _covariance;

    internal ScaledInference(ExtendedGlmFit fit, Dispersion method)
    {
        Fit = fit;
        Method = method;
        if (method.FixedValue is { } value)
        {
            Dispersion = value;
        }
        else
        {
            Dispersion = Estimate(fit, method);
            // With more degrees of freedom than this, the t and the normal distribution are the same for any practical use.
            DegreesOfFreedom = fit.DegreesOfFreedom <= int.MaxValue ? (int)fit.DegreesOfFreedom : null;
            Warnings = FindWarnings(fit);
            _gaussian = fit.Ordinary as GaussianFit;
            _gaussian?.CheckContrast(Contrast.ForColumn(fit.Schema.Columns[0]), nameof(fit));
        }

        if (_gaussian is null)
        {
            _factor = new CoefficientFactor(fit.Coefficients, fit.GetUnitFactor());
        }

        var p = fit.Rank;
        var rows = new double[checked(p * p)];
        var weights = new double[p];
        for (var i = 0; i < p; i++)
        {
            weights[i] = 1;
            EstimateRow(weights, rows.AsSpan(i * p, p));
            weights[i] = 0;
        }

        _covariance = CoefficientFactor.GetCovariance(rows, p);
        PinnedPrimitives.Divide(rows, Math.Sqrt(Dispersion), rows);
        _unitCovariance = CoefficientFactor.GetCovariance(rows, p);
    }

    /// <summary>Gets the fit whose estimates this object uses.</summary>
    public ExtendedGlmFit Fit { get; }

    /// <summary>Gets how the dispersion was set.</summary>
    public Dispersion Method { get; }

    /// <summary>Gets the dispersion that every standard error and test of this object uses.</summary>
    public double Dispersion { get; }

    /// <summary>Gets the degrees of freedom of a t test, or null if the tests use a normal distribution.</summary>
    /// <remarks>
    /// It is null for a known dispersion. It is also null if there are more than 2,147,483,647 degrees of freedom, where the
    /// two distributions agree.
    /// </remarks>
    public int? DegreesOfFreedom { get; }

    /// <summary>Gets reasons to doubt the estimated dispersion. A known dispersion has none.</summary>
    public DispersionWarnings Warnings { get; }

    /// <summary>Gets the covariance of the coefficients for a dispersion of 1, in schema order.</summary>
    public ReadOnlyTensorSpan<double> UnitCovariance => new(_unitCovariance, [Fit.Rank, Fit.Rank]);

    /// <summary>Gets the covariance of the coefficients, which is <see cref="UnitCovariance"/> times <see cref="Dispersion"/>.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [Fit.Rank, Fit.Rank]);

    /// <summary>Gets the deviance divided by the dispersion, or NaN if the variance law has no deviance.</summary>
    /// <remarks>
    /// With <see cref="Dispersion.Deviance"/> it equals the degrees of freedom, whatever the data are. So it can only test the
    /// fit of a model if the dispersion is known.
    /// </remarks>
    public double ScaledDeviance => Fit.Deviance / Dispersion;

    /// <summary>Gets the sum of the squared residuals, each divided by its estimated variance.</summary>
    /// <remarks>With <see cref="Dispersion.Pearson"/> it equals the degrees of freedom, whatever the data are.</remarks>
    public double ScaledPearson => Fit.PearsonStatistic / Dispersion;

    /// <summary>Tests one coefficient against zero.</summary>
    /// <param name="index">The position of the coefficient in the schema.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is not that of a coefficient.</exception>
    public MarginalEstimate GetCoefficientTest(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Fit.Rank);
        return Test(Contrast.ForColumn(Fit.Schema.Columns[index]).RowSpan(0));
    }

    /// <summary>Estimates each row of a contrast and tests it against zero, on its own.</summary>
    /// <remarks>The estimates are on the scale of the linear predictor, without any offset.</remarks>
    /// <param name="contrast">Linear functions of the coefficients, from the schema of the fit.</param>
    /// <exception cref="ArgumentException">The contrast is from another schema.</exception>
    /// <exception cref="OverflowException">An estimate is too large for a double.</exception>
    public IReadOnlyList<MarginalEstimate> Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        CheckContrast(contrast, nameof(contrast));
        return Enumerable.Range(0, contrast.RowCount).Select(row => Test(contrast.RowSpan(row))).ToImmutableArray();
    }

    /// <summary>Tests several independent restrictions on the coefficients together.</summary>
    /// <remarks>
    /// <para>
    /// The statistic compares the estimates with their targets in units of their joint uncertainty. One restriction gives the
    /// square of the t or z statistic and the same p-value.
    /// </para>
    /// Unlike <see cref="Compare"/>, this test also works for a variance law without a deviance.
    /// </remarks>
    /// <param name="hypothesis">The restrictions and their targets.</param>
    /// <exception cref="ArgumentException">The restrictions are dependent or from another schema.</exception>
    public WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (_gaussian is not null)
        {
            return _gaussian.WaldTest(hypothesis);
        }

        CheckContrast(hypothesis.Contrast, nameof(hypothesis));
        var count = hypothesis.Contrast.RowCount;
        if (count > Fit.Rank)
        {
            throw new ArgumentException("There are more restrictions than coefficients.", nameof(hypothesis));
        }

        var (statistic, pValue) = Refer(_factor!.WaldStatistic(hypothesis) / Dispersion, count);
        return new(statistic, count, DegreesOfFreedom, pValue);
    }

    /// <summary>Calculates an interval for the mean of each new row.</summary>
    /// <remarks>
    /// <para>
    /// The interval is symmetric around the linear predictor. The inverse link then turns its two ends into means, so the
    /// interval of a mean stays inside its range. Each interval is for one row alone.
    /// </para>
    /// If an end of the linear predictor has no mean, the interval ends where the means do. For example, an interval of a gamma
    /// model with <see cref="MeanLink.Identity"/> can start at zero.
    /// </remarks>
    /// <param name="rows">New rows, encoded with the schema of the fit.</param>
    /// <param name="offset">One offset per row of the same kind as in the model, or null if it has none.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <returns>The intervals in row order. A missing predictor gives NaN.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1, or a row has no possible mean.</exception>
    /// <exception cref="OverflowException">A predictor or a mean is too large for a double.</exception>
    public FittedInterval[] GetConfidenceIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95) =>
        GetIntervals(rows, offset, level, 0);

    /// <summary>Calculates an interval for one new observation of each row of a Gaussian model.</summary>
    /// <remarks>
    /// The interval allows for the variation of the observation and for the uncertainty of its mean. Another model does not
    /// have such intervals, because the mean and the variance alone do not give the distribution of a new observation.
    /// </remarks>
    /// <param name="rows">New rows, encoded with the schema of the fit.</param>
    /// <param name="offset">One offset per row, or null if the model has none.</param>
    /// <param name="level">The probability that an interval contains its observation, between 0 and 1.</param>
    /// <param name="precision">The precision of each new observation, on the scale of the weights of the model.</param>
    /// <returns>The intervals in row order. A missing predictor gives NaN.</returns>
    /// <exception cref="InvalidOperationException">The model is not Gaussian.</exception>
    /// <exception cref="ArgumentException">The schema or the offset does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1, or the precision is not positive and
    /// finite.</exception>
    public FittedInterval[] GetPredictionIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95,
        double precision = 1)
    {
        if (Fit.Specification is not { Kind: GlmKind.Ordinary, Response: GaussianResponse })
        {
            throw new InvalidOperationException("Only a Gaussian model gives the distribution of a new observation.");
        }

        return precision > 0 && double.IsFinite(precision) ? GetIntervals(rows, offset, level, Math.Sqrt(Dispersion / precision))
            : throw new ArgumentOutOfRangeException(nameof(precision), precision, "The precision must be positive and finite.");
    }

    /// <summary>Tests whether a smaller model fits as well as this one, with the dispersion of this one for both.</summary>
    /// <remarks>
    /// <para>
    /// The reduced model omits columns of this one. If they have no effect, allowing them still lowers the deviance by
    /// chance. For an estimated dispersion, the statistic is this change for each omitted column, divided by the dispersion.
    /// </para>
    /// <para>
    /// Both models must have the same response, link, variance law, offset and weights. Remove a term with
    /// <see cref="GlmSpec.Without"/>, or put the extra terms last in the larger design. The reduced fit has no dispersion of
    /// its own here, so two different ones cannot be mixed.
    /// </para>
    /// This is not a likelihood ratio test unless the dispersion is known. A quasi model has no likelihood, so it has no AIC or
    /// BIC either.
    /// </remarks>
    /// <param name="reduced">The fit of the smaller model.</param>
    /// <exception cref="ArgumentException">The reduced model is not nested in this one, or it differs in another part.</exception>
    /// <exception cref="InvalidOperationException">The variance law has no deviance, or the larger model fits worse by more than
    /// rounding explains.</exception>
    /// <example>
    /// Does the mean count differ between two groups?
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 0, 1, 1]).Build();
    /// var spec = GlmSpec.Quasi(design, Response.Poisson([1, 3, 6, 2, 9]), MeanLink.Log, VarianceLaw.Poisson);
    /// var full = Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Pearson);
    /// var reduced = Glm.Fit(spec.Without(design.Schema.Term("group"))).GetFitOrThrow();
    /// var test = full.Compare(reduced);
    /// double p = test.PValue; // about 0.52
    /// </code>
    /// </example>
    public ScaledDevianceTest Compare(ExtendedGlmFit reduced)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        var omitted = CheckNested(reduced.Specification, Fit.Specification, Fit.Rank);
        if (!Fit.Specification.Variance.HasUnitDeviance)
        {
            throw new InvalidOperationException(
                $"The {Fit.Specification.Variance} variance law has no deviance. Use WaldTest, which does not need one.");
        }

        if (_gaussian is not null)
        {
            // This also refuses a comparison that rounding could change.
            var test = _gaussian.CompareNested((GaussianFit)reduced.Ordinary!);
            return new(test.Statistic * omitted * Dispersion, Dispersion, test.Statistic, omitted, DegreesOfFreedom, test.PValue);
        }

        var difference = Fit.Specification.Response is GaussianResponse && Fit.Specification.Kind == GlmKind.Ordinary
            ? GetSquaredDistance(reduced) : reduced.Deviance - Fit.Deviance;
        if (difference < -1e-9 * (omitted * Dispersion + Fit.Deviance))
        {
            throw new InvalidOperationException("The larger model has a worse fit. Check the numerical convergence.");
        }

        difference = Math.Max(0, difference);
        var (statistic, pValue) = Refer(difference / Dispersion, omitted);
        return new(difference, Dispersion, statistic, omitted, DegreesOfFreedom, pValue);
    }

    /// <summary>Returns the dispersion and how it was set.</summary>
    public override string ToString()
    {
        var source = Method.FixedValue is null ? $"{Method.Name}, {Fit.DegreesOfFreedom} degrees of freedom" : Method.Name;
        return string.Create(CultureInfo.InvariantCulture, $"Dispersion {Dispersion:G6} ({source})");
    }

    private static double Estimate(ExtendedGlmFit fit, Dispersion method)
    {
        if (fit.DegreesOfFreedom <= 0)
        {
            throw new InvalidOperationException("No degrees of freedom are left to estimate the dispersion.");
        }

        if (method == Regression.Dispersion.Deviance && !fit.Specification.Variance.HasUnitDeviance)
        {
            throw new InvalidOperationException(
                $"The {fit.Specification.Variance} variance law has no deviance. Use Dispersion.Pearson.");
        }

        var statistic = method == Regression.Dispersion.Deviance ? fit.Deviance : fit.PearsonStatistic;
        var dispersion = statistic / fit.DegreesOfFreedom;
        if (!(dispersion > 0) || (fit.Ordinary is not GaussianFit && IsRounding(fit)))
        {
            throw new InvalidOperationException("The fitted means equal the observations, apart from rounding. So the data do not " +
                "show how large the dispersion is. Use Dispersion.Fixed if you know it.");
        }

        return double.IsFinite(dispersion) ? dispersion
            : throw new OverflowException("The estimated dispersion is too large for a double.");
    }

    // Whether the residuals are no larger than the rounding of the fitted means.
    private static bool IsRounding(ExtendedGlmFit fit)
    {
        var (link, law) = (fit.Specification.Link, fit.Specification.Variance);
        var length = 0.0;
        for (var i = 0; i < fit.FittedValues.Length; i++)
        {
            var root = fit.GetRootWeight(i);
            if (root == 0)
            {
                continue;
            }

            var predictor = link.Transform(fit.FittedValues[i]);
            var size = Math.Abs(predictor) + (link.HasUnitFreePredictor ? 1 : 0);
            var point = link.Evaluate(predictor);
            var error = root * Rounding * size * point.Derivative / Math.Sqrt(law.Evaluate(point.Mean));
            length = double.IsFinite(error) ? double.Hypot(length, error) : length;
        }

        return Math.Sqrt(fit.PearsonStatistic) <= length;
    }

    private static DispersionWarnings FindWarnings(ExtendedGlmFit fit)
    {
        var response = fit.Specification.Response;
        var means = fit.FittedValues;
        if (response is GaussianResponse)
        {
            return DispersionWarnings.None;
        }

        var (rows, small, single) = (0, 0, true);
        for (var i = 0; i < means.Length; i++)
        {
            if (fit.GetRootWeight(i) == 0)
            {
                continue;
            }

            var trials = response is BinomialResponse binomial ? binomial.Trials[i] : 0;
            var expected = trials == 0 ? means[i] : trials * Math.Min(means[i], 1 - means[i]);
            rows++;
            small += expected < SmallCount ? 1 : 0;
            single &= trials == 1;
        }

        return (single ? DispersionWarnings.SingleTrials : 0)
            | (small > SmallPart * rows ? DispersionWarnings.SmallExpectedCounts : 0);
    }

    private static int CheckNested(GlmSpec reduced, GlmSpec full, int rank)
    {
        if (reduced.Kind != full.Kind || reduced.Link != full.Link || reduced.Variance != full.Variance)
        {
            throw new ArgumentException("Supply a smaller fit with the same kind of model, link and variance law.", nameof(reduced));
        }

        if (!ReferenceEquals(reduced.Weights, full.Weights) || !ReferenceEquals(reduced.Response, full.Response)
            || !ReferenceEquals(reduced.Offset, full.Offset))
        {
            throw new ArgumentException("Supply a smaller fit using the same response, offset and weights.", nameof(reduced));
        }

        return RegressionFit.CheckNestedColumns(reduced.Regression, full.Regression, rank);
    }

    // The two fits of a Gaussian model are projections, so the change in the sum of squares is the squared distance between
    // them. A difference of the two sums could cancel.
    private double GetSquaredDistance(ExtendedGlmFit reduced)
    {
        var length = 0.0;
        for (var i = 0; i < Fit.Residuals.Length; i++)
        {
            var root = Fit.GetRootWeight(i);
            if (root > 0)
            {
                length = double.Hypot(length, root * (reduced.Residuals[i] - Fit.Residuals[i]));
            }
        }

        return length * length;
    }

    /// <summary>Checks that a contrast has the schema of the fit.</summary>
    internal void CheckContrast(Contrast contrast, string parameter)
    {
        if (contrast.Schema != Fit.Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", parameter);
        }
    }

    private MarginalEstimate Test(ReadOnlySpan<double> weights)
    {
        var (estimate, error) = EstimateError(weights);
        var statistic = MarginalEstimate.GetStatistic(estimate, 0, error);
        return new(estimate, error, statistic, DegreesOfFreedom,
            2 * MarginalEstimate.Reference(DegreesOfFreedom).UpperProbability(Math.Abs(statistic)));
    }

    private (double Estimate, double Error) EstimateError(ReadOnlySpan<double> weights)
    {
        var row = new double[Fit.Rank];
        var estimate = EstimateRow(weights, row);
        return (estimate, RobustInference.Length(row));
    }

    /// <summary>Estimates a linear function and writes a vector whose length is the standard error.</summary>
    internal double EstimateRow(ReadOnlySpan<double> weights, Span<double> row)
    {
        if (_gaussian is not null)
        {
            return _gaussian.EstimateRow(weights, row);
        }

        var estimate = _factor!.EstimateRow(weights, row);
        PinnedPrimitives.Multiply(row, Math.Sqrt(Dispersion), row);
        return estimate;
    }

    // An F statistic is the chi-squared statistic for each restriction.
    private (double Statistic, double PValue) Refer(double statistic, int count) => DegreesOfFreedom is { } df
        ? (statistic / count, new FDistribution(count, df).UpperProbability(statistic / count))
        : (statistic, new ChiSquaredDistribution(count).UpperProbability(statistic));

    private FittedInterval[] GetIntervals(DesignMatrix rows, Offset? offset, double level, double noise)
    {
        ArgumentNullException.ThrowIfNull(rows);
        StudentTInference.ValidateLevel(level);
        var means = Fit.PredictMean(rows, offset);
        var critical = StudentTInference.GetCentralQuantile(MarginalEstimate.Reference(DegreesOfFreedom), level);
        var intervals = new FittedInterval[means.Length];
        for (var i = 0; i < means.Length; i++)
        {
            if (double.IsNaN(means[i]))
            {
                intervals[i] = new(double.NaN, double.NaN, double.NaN);
                continue;
            }

            var (estimate, error) = EstimateError(rows.RowSpan(i));
            var isMean = Fit.Specification.Link == MeanLink.Identity;
            var predictor = isMean ? means[i] : estimate + (offset is null ? 0 : offset.Values[i]);
            var (low, high) = StudentTInference.GetCentralInterval(predictor, double.Hypot(error, noise), critical);
            var (lower, upper) = GetMeans(predictor, low, high);
            intervals[i] = new(means[i], Math.Min(lower, means[i]), Math.Max(upper, means[i]));
        }

        return intervals;
    }

    // The means at the two ends of an interval of the predictor, in order.
    private (double Lower, double Upper) GetMeans(double predictor, double low, double high)
    {
        var spec = Fit.Specification;
        var (lowest, highest) = (Math.Max(spec.Link.MeanRange.Lowest, spec.Variance.LowestMean),
            Math.Min(spec.Link.MeanRange.Highest, spec.Variance.HighestMean));
        var isFalling = spec.Link.Evaluate(predictor).Derivative < 0;
        var (first, last) = isFalling ? (high, low) : (low, high);
        var (lower, upper) = (GlmRows.GetMean(spec, first), GlmRows.GetMean(spec, last));
        return (double.IsNaN(lower) ? lowest : lower, double.IsNaN(upper) ? highest : upper);
    }
}
