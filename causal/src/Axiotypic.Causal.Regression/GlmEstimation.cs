// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

/// <summary>Estimates probability differences for checked outcome comparisons.</summary>
public static class GlmEstimation
{
    /// <summary>
    /// Fits a logistic regression to an outcome with two values, such as pass or fail, and estimates how much the
    /// treatment changes its probability.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The result is a standardized probability difference. The fitted model predicts the probability for every training row
    /// twice, once at each treatment level, with the other predictors unchanged. The estimate is the average of the treated minus
    /// control differences, with equal weight for each row. It is a difference of probabilities, so 0.15 means 15 percentage
    /// points. It is not the treatment coefficient, which is a change in log odds.
    /// </para>
    /// <para>
    /// The 95% normal confidence interval assumes independent observations and fixed target weights. If the model has no
    /// finite fit, the result holds the reason in <see cref="GlmResult.Fit"/> and no estimates.
    /// </para>
    /// <para>
    /// The response must be Bernoulli, with one yes-or-no outcome in each row. For a Gaussian response, use
    /// <see cref="GaussianEstimation.FitGaussian"/>. To sample the same comparison with a prior, use <c>SampleLogistic</c>
    /// in the Axiotypic.Causal.Bayesian package.
    /// </para>
    /// </remarks>
    /// <param name="comparison">The two treatment levels and the checked outcome specification.</param>
    /// <param name="cancellationToken">Cancels the fit, the predictions and the calculation of the interval.</param>
    /// <returns>The estimates, or the reason that the model could not be fitted.</returns>
    /// <exception cref="ArgumentNullException">The comparison is null.</exception>
    /// <exception cref="ArgumentException">The comparison does not have a Bernoulli response.</exception>
    /// <exception cref="OverflowException">A linear predictor or the interval overflowed.</exception>
    /// <exception cref="OperationCanceledException">
    /// The caller requested cancellation. The exception holds the caller's token, and the call returns no partial result.
    /// </exception>
    public static GlmResult FitLogistic(this OutcomeComparison comparison, CancellationToken cancellationToken = default) =>
        FitLogisticCore(comparison, new(cancellationToken));

    /// <summary>
    /// Fits a logistic regression to a Bernoulli outcome and estimates the probability difference. This is the same calculation
    /// as <see cref="FitLogistic"/>, which also accepts a cancellation token. It fits no other family.
    /// </summary>
    /// <exception cref="ArgumentNullException">The comparison is null.</exception>
    /// <exception cref="ArgumentException">The comparison does not have a Bernoulli response.</exception>
    /// <exception cref="OverflowException">A linear predictor or the interval overflowed.</exception>
    public static GlmResult FitGlm(this OutcomeComparison comparison) => FitLogisticCore(comparison, default);

    internal static GlmResult FitLogisticCore(OutcomeComparison comparison, PredictionCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        if (comparison.Plan.Specification.Response is not BinomialResponse)
        {
            throw new ArgumentException("Use a Bernoulli outcome for logistic regression.", nameof(comparison));
        }

        var result = GeneralizedLinearModel.FitBinomial(comparison.Plan.Specification, cancellation.Token);
        if (result.Value is not BinomialFit fit)
        {
            return new(comparison, result, [], null);
        }

        var rows = comparison.PredictLogistic(fit.Coefficients, cancellation, out var gradient);
        cancellation.Check(PredictionStep.StandardError);
        var difference = rows[2];
        // The gradient gives the standard error. Center the interval on the paired probability difference.
        double standardError = fit.Estimate(gradient)[0].StandardError;
        // A tail of 0.025 on each side leaves the level of 0.95 recorded below.
        double radius = NormalDistribution.Standard.UpperQuantile(0.025) * standardError;
        if (!double.IsFinite(radius))
        {
            throw new OverflowException("The confidence interval overflowed.");
        }

        var interval = new EffectRow(difference.Measure, difference.Value,
            new() { Treated = difference.Treated, Control = difference.Control, Target = difference.Target },
            UncertaintyInterval.Confidence(level: 0.95, lower: difference.Value - radius, upper: difference.Value + radius));
        cancellation.Check(PredictionStep.Interval);
        return new(comparison, result, [rows[0], rows[1], interval], standardError);
    }
}
