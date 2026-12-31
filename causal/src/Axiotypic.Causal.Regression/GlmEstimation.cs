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
    /// Fits the logistic outcome model and averages paired predictions over the training rows.
    /// The 95% normal confidence interval assumes independent observations and fixed target weights.
    /// </summary>
    /// <exception cref="ArgumentNullException">The comparison is null.</exception>
    /// <exception cref="ArgumentException">The comparison does not have a Bernoulli response.</exception>
    /// <exception cref="OverflowException">A linear predictor or the interval overflowed.</exception>
    public static GlmResult FitGlm(this OutcomeComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        if (comparison.Plan.Specification.Response is not BinomialResponse)
        {
            throw new ArgumentException("Use a Bernoulli outcome for logistic regression.", nameof(comparison));
        }

        var result = GeneralizedLinearModel.FitBinomial(comparison.Plan.Specification);
        if (result.Value is not BinomialFit fit)
        {
            return new(comparison, result, [], null);
        }

        var rows = comparison.PredictLogistic(fit.Coefficients, out var gradient);
        var difference = rows[2];
        // The gradient gives the standard error. Center the interval on the paired probability difference.
        double standardError = fit.Estimate(gradient)[0].StandardError;
        double radius = NormalDistribution.Standard.UpperQuantile(0.025) * standardError;
        if (!double.IsFinite(radius))
        {
            throw new OverflowException("The confidence interval overflowed.");
        }

        var interval = new EffectRow(difference.Measure, difference.Value, difference.Treated, difference.Control,
            difference.Target, EffectInterval.Confidence, difference.Value - radius, difference.Value + radius);
        return new(comparison, result, [rows[0], rows[1], interval], standardError);
    }
}
