// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Mapping from a parameter to its unconstrained coordinate.</summary>
/// <remarks>
/// The sampler works with coordinates that can range over the real line. For instance,
/// a probability p of 0.75 has coordinate ln(0.75 / 0.25) = ln(3). Supply that coordinate
/// in a starting position. The resulting draws report the probability itself.
/// </remarks>
public enum ParameterTransform
{
    /// <summary>The coordinate is the parameter itself.</summary>
    Identity,
    /// <summary>The coordinate is the natural logarithm of the parameter.</summary>
    Log,
    /// <summary>The coordinate is the log odds of the parameter, which lies between 0 and 1.</summary>
    Logit,
    /// <summary>The coordinate is the log odds of the fraction of the interval below the parameter.</summary>
    ScaledLogit,
    /// <summary>The elements have different transforms or bounds. Use <see cref="ModelParameter.TransformAt"/> for each.</summary>
    Mixed,
    /// <summary>Each coordinate is the log odds of one category's share of the remaining total.</summary>
    StickBreaking,
    /// <summary>The coordinate is the logarithm of the distance above the lower bound.</summary>
    LowerLog,
    /// <summary>The coordinate is minus the logarithm of the distance below the upper bound.</summary>
    UpperLog,
}
