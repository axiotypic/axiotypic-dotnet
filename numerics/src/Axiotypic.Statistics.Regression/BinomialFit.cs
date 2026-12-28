// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>Logistic regression with known unit dispersion.</summary>
public sealed class BinomialFit : CountFit
{
    internal BinomialFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal BinomialFit(FitSummary summary, CountState state) : base(summary, state) { }

    /// <summary>Predicts the population quantity and gives its delta-method standard error.</summary>
    /// <remarks>Uses the full covariance of the fitted coefficients. The population counts are fixed.</remarks>
    /// <param name="population">The target bound to the specification used for this fit.</param>
    /// <exception cref="ArgumentException">The population belongs to another study or specification.</exception>
    /// <exception cref="NotSupportedException">A cell needs a distribution of new group effects.</exception>
    /// <exception cref="InvalidOperationException">The fit has no training data.</exception>
    public PopulationEstimate EstimatePopulation(BoundPopulation population)
    {
        ArgumentNullException.ThrowIfNull(population);
        if (population.Specification != Specification)
        {
            throw new ArgumentException("Bind the population to the study used for this fit.", nameof(population));
        }

        var target = population.Target;
        if (target.Cells.Any(cell => cell.Group != PopulationGroup.Fitted))
        {
            throw new NotSupportedException("A fixed-effects binomial fit has no distribution of new group intercepts.");
        }

        var probabilities = PredictMean(population.Design);
        var gradient = new double[population.Design.ColumnCount];
        var estimate = 0.0;
        for (var i = 0; i < probabilities.Length; i++)
        {
            var p = probabilities[i];
            var weight = target.Multiplier(i);
            estimate += weight * p;
            var slope = weight * p * (1 - p);
            var row = population.Design.RowSpan(i);
            for (var j = 0; j < gradient.Length; j++)
            {
                gradient[j] += slope * row[j];
            }
        }

        // Every cell uses the same coefficients. Combine their derivatives before applying the covariance.
        var error = gradient.AsSpan().ContainsAnyExcept(0.0) ? Estimate(Contrast.Linear(Schema, gradient))[0].StandardError : 0;
        return new PopulationEstimate(estimate, error);
    }
}
