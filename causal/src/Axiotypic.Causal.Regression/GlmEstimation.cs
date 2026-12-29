// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Statistics;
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
    /// <exception cref="OverflowException">A linear predictor overflowed.</exception>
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

        var rows = comparison.Predict(fit.Coefficients);
        var difference = rows[2];
        // The contrast propagates coefficient covariance. Its estimate is on a different scale.
        var contrast = Contrast.Linear(fit.Schema, AverageGradient(comparison, fit));
        double standardError = fit.Estimate(contrast)[0].StandardError;
        double radius = NormalDistribution.Standard.UpperQuantile(0.025) * standardError;
        var interval = new EffectRow(difference.Measure, difference.Value, difference.Treated, difference.Control,
            difference.Target, EffectInterval.Confidence, difference.Value - radius, difference.Value + radius);
        return new(comparison, result, [rows[0], rows[1], interval], standardError);
    }

    private static double[] AverageGradient(OutcomeComparison comparison, BinomialFit fit)
    {
        var treated = comparison.TreatedRows;
        var control = comparison.ControlRows;
        var treatedSlopes = Slopes(treated);
        var controlSlopes = Slopes(control);
        var gradient = new double[fit.Schema.ColumnCount];
        var paired = new double[treated.RowCount];
        for (int column = 0; column < gradient.Length; column++)
        {
            for (int row = 0; row < paired.Length; row++)
            {
                paired[row] = treatedSlopes[row] * treated[row, column] - controlSlopes[row] * control[row, column];
            }

            gradient[column] = Stats.SumChecked(paired, SummationCompensation.KahanBabushkaNeumaier) / paired.Length;
        }

        return gradient;

        double[] Slopes(DesignMatrix rows)
        {
            var slopes = fit.Specification.LinearPredictor(rows, fit.Coefficients);
            for (int i = 0; i < slopes.Length; i++)
            {
                // Use the smaller tail for p(1 - p) so a probability rounded to one retains its slope.
                double p = fit.Specification.InverseLink(-Math.Abs(slopes[i]));
                slopes[i] = p * (1 - p);
            }

            return slopes;
        }
    }
}
