// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The scale on which to report a binomial prediction for a population.</summary>
public enum PopulationPrediction
{
    /// <summary>The probability of success for a trial drawn uniformly from the population.</summary>
    ProbabilityPerTrial,

    /// <summary>The expected number of successes across all trials in the population.</summary>
    ExpectedSuccesses,
}
