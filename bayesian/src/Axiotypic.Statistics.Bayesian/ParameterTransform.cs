// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Mapping from a parameter to its unconstrained coordinate.</summary>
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
    /// <summary>The columns have different transforms or bounds. Use <see cref="ModelParameter.TransformAt"/> for each.</summary>
    Mixed,
}
