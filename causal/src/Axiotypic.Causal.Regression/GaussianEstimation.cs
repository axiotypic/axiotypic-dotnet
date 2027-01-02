// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

/// <summary>
/// Estimates mean differences for checked Gaussian outcome comparisons. For an outcome with two values, use
/// <see cref="GlmEstimation.FitLogistic"/>.
/// </summary>
public static class GaussianEstimation
{
    /// <summary>
    /// Fits least squares and averages the two interventions over the training rows.
    /// The 95% Student t interval assumes independent Gaussian errors of common variance and fixed target weights.
    /// </summary>
    /// <exception cref="ArgumentNullException">The comparison is null.</exception>
    /// <exception cref="ArgumentException">The comparison does not have a Gaussian response.</exception>
    /// <exception cref="InvalidOperationException">The fitter cannot give reliable inference because of rounding.</exception>
    /// <exception cref="OverflowException">A prediction, contrast or interval cannot be represented.</exception>
    public static GaussianResult FitGaussian(this OutcomeComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var contrast = comparison.MeanDifferenceContrast
            ?? throw new ArgumentException("Use a Gaussian outcome for least squares.", nameof(comparison));
        var result = GeneralizedLinearModel.FitGaussian(comparison.Plan.Specification);
        if (result.Value is not GaussianFit fit)
        {
            return new(comparison, result, [], null);
        }

        var rows = comparison.Predict(fit.Coefficients);
        if (!fit.HasResidualVariance)
        {
            return new(comparison, result, rows, null);
        }

        // A single contrast accounts for the covariance of the two estimated means.
        var estimate = fit.Estimate(contrast)[0];
        const double Level = 0.95;
        var (lower, upper) = estimate.GetConfidenceInterval(Level);
        if (!double.IsFinite(lower) || !double.IsFinite(upper))
        {
            throw new OverflowException("The confidence interval for the mean difference exceeds the range of a double.");
        }

        var difference = new EffectRow(EffectMeasure.MeanDifference, estimate.Estimate,
            new() { Treated = comparison.TreatedLabel, Control = comparison.ControlLabel, Target = comparison.Plan.Target },
            UncertaintyInterval.Confidence(Level, lower, upper));
        return new(comparison, result, [rows[0], rows[1], difference], estimate.StandardError);
    }
}
