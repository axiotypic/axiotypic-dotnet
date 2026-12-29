// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Predictive accuracy on the natural log scale.</summary>
public enum PredictiveCriterion
{
    /// <summary>Pareto-smoothed importance sampling leave-one-out cross-validation.</summary>
    PsisLoo,
    /// <summary>Widely applicable information criterion using the log likelihood variance penalty.</summary>
    Waic,
}
