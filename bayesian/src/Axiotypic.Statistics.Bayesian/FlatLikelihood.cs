// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The observations do not settle every parameter, so the model has no single best fit.</summary>
/// <remarks>
/// One parameter can change alone, or several together, while the log likelihood stays the same or nearly so. Examples:
/// <list type="bullet">
/// <item><description>Two groups have their own effects and also share a mean. That is one parameter too many.</description></item>
/// <item><description>Effects of groups come with a spread. They can make up for any spread.</description></item>
/// <item><description>
/// A predictor separates all successes from all failures. Its slope then has no limit, and many intercepts fit equally well.
/// </description></item>
/// </list>
/// Remove a parameter, or let the priors count and sample the model.
/// </remarks>
public sealed record FlatLikelihood
{
    // One parameter that the observations do not settle, if it is easy to name.
    internal string? Parameter { get; init; }
}
