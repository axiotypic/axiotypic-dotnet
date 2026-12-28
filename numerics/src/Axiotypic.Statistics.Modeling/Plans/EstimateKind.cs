// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What an estimate and its interval mean.</summary>
public enum EstimateKind
{
    /// <summary>The estimate has the greatest likelihood, and the interval is a confidence interval.</summary>
    MaximumLikelihood,

    /// <summary>The estimate is the mean of a posterior distribution, and the interval is a credible interval.</summary>
    PosteriorMean,
}
