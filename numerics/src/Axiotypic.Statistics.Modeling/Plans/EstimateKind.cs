// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What an estimate and its interval mean.</summary>
/// <remarks>
/// The same interval level has different interpretations. Under the model assumptions, a
/// 95% confidence interval comes from a procedure designed to cover the true value in about
/// 95% of repeated samples. A 95% credible interval contains 95% of the posterior probability
/// given the data, model and prior.
/// </remarks>
public enum EstimateKind
{
    /// <summary>Uses the parameter values that make the observed data most likely and reports a confidence interval.</summary>
    MaximumLikelihood,

    /// <summary>Reports the average of the quantity under its posterior distribution and a credible interval.</summary>
    PosteriorMean,
}
