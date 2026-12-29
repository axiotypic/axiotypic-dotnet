// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Predictive accuracy on the natural log scale.</summary>
/// <remarks>
/// Both criteria estimate how well a model predicts data it has not seen.
/// <see cref="PredictiveScore.Elpd"/> is better when larger. Multiplying it by −2
/// gives <see cref="PredictiveScore.InformationCriterion"/>, which is better when smaller.
/// Compare models using the same criterion, observations and grouping.
/// </remarks>
public enum PredictiveCriterion
{
    /// <summary>Pareto-smoothed importance sampling leave-one-out cross-validation.</summary>
    PsisLoo,
    /// <summary>Widely applicable information criterion using the log likelihood variance penalty.</summary>
    Waic,
}
